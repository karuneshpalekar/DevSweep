using DevSweep.Core.Cleaning;
using DevSweep.Core.Locations;
using DevSweep.Core.Modules;
using DevSweep.Core.Platform;
using DevSweep.Core.Platform.Quarantine;
using DevSweep.Core.Platform.Recycling;
using DevSweep.Core.Projects.Actions;
using DevSweep.Core.Projects.Discovery;
using DevSweep.Core.Projects.Editors;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Projects.GitHub;
using DevSweep.Core.Projects.Storage;
using DevSweep.Core.Safety;
using DevSweep.Core.Scanning;

namespace DevSweep.Core.Projects;

/// <summary>What a Projects refresh should do.</summary>
public sealed record ProjectsScanOptions
{
    /// <summary>Folders to search instead of the defaults (workspace, Settings' folders, common roots).</summary>
    public IReadOnlyList<string>? Roots { get; init; }

    /// <summary>Folders searched in addition to the defaults (the folders added in Settings or on the Projects page).</summary>
    public IReadOnlyList<string>? ExtraRoots { get; init; }

    /// <summary>Re-check WSL repositories found earlier (running distributions only; a stopped one is never started).</summary>
    public bool IncludeWsl { get; init; } = true;

    /// <summary>Ask GitHub for each account's repositories (needs the accounts feature).</summary>
    public bool IncludeGitHub { get; init; } = true;

    /// <summary>Clones checked at once (stage B).</summary>
    public int Parallelism { get; init; } = Math.Clamp(Environment.ProcessorCount, 4, 8);

    /// <summary>Measure the folders' sizes (stage D); without it, sizes come only from the cache.</summary>
    public bool MeasureSizes { get; init; } = true;

    /// <summary>Use sizes measured earlier when the folder has not changed.</summary>
    public bool UseSizeCache { get; init; } = true;

    /// <summary>The first measurement of a folder stops after this ("at least N").</summary>
    public TimeSpan QuickSizeLimit { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Folders that ran out of time are measured again with this limit, two at a time.</summary>
    public TimeSpan FullSizeLimit { get; init; } = TimeSpan.FromSeconds(60);

    public IProgress<string>? Progress { get; init; }

    /// <summary>Folders never searched (Settings, Folders DevSweep never scans); null reads the saved list.</summary>
    public IReadOnlyList<string>? ExcludedFolders { get; init; }

    /// <summary>A snapshot after each stage, and as rows fill in (P10: the list on screen is updated in place).</summary>
    public IProgress<ProjectsScanUpdate>? Updates { get; init; }
}

/// <summary>Per-account numbers for the Accounts tab.</summary>
public sealed record AccountSummary(string Login, bool IsActive, int Repos, int OnDisk, long Bytes, GitIdentity? Identity)
{
    /// <summary>"Not set. Projects downloaded with this account use your global Git identity."</summary>
    public bool IdentityMissing => Identity is null || Identity.IsBlank;
}

/// <summary>Clones from an owner nobody here is signed in as.</summary>
public sealed record OutsideOwner(string Owner, int Projects, long Bytes);

/// <summary>What a "Find all repos on this PC" run did.</summary>
public sealed record DeepSearchOutcome(DeepSearchResult Local, WslSearchResult? Wsl, DeepSearchSummary Summary);

/// <summary>Everything the Projects place shows after a refresh (view-model friendly: immutable, no live objects).</summary>
public sealed record ProjectsSnapshot
{
    public IReadOnlyList<Project> Projects { get; init; } = [];

    public GitHubAccounts? Accounts { get; init; }

    public FinderResult Search { get; init; } = new();

    /// <summary>What the last "Find all repos on this PC" covered; null when it was never run.</summary>
    public DeepSearchSummary? DeepSearch { get; init; }

    /// <summary>The WSL distributions and whether each is running (a stopped one is not searched).</summary>
    public IReadOnlyList<WslDistro> Wsl { get; init; } = [];

    /// <summary>Problems worth showing ("Couldn't list X's repositories: ...").</summary>
    public IReadOnlyList<string> Messages { get; init; } = [];

    public ProjectsFeatures Features { get; init; } = ProjectsFeatures.All;

    /// <summary>The saved commit identity per account.</summary>
    public IReadOnlyDictionary<string, GitIdentity> Identities { get; init; } = new Dictionary<string, GitIdentity>();

    public TimeSpan Elapsed { get; init; }

    /// <summary>How long each stage of the refresh took (null for a list read from the cache).</summary>
    public ProjectsScanTimings? Timings { get; init; }

    public DateTimeOffset Date { get; init; }

    public IReadOnlyList<AccountSummary> AccountSummaries
        => (Accounts?.Accounts ?? []).Select(a =>
        {
            List<Project> mine = Projects.Where(p => string.Equals(p.Account, a.Login, StringComparison.OrdinalIgnoreCase)).ToList();
            return new AccountSummary(a.Login, a.IsActive, mine.Count(p => p.OnGitHub), mine.Count(p => p.OnDisk), mine.Sum(p => p.LocalSize),
                Identities.FirstOrDefault(i => i.Key.Equals(a.Login, StringComparison.OrdinalIgnoreCase)).Value);
        }).ToList();

    public IReadOnlyList<OutsideOwner> OutsideOwners
    {
        get
        {
            HashSet<string> signedIn = (Accounts?.Accounts ?? []).Select(a => a.Login).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return Projects.Where(p => p.OnDisk && p.OnGitHub && p.Account is null && !signedIn.Contains(p.Owner))
                .GroupBy(p => p.Owner, StringComparer.OrdinalIgnoreCase)
                .Select(g => new OutsideOwner(g.Key, g.Count(), g.Sum(p => p.LocalSize)))
                .OrderByDescending(o => o.Bytes)
                .ToList();
        }
    }
}

/// <summary>
/// The Projects place for the CLI and the app (M4): refresh (find clones, check each, list
/// every account's repositories, join them), check one folder (optionally after a fetch),
/// the idle list, download, remove, publish, add by URL, identities, push and sign-in in a
/// visible window, and the activity trail. Each tab refuses to run when its flag is off.
/// </summary>
public sealed class ProjectsService
{
    private readonly ISystemEnvironment _environment;
    private readonly Func<bool, IReadOnlyList<string>> _driveRoots;
    private readonly IEditorEnvironment? _editorEnvironment;
    private IReadOnlyList<EditorInfo>? _editors;

    public ProjectsService(
        ProjectsFeatures features, IGit git, IGitHubCli gh, GitHubApi api, ProjectStore store, ISystemEnvironment environment,
        ISecretCheck? secrets = null, IItemMeasurer? measurer = null, IWslSource? wsl = null, Func<bool, IReadOnlyList<string>>? driveRoots = null,
        IEditorEnvironment? editors = null)
    {
        Wsl = wsl ?? new WindowsWslSource();
        _driveRoots = driveRoots ?? Discovery.DeepSearch.DriveRoots;
        _editorEnvironment = editors;
        Features = features ?? throw new ArgumentNullException(nameof(features));
        Git = git ?? throw new ArgumentNullException(nameof(git));
        GitHubCli = gh ?? throw new ArgumentNullException(nameof(gh));
        Api = api ?? throw new ArgumentNullException(nameof(api));
        Store = store ?? throw new ArgumentNullException(nameof(store));
        _environment = environment ?? throw new ArgumentNullException(nameof(environment));
        Secrets = secrets ?? HealthSecretCheck.Instance;
        Measurer = measurer;
        Checker = new SafetyChecker(git);
    }

    public ProjectsFeatures Features { get; }

    public IGit Git { get; }

    public IGitHubCli GitHubCli { get; }

    public GitHubApi Api { get; }

    public ProjectStore Store { get; }

    public ISecretCheck Secrets { get; }

    public IItemMeasurer? Measurer { get; }

    public SafetyChecker Checker { get; }

    public IWslSource Wsl { get; }

    /// <summary>The service on the engine's machine, or null when <c>module:projects</c> is off.</summary>
    public static ProjectsService? Create(DevSweepEngine engine, HttpClient http, ProjectStore? store = null)
    {
        ArgumentNullException.ThrowIfNull(engine);
        IReadOnlyList<ProjectsFeatures> registered = engine.Services<ProjectsFeatures>();
        ProjectsFeatures? features = registered.Count > 0 ? registered[0] : null;
        return features is null
            ? null
            : new ProjectsService(features, GitCli.Default, GitHub.GitHubCli.Default, new GitHubApi(http), store ?? new ProjectStore(), engine.Environment);
    }

    public string Profile => _environment.KnownFolder("Profile") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    /// <summary>Folders DevSweep never scans, as saved in Settings (<c>%LOCALAPPDATA%\DevSweep\excluded-folders.json</c>).</summary>
    public IReadOnlyList<string> ExcludedFolders
        => new Safety.ExcludedFolders(_environment.KnownFolder("LocalAppData") is { } local ? Safety.ExcludedFolders.FileUnder(local) : null).Folders;

    /// <summary>The folders a refresh searches.</summary>
    public IReadOnlyList<string> Roots(ProjectsScanOptions? options = null)
        => [.. (options?.Roots ?? ProjectFinder.DefaultRoots(_environment, Store.State.ProjectRoots, Store.State.WorkspaceRoot ?? Path.Join(Profile, "Code")))
            .Concat(options?.ExtraRoots ?? []).Distinct(StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Refreshes the list in stages (P10): the clones on this PC first (no git, no walk), then each one's safety check in parallel
    /// while GitHub is asked for every account, then the sizes that are not in the cache. <see cref="ProjectsScanOptions.Updates"/>
    /// gets a snapshot after each stage; the returned snapshot is the finished one.
    /// </summary>
    public Task<ProjectsSnapshot> ScanAsync(ProjectsScanOptions? options = null, CancellationToken cancellationToken = default)
        => new ProjectsScan(this, options ?? new ProjectsScanOptions()).RunAsync(cancellationToken);

    /// <summary>
    /// The list saved by the last refresh, to show the moment Projects opens; null when there is none. A project whose folder is gone
    /// (removed here or elsewhere) is shown as removed, never as present.
    /// </summary>
    public ProjectsSnapshot? CachedSnapshot()
    {
        ProjectsCache cache = Store.Cache;
        if (!cache.HasList)
        {
            return null;
        }

        List<string> gone = [.. cache.Projects
            .Where(p => p.LocalPath is { } path && !p.IsWsl && !path.StartsWith(@"\\", StringComparison.Ordinal)
                && Detectors.FileProbe.Stat(Path.Join(path, ".git")) is null)
            .Select(p => p.Id)];
        IReadOnlyList<Project> projects = ProjectMerger.MarkRemoved(cache.Projects, gone);
        return new ProjectsSnapshot
        {
            Projects = [.. projects.Select(p => p with { SafetyPending = false, SizePending = p.SizePending && p.LocalSize == 0 })],
            Accounts = cache.Accounts,
            Search = cache.Search ?? new FinderResult(),
            DeepSearch = Store.State.LastDeepSearch,
            Wsl = cache.Wsl,
            Features = Features,
            Identities = Store.State.Identities,
            Date = cache.Date,
        };
    }

    /// <summary>
    /// Checks one folder again (after a download, a publish or a push): the clone on its own, joined with what GitHub said about it
    /// (<paramref name="remote"/>, else what is remembered). Null when the folder is not a git repository. The cache is updated too.
    /// </summary>
    public async Task<Project?> InspectProjectAsync(string folder, RemoteRepo? remote = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(folder);
        string path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
        if (Detectors.FileProbe.Stat(Path.Join(path, ".git")) is not { } git)
        {
            return null;
        }

        var repo = new FoundRepo(path, git.IsCloudPlaceholder);
        var inspector = new CloneInspector(Git, Measurer, RemoteUrls.SshAliasesFromProfile(Profile));
        LocalClone clone = await inspector.CheckAsync(repo, inspector.Discover(repo), cancellationToken: cancellationToken).ConfigureAwait(false);
        if (clone.SizePending)
        {
            WalkResult size = await Task.Run(() => inspector.MeasureSize(path, TimeSpan.FromSeconds(5), cancellationToken), cancellationToken).ConfigureAwait(false);
            clone = clone with { Size = size.Bytes, SizeComplete = size.Complete, SizePending = false };
        }

        RememberClones([clone]);
        Project? project = ProjectMerger.Merge([clone], remote is null ? Array.Empty<RemoteRepo>() : [remote], Store.State)
            .FirstOrDefault(p => string.Equals(p.LocalPath, path, StringComparison.OrdinalIgnoreCase));
        if (project is not null)
        {
            Store.UpdateCache(c => c.HasList ? c with { Projects = [.. ProjectMerger.Upsert(c.Projects, project)] } : c);
        }

        return project;
    }

    /// <summary>
    /// "Find all repos on this PC": walks every fixed drive (and removable ones when chosen), then the running WSL distributions,
    /// reading folder names only. What it found is remembered (so later refreshes re-check those folders directly) and a summary of what it
    /// covered is kept for the Projects page. Cancelling keeps what was found so far and flags the summary as partial.
    /// </summary>
    public async Task<DeepSearchOutcome> DeepSearchAsync(IProgress<DeepSearchProgress>? progress = null, bool? includeRemovable = null, CancellationToken cancellationToken = default)
    {
        bool removable = includeRemovable ?? Store.State.SearchRemovableDrives;
        IReadOnlyList<string> drives = _driveRoots(removable);
        DeepSearchResult local = await Discovery.DeepSearch.RunAsync(new DeepSearchOptions { Roots = drives, Progress = progress }, cancellationToken).ConfigureAwait(false);
        WslSearchResult? wsl = null;
        if (local.Stopped != DeepSearchStop.Cancelled)
        {
            wsl = await WslDiscovery.SearchAsync(Wsl, progress: progress, cancellationToken: cancellationToken).ConfigureAwait(false);
        }

        List<string> found = [.. local.Repos.Select(r => r.Path), .. wsl?.Repos.Select(r => r.Path) ?? []];
        bool complete = local.Complete && (wsl?.Complete ?? true);
        var summary = new DeepSearchSummary
        {
            Date = DateTimeOffset.UtcNow,
            Roots = [.. local.Roots, .. (wsl?.Distros ?? []).Where(d => d.Running).Select(d => d.Root)],
            Folders = local.FoldersVisited + (wsl?.Folders ?? 0),
            Repos = found.Count,
            Seconds = local.Elapsed.TotalSeconds,
            Complete = complete,
            Unreadable = local.Unreadable,
            CloudOnly = local.CloudOnly,
            CloudOnlySample = [.. local.CloudOnlySample],
            LinksNotFollowed = local.LinksNotFollowed,
            BareRepos = local.BareRepos,
        };
        Store.Update(s => s with
        {
            DeepSearchConsent = true,
            DeepRepos = complete ? found : [.. s.DeepRepos.Concat(found).Distinct(StringComparer.OrdinalIgnoreCase)],
            LastDeepSearch = summary,
        });
        Store.Log(ActivityKind.Search, "This PC", string.Create(System.Globalization.CultureInfo.InvariantCulture,
            $"Looked through {summary.Folders:N0} folders on {drives.Count} drive{(drives.Count == 1 ? string.Empty : "s")} and found {found.Count} repositor{(found.Count == 1 ? "y" : "ies")}{(complete ? string.Empty : " (stopped early)")}"));
        return new DeepSearchOutcome(local, wsl, summary);
    }

    /// <summary>Remembers the answer to "Look for projects everywhere on this PC?".</summary>
    public void SetDeepSearchConsent(bool allowed) => Store.Update(s => s with { DeepSearchConsent = allowed });

    public void SetSearchRemovableDrives(bool include) => Store.Update(s => s with { SearchRemovableDrives = include });

    public void SetWorkspaceRoot(string? folder) => Store.Update(s => s with { WorkspaceRoot = string.IsNullOrWhiteSpace(folder) ? null : folder });

    /// <summary>Where downloads go by default: <c>&lt;this&gt;\&lt;account&gt;\&lt;name&gt;</c>.</summary>
    public string WorkspaceRoot => Store.State.WorkspaceRoot ?? Path.Join(Profile, "Code");

    /// <summary>The editors found on this PC (looked for once).</summary>
    public IReadOnlyList<EditorInfo> Editors() => _editors ??= EditorDetector.Detect(_editorEnvironment);

    public void SetDefaultEditor(string? id) => Store.Update(s => s with { DefaultEditor = string.IsNullOrWhiteSpace(id) ? null : id });

    /// <summary>
    /// Opens the project's folder in the chosen editor (else the first found, else File Explorer) and counts it as opened now.
    /// Returns what was used ("Visual Studio Code" or "File Explorer").
    /// </summary>
    public string OpenInEditor(Project project)
    {
        ArgumentNullException.ThrowIfNull(project);
        string path = project.LocalPath ?? throw new InvalidOperationException($"{project.NameWithOwner} isn't on this PC.");
        EditorInfo? editor = EditorDetector.Choose(Editors(), Store.State.DefaultEditor);
        EditorDetector.Open(editor, path);
        Store.Update(s => s with { LastOpened = new Dictionary<string, DateTimeOffset>(s.LastOpened, StringComparer.OrdinalIgnoreCase) { [project.NameWithOwner] = DateTimeOffset.UtcNow } });
        return editor?.Name ?? "File Explorer";
    }

    /// <summary>Opens a visible window that installs the GitHub CLI with winget (nothing runs until the person presses Enter).</summary>
    public static TerminalLaunch InstallGitHubCli() => TerminalLauncher.Open(TerminalLauncher.InstallGitHubCli());

    /// <summary>Checks one folder now; with <paramref name="fetch"/>, after <c>git fetch</c> as the project's account.</summary>
    public async Task<RemovalSafety> CheckAsync(string folder, bool fetch = false, string? account = null, CancellationToken cancellationToken = default)
    {
        GitCall? call = null;
        if (fetch)
        {
            GitHubToken? token = null;
            if (Features.Accounts && account is not null)
            {
                (token, _) = await GitHubCli.TokenAsync(account, cancellationToken).ConfigureAwait(false);
            }

            call = GitCredentials.For(GitHubCli.Program, token, TimeSpan.FromMinutes(3));
            Store.Log(ActivityKind.Fetch, folder, "Fetched to compare with the remote" + (account is null ? string.Empty : " as " + account));
        }

        return await Checker.CheckAsync(folder, new SafetyCheckOptions { Fetch = fetch, FetchCall = call, CheckLocks = true }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The Cleanup list for <paramref name="days"/> (the saved choice when null), sizes re-measured exactly when asked.</summary>
    public async Task<IdleCleanupResult> IdleAsync(ProjectsSnapshot snapshot, int? days = null, bool exact = true, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        Require(Features.Cleanup, ProjectsFeatures.CleanupFlag);
        int d = IdleCleanup.Clamp(days ?? Store.State.IdleDays);
        if (days is not null && d != Store.State.IdleDays)
        {
            Store.Update(s => s with { IdleDays = d });
        }

        IdleCleanupResult list = IdleCleanup.List(snapshot.Projects, d, DateTimeOffset.UtcNow);
        return exact ? await IdleCleanup.MeasureExactAsync(list, cancellationToken: cancellationToken).ConfigureAwait(false) : list;
    }

    /// <summary>The signed-in account a project uses: its own when signed in, else the active one, else the first (the Mac <c>credentialAccount</c>).</summary>
    public static string? CredentialAccount(Project project, GitHubAccounts? accounts)
    {
        ArgumentNullException.ThrowIfNull(project);
        IReadOnlyList<GitHubAccount> list = accounts?.Accounts ?? [];
        if (project.Account is { } a && list.Any(x => x.Login.Equals(a, StringComparison.OrdinalIgnoreCase)))
        {
            return a;
        }

        return list.FirstOrDefault(x => x.IsActive)?.Login ?? (list.Count > 0 ? list[0].Login : null);
    }

    public DownloadPlan PlanDownload(Project project, CloneStrategy strategy, string? destination = null, string? account = null)
        => Downloader.Plan(DownloadRequestFor(project, strategy, destination, account));

    public Task<DownloadResult> DownloadAsync(Project project, CloneStrategy strategy, string? destination = null, string? account = null, string? cloneUrl = null, CancellationToken cancellationToken = default)
    {
        Require(Features.Accounts || cloneUrl is not null, ProjectsFeatures.AccountsFlag);
        return new Downloader(Git, GitHubCli, Store, Measurer).DownloadAsync(DownloadRequestFor(project, strategy, destination, account) with { CloneUrl = cloneUrl }, cancellationToken);
    }

    /// <summary>Removes a fully backed-up project with the M1 cleaner (Recycle Bin or quarantine, History). <paramref name="cleaner"/> defaults to the user's.</summary>
    public Task<RemoveResult> RemoveAsync(Project project, Cleaner? cleaner = null, bool acknowledgeLoss = false, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(project);
        cleaner ??= DefaultCleaner(project.LocalPath);
        return RemoveAndForgetAsync(project, cleaner, acknowledgeLoss, cancellationToken);
    }

    /// <summary>Removes, then marks the project removed in the cache at once, so the next time Projects opens it is not shown as present.</summary>
    private async Task<RemoveResult> RemoveAndForgetAsync(Project project, Cleaner cleaner, bool acknowledgeLoss, CancellationToken cancellationToken)
    {
        RemoveResult result = await new ProjectRemover(Checker, cleaner, Store).RemoveAsync(project, acknowledgeLoss, cancellationToken).ConfigureAwait(false);
        if (result.Succeeded)
        {
            Store.UpdateCache(c => c with
            {
                Projects = c.HasList ? [.. ProjectMerger.MarkRemoved(c.Projects, [project.Id])] : c.Projects,
                Sizes = new Dictionary<string, CachedSize>(c.Sizes.Where(x => !string.Equals(x.Key, project.LocalPath, StringComparison.OrdinalIgnoreCase)), StringComparer.OrdinalIgnoreCase),
            });
        }

        return result;
    }

    public Task<PublishPreview> PreviewPublishAsync(PublishRequest request, CancellationToken cancellationToken = default)
        => new Publisher(Git, GitHubCli, Api, Store, Secrets, Measurer).PreviewAsync(request, cancellationToken);

    public Task<PublishResult> PublishAsync(PublishRequest request, CancellationToken cancellationToken = default)
    {
        Require(Features.Accounts, ProjectsFeatures.AccountsFlag);
        return new Publisher(Git, GitHubCli, Api, Store, Secrets, Measurer).PublishAsync(request, cancellationToken);
    }

    /// <summary>Adds a repository by URL or <c>owner/name</c> (forks, other organisations), trying each signed-in account.</summary>
    public async Task<(RemoteRepo? Repo, string? Error)> AddByUrlAsync(string text, CancellationToken cancellationToken = default)
    {
        Require(Features.Accounts, ProjectsFeatures.AccountsFlag);
        if (RemoteUrls.ParseSlug(text ?? string.Empty) is not { } slug)
        {
            return (null, "That doesn't look like a GitHub repository. Use owner/name or a github.com URL.");
        }

        GitHubAccounts accounts = await GitHubCli.AccountsAsync(cancellationToken).ConfigureAwait(false);
        string lastError = "Sign in to GitHub first.";
        foreach (GitHubAccount account in accounts.Accounts.OrderByDescending(a => a.IsActive))
        {
            (GitHubToken? token, string? error) = await GitHubCli.TokenAsync(account.Login, cancellationToken).ConfigureAwait(false);
            if (token is null)
            {
                lastError = error ?? lastError;
                continue;
            }

            try
            {
                if (await Api.GetRepoAsync(slug, token, cancellationToken).ConfigureAwait(false) is { } repo)
                {
                    Store.Remember(repo.NameWithOwner, k => (k ?? new KnownRepo { NameWithOwner = repo.NameWithOwner }) with
                    {
                        Account = repo.Account,
                        IsPrivate = repo.IsPrivate,
                        RemoteKB = repo.DiskUsageKB,
                    });
                    Store.Log(ActivityKind.AddRepo, repo.NameWithOwner, $"Added by URL (readable by {repo.Account})");
                    return (repo, null);
                }

                lastError = $"{account.Login} can't see {slug}.";
            }
            catch (GitHubApiException ex)
            {
                lastError = ex.Message;
            }
        }

        return (null, $"Couldn't find {slug} with your signed-in accounts. {lastError}");
    }

    public void SaveIdentity(string account, GitIdentity identity) => Store.SaveIdentity(account, identity);

    /// <summary>Opens a visible window that pushes the project's current branch as its account.</summary>
    public TerminalLaunch Push(Project project, GitHubAccounts? accounts)
    {
        ArgumentNullException.ThrowIfNull(project);
        string path = project.LocalPath ?? throw new InvalidOperationException($"{project.NameWithOwner} isn't on this PC.");
        string git = Git.Program ?? throw new InvalidOperationException("git isn't installed.");
        string? account = Features.Accounts ? CredentialAccount(project, accounts) : null;
        TerminalJob job = TerminalLauncher.Push(path, project.Name, git, GitHubCli.Program, account, project.Safety?.UnpushedCommits ?? 0);
        TerminalLaunch launch = TerminalLauncher.Open(job);
        Store.Log(ActivityKind.Push, project.NameWithOwner, $"Started pushing {Project.Plural(project.Safety?.UnpushedCommits ?? 0, "commit")}" + (account is null ? string.Empty : " as " + account));
        return launch;
    }

    /// <summary>Opens GitHub's sign-in in a visible window; the identity can be saved before the account exists.</summary>
    public TerminalLaunch SignIn(string? login, GitIdentity? identity, string? activeBefore)
    {
        Require(Features.Accounts, ProjectsFeatures.AccountsFlag);
        string gh = GitHubCli.Program ?? throw new InvalidOperationException("The GitHub CLI isn't installed. Install it with: winget install GitHub.cli");
        if (login is { Length: > 0 } && identity is { IsBlank: false })
        {
            Store.SaveIdentity(login, identity);
        }

        TerminalLaunch launch = TerminalLauncher.Open(TerminalLauncher.SignIn(gh, activeBefore));
        Store.Log(ActivityKind.SignIn, login is { Length: > 0 } ? login : "GitHub", "Started signing in");
        return launch;
    }

    public IReadOnlyList<ActivityEntry> Activity()
    {
        Require(Features.Activity, ProjectsFeatures.ActivityFlag);
        return Store.State.Activity;
    }

    /// <summary>The user's cleaner: Recycle Bin, quarantine and History, with the project roots as dev roots for the guard.</summary>
    public Cleaner DefaultCleaner(string? projectPath = null)
    {
        var roots = Roots().ToList();
        if (projectPath is not null && Path.GetDirectoryName(projectPath) is { } parent)
        {
            roots.Add(parent);
        }

        // A project folder goes to DevSweep's quarantine by one rename (instant, restorable from History) rather than the shell's
        // Recycle Bin, which moves a repo file by file and can take minutes with node_modules. The Recycle Bin is still used when
        // the quarantine can't take it (another kind of drive).
        return new Cleaner(SafetyGuard.ForCurrentUser(devRoots: roots), new HistoryStore(), new QuarantineStore(), new RecycleBin(),
            new CleanerOptions { RecycleFileLimit = 0, LockPrecheckMaxFiles = 2_000, ExcludedFolders = ExcludedFolders });
    }

    private DownloadRequest DownloadRequestFor(Project project, CloneStrategy strategy, string? destination, string? account)
    {
        ArgumentNullException.ThrowIfNull(project);
        return new DownloadRequest
        {
            NameWithOwner = project.NameWithOwner,
            Destination = destination ?? ProjectMerger.Destination(project, Store.State, Profile),
            Strategy = strategy,
            Account = account ?? project.Account,
            RemoteKB = project.RemoteKB,
        };
    }

    /// <summary>
    /// WSL repositories are listed read-only: their <c>origin</c> is read from the repository's config file over the 9P share, and nothing else
    /// (no size, no git, no removal: Windows git on a Linux file system is unreliable and slow, and a stopped distribution must stay stopped).
    /// </summary>
    internal List<LocalClone> WslClones(IEnumerable<string> paths)
    {
        IReadOnlySet<string> aliases = RemoteUrls.SshAliasesFromProfile(Profile);
        var clones = new List<LocalClone>();
        foreach (string path in paths)
        {
            try
            {
                if (!Directory.Exists(Path.Join(path, ".git")))
                {
                    continue;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                continue;
            }

            string? origin = CloneInspector.ReadOriginWithoutGit(path);
            clones.Add(new LocalClone
            {
                Path = path,
                SizeComplete = false,
                OriginUrl = origin,
                Slug = origin is null ? null : RemoteUrls.GitHubSlug(origin, aliases),
                Safety = new RemovalSafety
                {
                    Path = path,
                    State = SafetyState.NotChecked,
                    NotCheckedReason = $"In WSL ({WslDiscovery.DistroOf(path)}), read-only: DevSweep lists it but doesn't measure, check or remove it from Windows.",
                    CheckedAt = DateTimeOffset.UtcNow,
                },
            });
        }

        return clones;
    }

    internal void RememberClones(IEnumerable<LocalClone> local)
    {
        List<LocalClone> github = local.Where(c => c.Slug is not null).ToList();
        if (github.Count == 0)
        {
            return;
        }

        Store.Update(s =>
        {
            var known = s.Known.ToList();
            foreach (LocalClone c in github)
            {
                int i = known.FindIndex(k => k.NameWithOwner.Equals(c.Slug, StringComparison.OrdinalIgnoreCase));
                if (i >= 0)
                {
                    known[i] = known[i] with { LastPath = c.Path, RemovedAt = null };
                }
                else
                {
                    known.Add(new KnownRepo { NameWithOwner = c.Slug!, LastPath = c.Path });
                }
            }

            return s with { Known = known };
        });
    }

    private static void Require(bool enabled, string flag)
    {
        if (!enabled)
        {
            throw new InvalidOperationException($"This part of Projects is turned off ({flag}).");
        }
    }
}
