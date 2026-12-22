using System.Collections.Concurrent;
using System.Diagnostics;
using System.Globalization;
using DevSweep.Core.Platform;
using DevSweep.Core.Projects.Discovery;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Projects.GitHub;
using DevSweep.Core.Projects.Storage;

namespace DevSweep.Core.Projects;

/// <summary>The stages of a Projects refresh, cheapest first.</summary>
public enum ProjectsScanStage
{
    /// <summary>A: the clones on this PC are listed (no git, no walk); their checks and sizes are pending.</summary>
    Discovered,

    /// <summary>B: some clones are checked; the rest are pending.</summary>
    Checking,

    /// <summary>B done: every clone is checked.</summary>
    Checked,

    /// <summary>C done: GitHub's repositories, for every account.</summary>
    GitHub,

    /// <summary>D: some sizes are measured.</summary>
    Sizing,

    /// <summary>D done: every size is measured (or from the cache).</summary>
    Sized,
}

/// <summary>What a refresh knows so far: sent after each stage, and as rows fill in (at most about ten times a second).</summary>
public sealed record ProjectsScanUpdate(ProjectsScanStage Stage, ProjectsSnapshot Snapshot);

/// <summary>How long each stage of a refresh took, from its start (null until the stage is done).</summary>
public sealed record ProjectsScanTimings
{
    public TimeSpan? FirstRows { get; init; }

    public TimeSpan? SafetyDone { get; init; }

    /// <summary>GitHub answered (or was not asked).</summary>
    public TimeSpan? GitHubDone { get; init; }

    public TimeSpan? SizesDone { get; init; }

    public int Repos { get; init; }

    /// <summary>Folders walked to measure them.</summary>
    public int SizesMeasured { get; init; }

    /// <summary>Sizes taken from the cache (the folder had not changed).</summary>
    public int SizesFromCache { get; init; }

    /// <summary>True once the safety checks and GitHub are done (only sizes may still be measured).</summary>
    public bool Checked => SafetyDone is not null && GitHubDone is not null;

    /// <summary>"40 repos · first rows 0.21 s · safety 3.40 s · GitHub 1.02 s · sizes 6.10 s (12 measured, 28 from the cache)".</summary>
    public string Line => string.Create(CultureInfo.InvariantCulture,
        $"{Repos} repos · first rows {Seconds(FirstRows)} · safety {Seconds(SafetyDone)} · GitHub {Seconds(GitHubDone)} · sizes {Seconds(SizesDone)} ({SizesMeasured} measured, {SizesFromCache} from the cache)");

    private static string Seconds(TimeSpan? time) => time is { } t ? t.TotalSeconds.ToString("0.00", CultureInfo.InvariantCulture) + " s" : "-";
}

/// <summary>
/// One staged refresh (P10): A lists the clones from their <c>.git</c> files, B checks each in parallel, C asks GitHub for every
/// account in parallel (while B runs), D measures the sizes that are not in the cache in the background (a short limit first, then a
/// longer one for the big folders). Every stage reports a whole snapshot, so a list on screen is updated in place and never blanked.
/// </summary>
internal sealed class ProjectsScan(ProjectsService service, ProjectsScanOptions options)
{
    /// <summary>A cached size older than this is measured again even when the folder looks the same.</summary>
    private static readonly TimeSpan SizeCacheAge = TimeSpan.FromDays(3);

    private readonly Lock _lock = new();
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly List<string> _messages = [];
    private readonly ConcurrentDictionary<string, CachedSize> _sizes = new(StringComparer.OrdinalIgnoreCase);
    private LocalClone[] _local = [];
    private IReadOnlyList<RemoteRepo> _remote = [];
    private GitHubAccounts? _accounts;
    private FinderResult _search = new();
    private IReadOnlyList<WslDistro> _distros = [];
    private ProjectsScanTimings _timings = new();
    private long _lastEmit = -1000;
    private int _measured;
    private int _fromCache;

    public async Task<ProjectsSnapshot> RunAsync(CancellationToken cancellationToken)
    {
        bool github = service.Features.Accounts && options.IncludeGitHub;
        ProjectsCache cache = service.Store.Cache;
        if (github)
        {
            // Until GitHub answers, its repositories are what it said last time (so they don't vanish and come back).
            _remote = cache.Remote;
            _accounts = cache.Accounts;
        }

        // ---- A: discovery ----
        IReadOnlyList<string> roots = service.Roots(options);
        options.Progress?.Report("Looking for projects");
        List<string> remembered = [.. service.Store.State.Known.Where(k => k.RemovedAt is null && k.LastPath is not null).Select(k => k.LastPath!).Concat(service.Store.State.DeepRepos)];
        IReadOnlyList<WslDistro> distros = options.IncludeWsl && remembered.Exists(WslDiscovery.IsWslPath)
            ? await WslDiscovery.ListAsync(service.Wsl, cancellationToken).ConfigureAwait(false)
            : [];
        var running = distros.Where(d => d.Running).Select(d => d.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> wslPaths = [.. remembered.Where(p => WslDiscovery.IsWslPath(p) && WslDiscovery.DistroOf(p) is { } d && running.Contains(d)).Distinct(StringComparer.OrdinalIgnoreCase)];
        remembered.RemoveAll(WslDiscovery.IsWslPath);
        var inspector = new CloneInspector(service.Git, service.Measurer, RemoteUrls.SshAliasesFromProfile(service.Profile)) { MeasureLimit = options.FullSizeLimit };
        IReadOnlyList<string> excluded = Safety.ExcludedFolders.Normalize(options.ExcludedFolders ?? service.ExcludedFolders);
        FinderResult search = await Task.Run(() => ProjectFinder.Find(roots, remembered, cancellationToken: cancellationToken, excluded: excluded), cancellationToken).ConfigureAwait(false);
        LocalClone[] found = await Task.Run(() => search.Repos.Select(r => inspector.Discover(r, CachedSizeFor(cache, r.Path))).ToArray(), cancellationToken).ConfigureAwait(false);
        List<LocalClone> wsl = await Task.Run(() => service.WslClones(wslPaths), cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            _search = search;
            _distros = distros;
            _local = [.. found, .. wsl];
            if (service.Git.Program is null)
            {
                _messages.Add("git isn't installed, so projects could not be checked (Git for Windows: winget install Git.Git).");
            }

            _timings = _timings with { FirstRows = _clock.Elapsed, Repos = _local.Length, GitHubDone = github ? null : TimeSpan.Zero };
        }

        service.RememberClones(found);
        Emit(ProjectsScanStage.Discovered, force: true);

        // ---- C (network) while B (git on this PC) runs ----
        Task gitHub = github ? GitHubAsync(cancellationToken) : Task.CompletedTask;

        // ---- B: safety, in parallel ----
        await ForEachAsync(Enumerable.Range(0, search.Repos.Count), options.Parallelism, async i =>
        {
            options.Progress?.Report("Checking " + search.Repos[i].Path);
            LocalClone current;
            lock (_lock)
            {
                current = _local[i];
            }

            LocalClone checkedClone = await inspector.CheckAsync(search.Repos[i], current, cancellationToken: cancellationToken).ConfigureAwait(false);
            if (current.SizePending && !checkedClone.SizePending)
            {
                Remember(checkedClone, full: true); // A folder that may be in OneDrive was walked before git ran.
            }

            lock (_lock)
            {
                _local[i] = checkedClone;
            }

            Emit(ProjectsScanStage.Checking, force: false);
        }, cancellationToken).ConfigureAwait(false);
        lock (_lock)
        {
            _timings = _timings with { SafetyDone = _clock.Elapsed };
        }

        Emit(ProjectsScanStage.Checked, force: true);

        // ---- D: sizes, in the background of the list ----
        Task sizes = options.MeasureSizes ? SizesAsync(inspector, search.Repos.Count, cancellationToken) : Task.CompletedTask;
        await Task.WhenAll(gitHub, sizes).ConfigureAwait(false);
        lock (_lock)
        {
            _timings = _timings with { SizesDone = _clock.Elapsed, SizesMeasured = _measured, SizesFromCache = _fromCache };
        }

        ProjectsSnapshot final = Snapshot();
        options.Updates?.Report(new ProjectsScanUpdate(ProjectsScanStage.Sized, final));
        Save(final, github);
        service.Store.LogTiming(_timings.Line + (options.Roots is null ? string.Empty : " (chosen folders)"));
        return final;
    }

    /// <summary>The snapshot for what is known now.</summary>
    private ProjectsSnapshot Snapshot()
    {
        lock (_lock)
        {
            return new ProjectsSnapshot
            {
                Projects = ProjectMerger.Merge(_local, _remote, service.Store.State),
                Accounts = _accounts,
                Search = _search,
                DeepSearch = service.Store.State.LastDeepSearch,
                Wsl = _distros,
                Messages = [.. _messages],
                Features = service.Features,
                Identities = service.Store.State.Identities,
                Elapsed = _clock.Elapsed,
                Date = DateTimeOffset.UtcNow,
                Timings = _timings,
            };
        }
    }

    /// <summary>Reports what is known now; row-by-row updates at most every 100 ms, stage ends always.</summary>
    private void Emit(ProjectsScanStage stage, bool force)
    {
        if (options.Updates is null)
        {
            return;
        }

        lock (_lock)
        {
            long now = _clock.ElapsedMilliseconds;
            if (!force && now - _lastEmit < 100)
            {
                return;
            }

            _lastEmit = now;
            options.Updates.Report(new ProjectsScanUpdate(stage, Snapshot()));
        }
    }

    private async Task GitHubAsync(CancellationToken cancellationToken)
    {
        options.Progress?.Report("Asking GitHub");
        GitHubAccounts accounts = await service.GitHubCli.AccountsAsync(cancellationToken).ConfigureAwait(false);
        var messages = new List<string>();
        if (accounts.Message is { } m)
        {
            messages.Add(m);
        }

        // Every account at once.
        (IReadOnlyList<RemoteRepo> Repos, string? Error)[] lists = await Task.WhenAll(accounts.Accounts.Select(async Task<(IReadOnlyList<RemoteRepo> Repos, string? Error)> (GitHubAccount account) =>
        {
            (GitHubToken? token, string? error) = await service.GitHubCli.TokenAsync(account.Login, cancellationToken).ConfigureAwait(false);
            if (token is null)
            {
                return ([], $"Couldn't list {account.Login}'s repositories: {error}");
            }

            try
            {
                return (await service.Api.ListReposAsync(token, cancellationToken).ConfigureAwait(false), null);
            }
            catch (Exception ex) when (ex is GitHubApiException or HttpRequestException)
            {
                return ([], $"Couldn't list {account.Login}'s repositories: {ex.Message}");
            }
        })).ConfigureAwait(false);
        messages.AddRange(lists.Select(l => l.Error).OfType<string>());
        IReadOnlyList<RemoteRepo> merged = GitHubApi.MergeAccounts(lists.SelectMany(l => l.Repos));
        service.Store.Update(s => s with
        {
            Known = s.Known.Select(k => merged.FirstOrDefault(r => r.NameWithOwner.Equals(k.NameWithOwner, StringComparison.OrdinalIgnoreCase)) is { } r
                ? k with { Account = r.Account, IsPrivate = r.IsPrivate, RemoteKB = r.DiskUsageKB }
                : k).ToList(),
        });
        lock (_lock)
        {
            _accounts = accounts;
            _remote = merged;
            _messages.AddRange(messages);
            _timings = _timings with { GitHubDone = _clock.Elapsed };
        }

        Emit(ProjectsScanStage.GitHub, force: true);
    }

    /// <summary>Measures every size that is not in the cache: first with the short limit, then the folders that ran out of time with the long one.</summary>
    private async Task SizesAsync(CloneInspector inspector, int clones, CancellationToken cancellationToken)
    {
        List<int> quick;
        lock (_lock)
        {
            quick = [.. Enumerable.Range(0, clones).Where(i => _local[i].SizePending)];
            _fromCache = Enumerable.Range(0, clones).Count(i => !_local[i].SizePending && !_local[i].InCloudFolder);
        }

        await ForEachAsync(quick, 4, i => MeasureAsync(inspector, i, options.QuickSizeLimit, cancellationToken), cancellationToken).ConfigureAwait(false);

        // Folders that ran out of time (now, or when they were cached) get the long limit, two at a time.
        List<int> slow;
        lock (_lock)
        {
            slow = [.. Enumerable.Range(0, clones).Where(i => !_local[i].SizeComplete && !_local[i].InCloudFolder && _local[i].Safety?.State != SafetyState.NotChecked)];
        }

        await ForEachAsync(slow, 2, i => MeasureAsync(inspector, i, options.FullSizeLimit, cancellationToken), cancellationToken).ConfigureAwait(false);
    }

    private async Task MeasureAsync(CloneInspector inspector, int index, TimeSpan limit, CancellationToken cancellationToken)
    {
        string path;
        lock (_lock)
        {
            path = _local[index].Path;
        }

        WalkResult size = await Task.Run(() => inspector.MeasureSize(path, limit, cancellationToken), cancellationToken).ConfigureAwait(false);
        LocalClone updated;
        lock (_lock)
        {
            _measured++;
            updated = _local[index] = _local[index] with
            {
                Size = Math.Max(size.Bytes, _local[index].SizeComplete ? 0 : _local[index].Size),
                SizeComplete = size.Complete,
                SizePending = false,
                InCloudFolder = _local[index].InCloudFolder || size.CloudDirectories > 0 || size.CloudPlaceholderCount > 0,
            };
        }

        Remember(updated, full: limit >= options.FullSizeLimit);
        Emit(ProjectsScanStage.Sizing, force: false);
    }

    /// <summary>Keeps a measured size for the next refresh (a complete one, or the best a long walk could do).</summary>
    private void Remember(LocalClone clone, bool full)
    {
        if ((clone.SizeComplete || full) && CloneInspector.SizeStamp(clone.Path) is { } stamp)
        {
            _sizes[clone.Path] = new CachedSize { Bytes = clone.Size, Complete = clone.SizeComplete, Stamp = stamp, MeasuredAt = DateTimeOffset.UtcNow };
        }
    }

    private CachedSize? CachedSizeFor(ProjectsCache cache, string path)
    {
        if (!options.UseSizeCache || !cache.Sizes.TryGetValue(path, out CachedSize? size) || DateTimeOffset.UtcNow - size.MeasuredAt > SizeCacheAge)
        {
            return null;
        }

        if (CloneInspector.SizeStamp(path) != size.Stamp)
        {
            return null;
        }

        return size;
    }

    /// <summary>Saves the sizes, and the list when this was a refresh of the usual folders (not a CLI run on chosen ones).</summary>
    private void Save(ProjectsSnapshot final, bool github)
    {
        service.Store.UpdateCache(c =>
        {
            var sizes = new Dictionary<string, CachedSize>(c.Sizes, StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, CachedSize> size in _sizes)
            {
                sizes[size.Key] = size.Value;
            }

            if (options.Roots is not null)
            {
                return c with { Sizes = sizes };
            }

            lock (_lock)
            {
                return c with
                {
                    Date = final.Date,
                    Projects = [.. final.Projects],
                    Remote = github ? [.. _remote] : c.Remote,
                    Accounts = github ? _accounts : c.Accounts,
                    Search = final.Search,
                    Wsl = [.. final.Wsl],
                    Sizes = sizes,
                };
            }
        });
    }

    private static async Task ForEachAsync(IEnumerable<int> items, int parallelism, Func<int, Task> body, CancellationToken cancellationToken)
    {
        using var gate = new SemaphoreSlim(Math.Max(1, parallelism));
        await Task.WhenAll(items.Select(async i =>
        {
            await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await body(i).ConfigureAwait(false);
            }
            finally
            {
                gate.Release();
            }
        })).ConfigureAwait(false);
    }
}
