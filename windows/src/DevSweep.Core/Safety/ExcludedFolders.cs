using System.Text.Json;
using DevSweep.Core.Storage;

namespace DevSweep.Core.Safety;

/// <summary>What <c>excluded-folders.json</c> holds.</summary>
public sealed record ExcludedFoldersFile
{
    public List<string> Folders { get; init; } = [];
}

/// <summary>
/// Folders DevSweep never scans (Settings, Folders; Mac <c>ExcludedFolders</c>, P14): nothing inside them is listed,
/// measured or cleaned, and idle-project cleanup and Projects don't look in them. Saved by the engine in
/// <c>%LOCALAPPDATA%\DevSweep\excluded-folders.json</c>, so the <c>devsweep</c> command line honours the same list.
/// </summary>
public sealed class ExcludedFolders(string? file)
{
    /// <summary>The file it is saved in, or null for a list that is never saved (tests, no LocalAppData).</summary>
    public string? File { get; } = file;

    /// <summary><c>%LOCALAPPDATA%\DevSweep\excluded-folders.json</c> under <paramref name="localAppData"/>.</summary>
    public static string FileUnder(string localAppData)
    {
        ArgumentNullException.ThrowIfNull(localAppData);
        return Path.Join(localAppData, "DevSweep", "excluded-folders.json");
    }

    /// <summary>The saved folders (full paths, each once); empty when nothing is saved or the file can't be read.</summary>
    public IReadOnlyList<string> Folders
    {
        get
        {
            if (File is null || !System.IO.File.Exists(File))
            {
                return [];
            }

            try
            {
                ExcludedFoldersFile? saved = JsonSerializer.Deserialize(System.IO.File.ReadAllText(File), CoreJsonContext.Default.ExcludedFoldersFile);
                return Normalize(saved?.Folders ?? []);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                return [];
            }
        }
    }

    /// <summary>Adds <paramref name="folder"/> (a full path); returns the new list.</summary>
    public IReadOnlyList<string> Add(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        return Save([.. Folders, folder]);
    }

    /// <summary>Removes <paramref name="folder"/>; returns the new list.</summary>
    public IReadOnlyList<string> Remove(string folder)
    {
        ArgumentNullException.ThrowIfNull(folder);
        string trimmed = Trim(folder);
        return Save(Folders.Where(f => !string.Equals(f, trimmed, StringComparison.OrdinalIgnoreCase)).ToList());
    }

    /// <summary>Replaces the list.</summary>
    public IReadOnlyList<string> Save(IEnumerable<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        List<string> list = Normalize(folders);
        if (File is not null)
        {
            byte[] json = JsonSerializer.SerializeToUtf8Bytes(new ExcludedFoldersFile { Folders = list }, CoreJsonContext.Default.ExcludedFoldersFile);
            AtomicFile.Write(File, json);
        }

        return list;
    }

    /// <summary>True when <paramref name="path"/> is one of <paramref name="folders"/> or inside one (case-insensitive).</summary>
    public static bool Contains(string path, IReadOnlyList<string> folders)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(folders);
        if (folders.Count == 0)
        {
            return false;
        }

        string trimmed = Trim(path);
        foreach (string folder in folders)
        {
            if (string.Equals(trimmed, folder, StringComparison.OrdinalIgnoreCase)
                || (trimmed.Length > folder.Length && trimmed.StartsWith(folder, StringComparison.OrdinalIgnoreCase)
                    && (trimmed[folder.Length] == '\\' || trimmed[folder.Length] == '/' || folder.EndsWith('\\'))))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// True when removing <paramref name="path"/> would reach into an excluded folder: the path is in one,
    /// or an excluded folder is inside it (a cache folder that holds a folder you excluded).
    /// </summary>
    public static bool Touches(string path, IReadOnlyList<string> folders)
    {
        ArgumentNullException.ThrowIfNull(path);
        ArgumentNullException.ThrowIfNull(folders);
        if (Contains(path, folders))
        {
            return true;
        }

        string trimmed = Trim(path);
        return folders.Any(folder => Contains(folder, [trimmed]));
    }

    /// <summary>Full paths, without a trailing separator (a drive root keeps its <c>\</c>), each once.</summary>
    public static List<string> Normalize(IEnumerable<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        return folders
            .Select(f => f?.Trim().Trim('"') ?? string.Empty)
            .Where(f => f.Length > 0 && Path.IsPathFullyQualified(f))
            .Select(Trim)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string Trim(string path)
    {
        string full = Path.IsPathFullyQualified(path) ? Path.GetFullPath(path) : path;
        string trimmed = Path.TrimEndingDirectorySeparator(full);
        return trimmed.Length == 2 && trimmed[1] == ':' ? trimmed + "\\" : trimmed;
    }
}
