using DevSweep.Core.Cleaning;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Projects.Storage;
using DevSweep.Core.Scanning;

namespace DevSweep.Core.Projects.Actions;

/// <summary>What removing a project did.</summary>
/// <param name="Safety">The check made just before (why it was refused, or what was confirmed).</param>
/// <param name="Outcome">The cleaner's outcome (where it went, History ID, freed space), when it ran.</param>
public sealed record RemoveResult(bool Succeeded, string Message, RemovalSafety? Safety, ActionOutcome? Outcome = null);

/// <summary>
/// Takes a fully backed-up project off this PC. The safety check runs again right before
/// (with Restart Manager asked about open files); only <see cref="SafetyState.Safe"/> may go.
/// Removal is the M1 cleaner's Trash action: the service's cleaner moves the folder into DevSweep's quarantine by one
/// rename (Recycle Bin when the quarantine can't take it), through the safety guard, recorded in History (restorable). The
/// repository is remembered with the folder it lived in, so Download puts it back there.
/// Like the Mac's "Remove anyway", a project that is NOT fully backed up can still go when the caller passes
/// <c>acknowledgeLoss</c> after showing the person exactly what would be lost; it still goes to the Recycle Bin
/// or quarantine and is restorable from History. Without it nothing unsafe is ever removed.
/// </summary>
public sealed class ProjectRemover(SafetyChecker checker, Cleaner cleaner, ProjectStore store)
{
    public async Task<RemoveResult> RemoveAsync(Project project, bool acknowledgeLoss = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        if (project.LocalPath is not { } path)
        {
            return new RemoveResult(false, $"{project.NameWithOwner} isn't on this PC.", null);
        }

        // No lock check here: the cleaner deals with programs holding files open when it moves the folder (one check, not two).
        var clock = System.Diagnostics.Stopwatch.StartNew();
        RemovalSafety safety = await checker.CheckAsync(path, new SafetyCheckOptions(), cancellationToken).ConfigureAwait(false);
        double checkedAt = clock.Elapsed.TotalSeconds;
        if (safety.State != SafetyState.Safe && !(acknowledgeLoss && safety.State is SafetyState.NotSafe or SafetyState.NotChecked))
        {
            IEnumerable<string> why = safety.State == SafetyState.NotSafe ? safety.Blockers
                : safety.State == SafetyState.NotChecked ? [safety.Headline]
                : [.. safety.Blockers, .. safety.Problems.Select(p => "Couldn't check: " + p)];
            return new RemoveResult(false, $"{project.NameWithOwner} was not removed: " + string.Join("; ", why) + ".", safety);
        }

        Finding finding = IdleCleanup.ToFinding(project) with { Checks = safety.Checks };
        ActionOutcome outcome = await cleaner.PerformAsync(new PlannedAction(finding, new CleanAction(CleanActionKind.Trash)), cancellationToken).ConfigureAwait(false);
        store.LogTiming(string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"remove {project.NameWithOwner}: git check {checkedAt:0.0} s, move {clock.Elapsed.TotalSeconds - checkedAt:0.0} s, {(outcome.Succeeded ? "done" : "refused")} ({string.Join(", ", outcome.Items.Select(i => i.Destination))})"));
        if (!outcome.Succeeded)
        {
            return new RemoveResult(false, outcome.Message, safety, outcome);
        }

        if (project.OnGitHub)
        {
            store.Remember(project.NameWithOwner, k => (k ?? new KnownRepo { NameWithOwner = project.NameWithOwner }) with
            {
                Account = project.Account ?? k?.Account,
                IsPrivate = project.IsPrivate ?? k?.IsPrivate,
                RemoteKB = project.RemoteKB > 0 ? project.RemoteKB : k?.RemoteKB,
                LastPath = path,
                RemovedAt = DateTimeOffset.UtcNow,
            });
        }

        string where = outcome.Items.Any(i => i.Destination == ItemDestination.Quarantine) ? "In DevSweep's quarantine" : "In the Recycle Bin";
        string again = safety.State == SafetyState.Safe ? "restore from History or download it again" : "restore it from History (downloading it again would not bring back what was only here)";
        store.Log(ActivityKind.Remove, project.NameWithOwner, $"Freed {SizeText.Format(outcome.Freed)} from {path}. {where}; {again}.");
        return new RemoveResult(true, outcome.Message, safety, outcome);
    }
}
