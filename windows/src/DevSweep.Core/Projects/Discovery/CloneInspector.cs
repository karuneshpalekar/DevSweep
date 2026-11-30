using System.Globalization;
using DevSweep.Core.Detectors;
using DevSweep.Core.Platform;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Projects.Storage;
using DevSweep.Core.Scanning;

namespace DevSweep.Core.Projects.Discovery;

/// <summary>A git working copy on this PC, inspected.</summary>
public sealed record LocalClone
{
    public required string Path { get; init; }

    /// <summary>On-disk bytes (allocation, hard links once), from the M1 walker.</summary>
    public long Size { get; init; }

    public bool SizeComplete { get; init; } = true;

    public string? OriginUrl { get; init; }

    /// <summary><c>owner/name</c> from a GitHub <c>origin</c>; null when there is none.</summary>
    public string? Slug { get; init; }

    public DateTimeOffset? LastCommit { get; init; }

    /// <summary>git's HEAD/index times (a checkout or staging counts as activity).</summary>
    public DateTimeOffset? GitActivity { get; init; }

    /// <summary>What removing it would lose; null while <see cref="SafetyPending"/> (never treated as safe).</summary>
    public RemovalSafety? Safety { get; init; }

    /// <summary>Found, but the removal-safety check has not finished yet (the list shows a small ring).</summary>
    public bool SafetyPending { get; init; }

    /// <summary>Found, but not measured yet and not in the size cache.</summary>
    public bool SizePending { get; init; }

    public bool InCloudFolder { get; init; }

    public bool HasRemote => Safety?.HasRemote == true;
}

/// <summary>
/// Inspects one clone: its size (the M1 walker, metadata only, no streams for the overview),
/// its <c>origin</c>, last commit and git activity, and the removal-safety check. A clone with
/// files that are only in OneDrive (cloud placeholders) is measured but not checked: git would
/// read those files and so download them, and DevSweep never hydrates anything.
/// </summary>
public sealed class CloneInspector(IGit git, IItemMeasurer? measurer = null, IReadOnlySet<string>? sshAliases = null)
{
    public SafetyChecker Checker { get; } = new(git);

    public TimeSpan MeasureLimit { get; init; } = TimeSpan.FromSeconds(60);

    public async Task<LocalClone> InspectAsync(FoundRepo repo, SafetyCheckOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repo);
        WalkResult size = Measure(repo.Path, cancellationToken);
        bool inCloud = repo.ThroughCloudFolder || size.CloudDirectories > 0 || size.CloudPlaceholderCount > 0;
        if (repo.GitIsCloudOnly || size.CloudPlaceholderCount > 0)
        {
            long count = Math.Max(size.CloudPlaceholderCount, 1);
            string? origin = ReadOriginWithoutGit(repo.Path);
            return new LocalClone
            {
                Path = repo.Path,
                Size = size.Bytes,
                SizeComplete = size.Complete,
                OriginUrl = origin,
                Slug = origin is null ? null : RemoteUrls.GitHubSlug(origin, sshAliases),
                InCloudFolder = true,
                Safety = new RemovalSafety
                {
                    Path = repo.Path,
                    State = SafetyState.NotChecked,
                    NotCheckedReason = string.Create(CultureInfo.InvariantCulture,
                        $"In OneDrive, not checked: {count:N0} file{(count == 1 ? " is" : "s are")} only in the cloud, and checking would download them. Make the folder \"Always keep on this device\" to check it."),
                    CheckedAt = DateTimeOffset.UtcNow,
                },
            };
        }

        GitResult originResult = await git.RunAsync(repo.Path, ["config", "--get", "remote.origin.url"], cancellationToken: cancellationToken).ConfigureAwait(false);
        string? url = originResult.Ok && originResult.Output.Trim() is { Length: > 0 } u ? u : null;
        GitResult log = await git.RunAsync(repo.Path, ["log", "-1", "--format=%ct"], cancellationToken: cancellationToken).ConfigureAwait(false);
        DateTimeOffset? lastCommit = log.Ok && long.TryParse(log.Output.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
        DateTime? gitTime = Detectors.Projects.ProjectActivity.GitTime(repo.Path);
        RemovalSafety safety = await Checker.CheckAsync(repo.Path, options, cancellationToken).ConfigureAwait(false);
        return new LocalClone
        {
            Path = repo.Path,
            Size = size.Bytes,
            SizeComplete = size.Complete,
            OriginUrl = url,
            Slug = url is null ? null : RemoteUrls.GitHubSlug(url, sshAliases),
            LastCommit = lastCommit,
            GitActivity = gitTime is { } t ? new DateTimeOffset(DateTime.SpecifyKind(t, DateTimeKind.Utc)) : null,
            Safety = safety,
            InCloudFolder = inCloud,
        };
    }

    /// <summary>
    /// Stage A of a refresh: what can be read without git and without walking the folder (the <c>origin</c> from the repository's
    /// config file, git's HEAD and index times), with the size from the cache when the folder has not changed since it was measured.
    /// The safety check is left pending.
    /// </summary>
    public LocalClone Discover(FoundRepo repo, CachedSize? size = null)
    {
        ArgumentNullException.ThrowIfNull(repo);
        string? origin = repo.GitIsCloudOnly ? null : ReadOriginWithoutGit(repo.Path);
        DateTime? gitTime = repo.GitIsCloudOnly ? null : Detectors.Projects.ProjectActivity.GitTime(repo.Path);
        return new LocalClone
        {
            Path = repo.Path,
            Size = size?.Bytes ?? 0,
            SizeComplete = size?.Complete ?? false,
            SizePending = size is null,
            OriginUrl = origin,
            Slug = origin is null ? null : RemoteUrls.GitHubSlug(origin, sshAliases),
            GitActivity = gitTime is { } t ? new DateTimeOffset(DateTime.SpecifyKind(t, DateTimeKind.Utc)) : null,
            InCloudFolder = repo.ThroughCloudFolder || repo.GitIsCloudOnly,
            SafetyPending = true,
        };
    }

    /// <summary>
    /// Stage B: the removal-safety check and the last commit for a clone found by <see cref="Discover"/>. A clone that may hold
    /// OneDrive files that are only in the cloud is walked first (metadata only); if it does, git is never run on it.
    /// </summary>
    public async Task<LocalClone> CheckAsync(FoundRepo repo, LocalClone found, SafetyCheckOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(repo);
        ArgumentNullException.ThrowIfNull(found);
        LocalClone clone = found;
        if (MayHoldCloudFiles(repo))
        {
            WalkResult size = Measure(repo.Path, cancellationToken);
            clone = clone with
            {
                Size = size.Bytes,
                SizeComplete = size.Complete,
                SizePending = false,
                InCloudFolder = true,
            };
            if (repo.GitIsCloudOnly || size.CloudPlaceholderCount > 0)
            {
                return clone with { SafetyPending = false, Safety = CloudOnly(repo.Path, size.CloudPlaceholderCount) };
            }
        }

        GitResult originResult = await git.RunAsync(repo.Path, ["config", "--get", "remote.origin.url"], cancellationToken: cancellationToken).ConfigureAwait(false);
        string? url = originResult.Ok ? (originResult.Output.Trim() is { Length: > 0 } u ? u : null) : clone.OriginUrl;
        if (!originResult.Ok && originResult.Command.ExitCode == 1)
        {
            url = null; // exit 1 is "no such key": there is no origin.
        }

        GitResult log = await git.RunAsync(repo.Path, ["log", "-1", "--format=%ct"], cancellationToken: cancellationToken).ConfigureAwait(false);
        DateTimeOffset? lastCommit = log.Ok && long.TryParse(log.Output.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out long seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;
        RemovalSafety safety = await Checker.CheckAsync(repo.Path, options, cancellationToken).ConfigureAwait(false);
        return clone with
        {
            OriginUrl = url,
            Slug = url is null ? null : RemoteUrls.GitHubSlug(url, sshAliases),
            LastCommit = lastCommit,
            Safety = safety,
            SafetyPending = false,
        };
    }

    /// <summary>Stage D: the folder's size (overview, metadata only) within <paramref name="limit"/>.</summary>
    public WalkResult MeasureSize(string path, TimeSpan limit, CancellationToken cancellationToken)
    {
        try
        {
            return (measurer ?? DefaultMeasurer).Measure(path, SizeMode.Overview, limit, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new WalkResult { Path = path, Complete = false };
        }
    }

    /// <summary>
    /// True when the clone could hold files that are only in the cloud (OneDrive and other cloud-file providers): reached through a
    /// cloud folder, its <c>.git</c> is a placeholder, or the folder or one of its parents is a reparse point (every folder of a
    /// cloud-file sync root is; links are never searched, so a reparse point here is a cloud folder), or it is under OneDrive.
    /// </summary>
    public static bool MayHoldCloudFiles(FoundRepo repo)
    {
        ArgumentNullException.ThrowIfNull(repo);
        if (repo.GitIsCloudOnly || repo.ThroughCloudFolder)
        {
            return true;
        }

        if (!OperatingSystem.IsWindows() || repo.Path.StartsWith(@"\\", StringComparison.Ordinal))
        {
            return false;
        }

        for (string? folder = repo.Path; folder is not null && System.IO.Path.GetDirectoryName(folder) is not null; folder = System.IO.Path.GetDirectoryName(folder))
        {
            if (FileProbe.Stat(folder) is { } entry && (entry.IsReparsePoint || entry.IsCloudPlaceholder))
            {
                return true;
            }
        }

        foreach (string name in (ReadOnlySpan<string>)["OneDrive", "OneDriveConsumer", "OneDriveCommercial"])
        {
            if (Environment.GetEnvironmentVariable(name) is { Length: > 3 } root
                && repo.Path.StartsWith(System.IO.Path.TrimEndingDirectorySeparator(root) + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// What says whether a folder changed since its size was measured: the newest write time of the folder, its <c>.git</c> and git's
    /// index (a checkout, a commit, a new top-level folder such as <c>node_modules</c>). Null when the folder can't be read.
    /// </summary>
    public static DateTime? SizeStamp(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        DateTime? newest = null;
        foreach (string item in (ReadOnlySpan<string>)[path, System.IO.Path.Join(path, ".git"), System.IO.Path.Join(path, ".git", "index")])
        {
            if (FileProbe.Stat(item) is { } entry && (newest is null || entry.LastWriteUtc > newest))
            {
                newest = entry.LastWriteUtc;
            }
        }

        return newest;
    }

    private static RemovalSafety CloudOnly(string path, long placeholders)
    {
        long count = Math.Max(placeholders, 1);
        return new RemovalSafety
        {
            Path = path,
            State = SafetyState.NotChecked,
            NotCheckedReason = string.Create(CultureInfo.InvariantCulture,
                $"In OneDrive, not checked: {count:N0} file{(count == 1 ? " is" : "s are")} only in the cloud, and checking would download them. Make the folder \"Always keep on this device\" to check it."),
            CheckedAt = DateTimeOffset.UtcNow,
        };
    }

    private WalkResult Measure(string path, CancellationToken cancellationToken)
    {
        try
        {
            return (measurer ?? DefaultMeasurer).Measure(path, SizeMode.Overview, MeasureLimit, cancellationToken);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new WalkResult { Path = path, Complete = false };
        }
    }

    private static IItemMeasurer DefaultMeasurer => OperatingSystem.IsWindows() ? WalkerMeasurer.Instance : ManagedMeasurer.Instance;

    /// <summary><c>[remote "origin"] url</c> from <c>.git\config</c>, read only when that file is on this disk (not a placeholder).</summary>
    internal static string? ReadOriginWithoutGit(string repo)
    {
        string config = System.IO.Path.Join(CommonGitDir(repo) ?? System.IO.Path.Join(repo, ".git"), "config");
        if (FileProbe.Stat(config) is not { IsCloudPlaceholder: false, IsDirectory: false })
        {
            return null;
        }

        try
        {
            bool inOrigin = false;
            foreach (string raw in File.ReadLines(config))
            {
                string line = raw.Trim();
                if (line.StartsWith('['))
                {
                    inOrigin = line.Replace(" ", string.Empty, StringComparison.Ordinal).Equals("[remote\"origin\"]", StringComparison.Ordinal);
                }
                else if (inOrigin && line.StartsWith("url", StringComparison.Ordinal) && line.IndexOf('=', StringComparison.Ordinal) is > 0 and int eq)
                {
                    return line[(eq + 1)..].Trim();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return null;
    }


    /// <summary>
    /// For a worktree or submodule (<c>.git</c> is a file holding <c>gitdir: ...</c>): the repository's shared folder (its <c>commondir</c>),
    /// where the config with <c>origin</c> lives. Null for an ordinary clone.
    /// </summary>
    private static string? CommonGitDir(string repo)
    {
        string dotGit = System.IO.Path.Join(repo, ".git");
        if (FileProbe.Stat(dotGit) is not { IsDirectory: false, IsCloudPlaceholder: false })
        {
            return null;
        }

        try
        {
            string text = File.ReadAllText(dotGit).Trim();
            if (!text.StartsWith("gitdir:", StringComparison.Ordinal))
            {
                return null;
            }

            string gitDir = text["gitdir:".Length..].Trim();
            gitDir = System.IO.Path.IsPathFullyQualified(gitDir) ? gitDir : System.IO.Path.GetFullPath(System.IO.Path.Join(repo, gitDir));
            string common = System.IO.Path.Join(gitDir, "commondir");
            if (FileProbe.Stat(common) is { IsDirectory: false, IsCloudPlaceholder: false })
            {
                string relative = File.ReadAllText(common).Trim();
                return System.IO.Path.IsPathFullyQualified(relative) ? relative : System.IO.Path.GetFullPath(System.IO.Path.Join(gitDir, relative));
            }

            return gitDir;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }
}

/// <summary>Sums logical sizes with .NET's enumeration (non-Windows development runs only; Windows always uses the M1 walker).</summary>
internal sealed class ManagedMeasurer : IItemMeasurer
{
    public static ManagedMeasurer Instance { get; } = new();

    public WalkResult Measure(string path, SizeMode mode, TimeSpan? timeLimit, CancellationToken cancellationToken)
    {
        long bytes = 0, files = 0;
        foreach (FileInfo file in new DirectoryInfo(path).EnumerateFiles("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = FileAttributes.ReparsePoint, IgnoreInaccessible = true }))
        {
            bytes += file.Length;
            files++;
        }

        return new WalkResult { Path = path, Bytes = bytes, LogicalBytes = bytes, Files = files, Complete = true };
    }
}
