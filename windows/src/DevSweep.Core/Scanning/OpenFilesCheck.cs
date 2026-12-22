using System.ComponentModel;
using System.Diagnostics;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Detectors;
using DevSweep.Core.Platform;
using DevSweep.Core.Rules;

namespace DevSweep.Core.Scanning;

/// <summary>What programs have open, asked once per scan (Mac <c>OpenFiles</c>, P14). Faked in tests.</summary>
public interface IOpenFiles
{
    /// <summary>
    /// For each of <paramref name="paths"/> (files or folders) it could answer for within <paramref name="timeout"/>,
    /// the programs holding a file in it open (empty when none). Paths it couldn't answer for are missing; null when it
    /// can't tell anything (then nothing is left out).
    /// </summary>
    IReadOnlyDictionary<string, IReadOnlyList<string>>? Snapshot(IReadOnlyList<string> paths, TimeSpan timeout, CancellationToken cancellationToken);
}

/// <summary>What the open-files check did in one scan, for the report.</summary>
/// <param name="Asked">Paths asked about.</param>
/// <param name="Answered">Paths it could answer for in time.</param>
/// <param name="LeftOut">Paths left out because a program has files open in them.</param>
/// <param name="Programs">The programs that had files open, each once.</param>
public sealed record OpenFilesSummary(int Asked, int Answered, int LeftOut, IReadOnlyList<string> Programs)
{
    public double Seconds { get; init; }
}

/// <summary>
/// Leaves out what a running program has open right now: removing a file under it can crash it or lose its work.
/// One question covers every item (<see cref="IOpenFiles.Snapshot"/>); when it can't answer in time, nothing is left
/// out, and the cleaner asks again, item by item, before removing. A path in use is dropped with a check naming the
/// program; an item whose every path is in use stays, with a warning, so the reason shows (the cleaner refuses it while
/// the files are open).
/// </summary>
internal static class OpenFilesCheck
{
    public static OpenFilesSummary? Apply(List<ClaimedCandidate> work, IOpenFiles probe, TimeSpan timeout, CancellationToken cancellationToken)
    {
        List<string> paths = work.Where(w => RemovedByDevSweep(w.Rule)).SelectMany(w => w.Candidate.Paths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (paths.Count == 0)
        {
            return null;
        }

        IReadOnlyDictionary<string, IReadOnlyList<string>>? open = probe.Snapshot(paths, timeout, cancellationToken);
        if (open is null)
        {
            return new OpenFilesSummary(paths.Count, 0, 0, []);
        }

        int leftOut = 0;
        var programs = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < work.Count; i++)
        {
            if (!RemovedByDevSweep(work[i].Rule))
            {
                continue;
            }

            Candidate candidate = work[i].Candidate;
            var busy = candidate.Paths
                .Select(p => (Path: p, Programs: open.TryGetValue(p, out IReadOnlyList<string>? who) ? who : []))
                .Where(b => b.Programs.Count > 0)
                .ToList();
            if (busy.Count == 0)
            {
                continue;
            }

            programs.UnionWith(busy.SelectMany(b => b.Programs));
            var checks = new List<Check>(candidate.Checks);
            if (busy.Count == candidate.Paths.Count)
            {
                List<string> who = busy.SelectMany(b => b.Programs).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();
                checks.Add(Check.Warning($"{Words.Join(who)} {(who.Count == 1 ? "has" : "have")} files open in it, so DevSweep can't clean it until {(who.Count == 1 ? "that program quits" : "they quit")}."));
                work[i] = work[i] with { Candidate = candidate with { Checks = checks } };
                continue;
            }

            var busyPaths = busy.Select(b => b.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
            leftOut += busyPaths.Count;
            checks.AddRange(busy.Select(b => Check.Warning($"Left out {b.Path}: {Words.Join(b.Programs)} {(b.Programs.Count == 1 ? "has" : "have")} files open in it.")));
            work[i] = work[i] with
            {
                Candidate = candidate with
                {
                    Paths = candidate.Paths.Where(p => !busyPaths.Contains(p)).ToList(),
                    Parts = candidate.Parts.Where(p => !busyPaths.Contains(p.Path)).ToList(),
                    Checks = checks,
                },
            };
        }

        return new OpenFilesSummary(paths.Count, open.Count, leftOut, programs.ToList());
    }

    /// <summary>
    /// Only items DevSweep removes itself (Delete or the Recycle Bin, without administrator rights) are asked about.
    /// Installs removed by their uninstaller (Program Files, the .NET SDKs) are left out: registering thousands of their
    /// files with Restart Manager makes Windows open and scan them, and the uninstaller checks for itself.
    /// </summary>
    private static bool RemovedByDevSweep(Rule rule)
        => rule.Risk != Risk.NeedsAdmin && rule.Actions.Any(a => a.Kind is CleanActionKind.Delete or CleanActionKind.Trash);
}

/// <summary>
/// <see cref="IOpenFiles"/> with the Restart Manager: one session over a sample of every item's files (each folder's
/// own files first, then deeper; at most <see cref="FilesPerPath"/> per path and <see cref="TotalFiles"/> in all). When
/// no program holds any of them, that one answer covers every item. Only when one does are the items asked about one by
/// one, in the time left. DevSweep itself, the search indexer and Defender are not counted: they open files only to
/// read or index them.
/// </summary>
public sealed class RestartManagerOpenFiles : IOpenFiles
{
    public const int FilesPerPath = 1_000;
    public const int TotalFiles = 20_000;

    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase)
    {
        "DevSweep.exe", "devsweep.exe", "SearchIndexer.exe", "SearchProtocolHost.exe", "SearchFilterHost.exe",
        "MsMpEng.exe", "MsSense.exe", "NisSrv.exe", "MpDefenderCoreService.exe",
    };

    public static RestartManagerOpenFiles Instance { get; } = new();

    public IReadOnlyDictionary<string, IReadOnlyList<string>>? Snapshot(IReadOnlyList<string> paths, TimeSpan timeout, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var clock = Stopwatch.StartNew();
        var filesOf = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        int total = 0;
        foreach (string path in paths)
        {
            if (clock.Elapsed > timeout / 2 || total >= TotalFiles)
            {
                break; // The rest stays unanswered: the cleaner asks before removing.
            }

            cancellationToken.ThrowIfCancellationRequested();
            IReadOnlyList<string> files = ItemFiles.CollectShallowFirst(path, Math.Min(FilesPerPath, TotalFiles - total));
            filesOf[path] = files;
            total += files.Count;
        }

        List<string>? everyone = Holders(filesOf.Values.SelectMany(f => f).ToList(), timeout - clock.Elapsed);
        if (everyone is null)
        {
            return null;
        }

        var answer = new Dictionary<string, IReadOnlyList<string>>(StringComparer.OrdinalIgnoreCase);
        if (everyone.Count == 0)
        {
            foreach (string path in filesOf.Keys)
            {
                answer[path] = [];
            }

            return answer;
        }

        foreach ((string path, IReadOnlyList<string> files) in filesOf)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (clock.Elapsed >= timeout)
            {
                break;
            }

            if (Holders(files, timeout - clock.Elapsed) is { } who)
            {
                answer[path] = who;
            }
        }

        return answer;
    }

    /// <summary>The programs holding any of <paramref name="files"/>, or null when Restart Manager failed or ran out of time.</summary>
    private static List<string>? Holders(IReadOnlyList<string> files, TimeSpan limit)
    {
        if (files.Count == 0)
        {
            return [];
        }

        if (limit <= TimeSpan.Zero)
        {
            return null;
        }

        Task<IReadOnlyList<LockingProcess>?> query = Task.Run(() =>
        {
            try
            {
                return (IReadOnlyList<LockingProcess>?)FileLocks.Find(files.Select(FileLocks.RmPath).OfType<string>().ToList());
            }
            catch (Win32Exception)
            {
                return null;
            }
        });

        // Restart Manager can't be cancelled; a late answer is dropped (it only reads).
        if (!query.Wait(limit))
        {
            return null;
        }

        return query.Result?
            .Where(p => !Ignored.Contains(p.ExecutableName ?? p.Name))
            .Select(p => p.ExecutableName is { Length: > 4 } exe && exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? exe[..^4] : p.Name)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
