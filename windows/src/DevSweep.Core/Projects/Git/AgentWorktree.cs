namespace DevSweep.Core.Projects.Git;

/// <summary>
/// The git worktrees AI coding agents (Claude Code) make in a project's <c>.claude\worktrees\&lt;name&gt;</c> (Mac
/// <c>Safety.worktreeProblem</c>, ported). One may only be removed when nothing in it would be lost: it is a linked
/// worktree (its <c>.git</c> is a <c>gitdir:</c> file), git hasn't locked it, it has no uncommitted or untracked files,
/// and its HEAD is on a remote branch. Anything git can't answer counts as a reason to leave it alone. The detector
/// asks before offering one, and the cleaner asks again right before removing it.
/// </summary>
public static class AgentWorktree
{
    private static readonly GitCall Call = new() { Timeout = TimeSpan.FromSeconds(30) };

    /// <summary>Whether <paramref name="path"/> is a folder directly in a <c>.claude\worktrees</c> folder.</summary>
    public static bool IsAgentWorktree(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        string trimmed = Path.TrimEndingDirectorySeparator(path);
        string? parent = Path.GetDirectoryName(trimmed);
        string? grandparent = parent is null ? null : Path.GetDirectoryName(parent);
        return parent is not null && grandparent is not null
            && Path.GetFileName(parent).Equals("worktrees", StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(grandparent).Equals(".claude", StringComparison.OrdinalIgnoreCase)
            && Directory.Exists(trimmed);
    }

    /// <summary>Why removing this worktree could lose work ("has uncommitted or untracked files"), or null when it can't.</summary>
    public static async Task<string?> ProblemAsync(IGit git, string worktree, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(git);
        ArgumentNullException.ThrowIfNull(worktree);
        string? admin = AdminFolder(worktree);
        if (admin is null)
        {
            return "isn't a git worktree";
        }

        if (File.Exists(Path.Join(admin, "locked")))
        {
            return "is locked in git";
        }

        if (git.Program is null)
        {
            return "couldn't be checked because git isn't installed";
        }

        GitResult status = await git.RunAsync(worktree, ["status", "--porcelain", "--untracked-files=all"], Call, cancellationToken).ConfigureAwait(false);
        if (!status.Ok)
        {
            return "couldn't be checked with git";
        }

        if (!string.IsNullOrWhiteSpace(status.Output))
        {
            return "has uncommitted or untracked files";
        }

        GitResult remote = await git.RunAsync(worktree, ["branch", "-r", "--contains", "HEAD"], Call, cancellationToken).ConfigureAwait(false);
        return remote.Ok && !string.IsNullOrWhiteSpace(remote.Output) ? null : "has commits that aren't on a remote";
    }

    /// <summary>Whether git lists files it ignores in the worktree (installed packages, a .env): they go with it.</summary>
    public static async Task<bool> HasIgnoredFilesAsync(IGit git, string worktree, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(git);
        ArgumentNullException.ThrowIfNull(worktree);
        GitResult ignored = await git.RunAsync(worktree, ["status", "--porcelain", "--ignored"], Call, cancellationToken).ConfigureAwait(false);
        return ignored.Ok && ignored.Lines().Any(l => l.StartsWith("!!", StringComparison.Ordinal));
    }

    /// <summary>The worktree's folder in the main repository's <c>.git\worktrees</c>, from its <c>.git</c> file; null when it has none.</summary>
    private static string? AdminFolder(string worktree)
    {
        string link = Path.Join(worktree, ".git");
        if (!File.Exists(link))
        {
            return null; // A folder named .git (a repository of its own) or nothing: not a linked worktree.
        }

        string text;
        try
        {
            text = File.ReadAllText(link).Trim();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        const string prefix = "gitdir:";
        if (!text.StartsWith(prefix, StringComparison.Ordinal))
        {
            return null;
        }

        string raw = text[prefix.Length..].Trim();
        try
        {
            return Path.GetFullPath(raw.Replace('/', Path.DirectorySeparatorChar), worktree);
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return null;
        }
    }
}
