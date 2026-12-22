using DevSweep.Core.Projects.Git;

namespace DevSweep.Core.Safety;

/// <summary>
/// Whether git tracks files inside a folder (Mac <c>Safety.trackedFileCount</c>). A <c>build</c>, <c>dist</c>,
/// <c>target</c> or <c>node_modules</c> folder with files in git is part of the project, whatever its name says, so it
/// is never listed or removed. Asked of the repository the folder is in, with <c>git ls-files -z -- &lt;folder&gt;</c>
/// from its parent, read-only and with a time limit.
/// </summary>
public static class GitTracked
{
    /// <summary>Folder names that usually hold build output or dependencies, so are checked against git.</summary>
    public static readonly IReadOnlySet<string> BuildFolderNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
    {
        "node_modules", "target", "build", "dist", ".build", "bin", "obj", "out",
    };

    private static readonly Lazy<IGit> DefaultGit = new(() => GitCli.Default);

    /// <summary>True when <paramref name="folder"/> is one of <see cref="BuildFolderNames"/>.</summary>
    public static bool IsBuildFolder(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return BuildFolderNames.Contains(Path.GetFileName(Path.TrimEndingDirectorySeparator(folder)));
    }

    /// <summary>The working copy <paramref name="folder"/> is in (the folder holding <c>.git</c>), or null.</summary>
    public static string? Repository(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        for (string? current = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(folder)); current is not null; current = Path.GetDirectoryName(current))
        {
            string dotGit = Path.Join(current, ".git");
            if (Directory.Exists(dotGit) || File.Exists(dotGit))
            {
                return current;
            }
        }

        return null;
    }

    /// <summary>
    /// How many files in <paramref name="folder"/> git tracks: 0 when the folder isn't in a working copy; null when it
    /// is but that can't be told (git missing, refused or too slow), so the caller leaves the folder alone.
    /// </summary>
    public static int? Count(string folder, IGit? git = null, TimeSpan? timeout = null)
    {
        ArgumentNullException.ThrowIfNull(folder);
        string trimmed = Path.TrimEndingDirectorySeparator(folder);
        if (Repository(trimmed) is null || Path.GetDirectoryName(trimmed) is not { } parent)
        {
            return 0;
        }

        IGit runner = git ?? DefaultGit.Value;
        if (runner.Program is null)
        {
            return null;
        }

        GitCall call = GitCall.ReadOnly with { Timeout = timeout ?? TimeSpan.FromSeconds(15), MaxOutputChars = 4 * 1024 * 1024 };
        GitResult result = runner.RunAsync(parent, ["ls-files", "-z", "--", Path.GetFileName(trimmed)], call).GetAwaiter().GetResult();
        if (result.Ok)
        {
            return result.NulSeparated().Count;
        }

        // A ".git" that git doesn't take for a repository (a stray or broken folder) holds no tracked files.
        return result.Command.StartError is null && result.Error.Contains("not a git repository", StringComparison.OrdinalIgnoreCase) ? 0 : null;
    }

    /// <summary>The reason <paramref name="folder"/> may not go, or null: tracked files, or git couldn't say.</summary>
    public static string? Refusal(string folder, IGit? git = null)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (!IsBuildFolder(folder))
        {
            return null;
        }

        return Count(folder, git) switch
        {
            0 => null,
            null => $"{folder} is in a git working copy and git couldn't say whether it tracks files in it, so DevSweep leaves it alone.",
            int n => string.Create(System.Globalization.CultureInfo.InvariantCulture,
                $"{folder} has {n} file{(n == 1 ? string.Empty : "s")} tracked by git, so it's part of the project, not build output."),
        };
    }
}
