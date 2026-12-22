using System.Globalization;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Detectors;
using DevSweep.Core.Detectors.Projects;
using DevSweep.Core.Locations;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Rules;

namespace DevSweep.Core.Packs.Detectors;

/// <summary>
/// <c>kind: agentWorktrees</c> (the Mac detector, ported). Git worktrees Claude Code makes in <c>&lt;project&gt;\.claude\worktrees\</c>.
/// One is offered only when nothing in it would be lost (<see cref="AgentWorktree.ProblemAsync"/>: clean, no untracked files,
/// not locked, its HEAD on a remote branch) and nothing in it changed for <c>unusedDays</c> (default 14). The cleaner checks
/// it with git again right before removing it.
/// <list type="bullet">
/// <item><c>roots</c>: where to look for projects (Settings' project folders replace them);</item>
/// <item><c>unusedDays</c>: days without a change (default 14);</item>
/// <item><c>maxDepth</c>: how deep below a root projects are looked for (default 4).</item>
/// </list>
/// </summary>
/// <param name="git">The git to ask (the one on this PC by default).</param>
public sealed class AgentWorktreesDetector(IGit? git = null) : Detector<AgentWorktreesDetector.Options>
{
    private const int NewestEntryLimit = 50_000;

    private static readonly HashSet<string> NeverEnter = new(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", "AppData", "$Recycle.Bin", "Windows", "Program Files", "Program Files (x86)", "bin", "obj", "target", ".venv", "venv",
    };

    private readonly IGit _git = git ?? GitCli.Default;

    public override string Kind => "agentWorktrees";

    protected override Options? BindOptions(OptionReader options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new Options(options.Paths("roots", required: true), options.Number("unusedDays", 1, 3650) ?? 14, options.Number("maxDepth", 1, 8) ?? 4);
    }

    protected override IReadOnlyList<Candidate> Detect(DetectorRun run, Options options)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(options);
        DateTime now = run.Context.Now.UtcDateTime;
        DateTime cutoff = now.AddDays(-options.UnusedDays);
        var found = new List<Candidate>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Offer(ProbeEntry worktree, string project)
        {
            if (!seen.Add(worktree.Path))
            {
                return;
            }

            DateTime? last = Newest(worktree, run);
            if (last is not DateTime changed || changed >= cutoff)
            {
                return;
            }

            string? problem = AgentWorktree.ProblemAsync(_git, worktree.Path, run.CancellationToken).GetAwaiter().GetResult();
            if (problem is not null)
            {
                run.Note($"{worktree.Path} {problem}, so it was left alone");
                return;
            }

            string ago = LargeOldFilesDetector.Ago(changed, now);
            string projectName = Path.GetFileName(project);
            var checks = new List<Check>
            {
                Check.Passed("No uncommitted or untracked files in it"),
                Check.Passed("Its latest commit is on a remote"),
                Check.Passed("Git hasn't locked it"),
                Check.Passed($"Last changed {ago}"),
                Check.Passed("Checked with git again right before it's removed"),
            };
            if (AgentWorktree.HasIgnoredFilesAsync(_git, worktree.Path, run.CancellationToken).GetAwaiter().GetResult())
            {
                checks.Add(Check.Warning("It has files git ignores, such as installed packages or a .env. They go to the Recycle Bin with it"));
            }

            found.Add(new Candidate
            {
                Key = worktree.Path,
                Paths = [worktree.Path],
                Title = $"Agent worktree {worktree.Name}",
                Subtitle = $"{projectName} · last changed {ago}",
                Facts = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["project"] = projectName,
                    ["name"] = worktree.Name,
                    ["ago"] = ago,
                },
                Checks = checks,
            });
        }

        void Walk(string folder, int depth)
        {
            run.ThrowIfCancelled();
            ProbeListing listing = FileProbe.List(folder);
            if (listing.Error == ProbeError.AccessDenied)
            {
                run.Denied(folder);
                return;
            }

            if (listing.Entries.FirstOrDefault(e => e.CanEnter && e.Name.Equals(".claude", StringComparison.OrdinalIgnoreCase)) is { Path.Length: > 0 } claude
                && FileProbe.List(claude.Path).Entries.FirstOrDefault(e => e.CanEnter && e.Name.Equals("worktrees", StringComparison.OrdinalIgnoreCase)) is { Path.Length: > 0 } worktrees)
            {
                foreach (ProbeEntry worktree in FileProbe.List(worktrees.Path).Entries.Where(e => e.CanEnter))
                {
                    Offer(worktree, folder);
                }
            }

            if (depth >= options.MaxDepth)
            {
                return;
            }

            foreach (ProbeEntry child in listing.Entries)
            {
                if (child.CanEnter && !child.Name.StartsWith('.') && !NeverEnter.Contains(child.Name) && !ArtifactKinds.FolderNames.Contains(child.Name))
                {
                    Walk(child.Path, depth + 1);
                }
            }
        }

        foreach (string root in ProjectFiles.Roots(run, options.Roots))
        {
            Walk(root, 1);
        }

        if (found.Count > 0)
        {
            run.Note(string.Create(CultureInfo.InvariantCulture, $"{found.Count} agent worktree{(found.Count == 1 ? string.Empty : "s")} clean, pushed and unused for {options.UnusedDays} days"));
        }

        return found;
    }

    /// <summary>The newest change anywhere in the worktree (dependency folders count as themselves); null when there is too much to look at.</summary>
    private static DateTime? Newest(ProbeEntry worktree, DetectorRun run)
    {
        DateTime newest = worktree.ChangedUtc;
        var pending = new Stack<string>([worktree.Path]);
        int seen = 0;
        while (pending.Count > 0)
        {
            run.ThrowIfCancelled();
            foreach (ProbeEntry entry in FileProbe.List(pending.Pop()).Entries)
            {
                if (++seen > NewestEntryLimit)
                {
                    return null; // Too big to be sure nothing changed lately: left alone.
                }

                if (entry.ChangedUtc > newest)
                {
                    newest = entry.ChangedUtc;
                }

                if (entry.CanEnter && !NeverEnter.Contains(entry.Name) && !entry.Name.Equals(".git", StringComparison.OrdinalIgnoreCase))
                {
                    pending.Push(entry.Path);
                }
            }
        }

        return newest;
    }

    /// <summary>Bound options of an <c>agentWorktrees</c> rule.</summary>
    public sealed record Options(IReadOnlyList<PathTemplate> Roots, int UnusedDays, int MaxDepth);
}
