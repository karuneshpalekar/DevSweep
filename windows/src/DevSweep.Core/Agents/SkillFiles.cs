using System.Text;

namespace DevSweep.Core.Agents;

/// <summary>The few file operations the skill needs, so sample data and tests can use a profile that only exists in memory.</summary>
public interface ISkillFiles
{
    bool FileExists(string path);

    bool DirectoryExists(string path);

    /// <summary>The file's text, or null when it can't be read.</summary>
    string? ReadText(string path);

    /// <summary>Writes the text (UTF-8, no BOM), creating the folders first.</summary>
    void WriteText(string path, string text);

    void Delete(string path);

    /// <summary>Removes the folder only when nothing is in it.</summary>
    void DeleteDirectoryIfEmpty(string path);
}

/// <summary>The real disk.</summary>
public sealed class DiskSkillFiles : ISkillFiles
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public bool FileExists(string path) => File.Exists(path);

    public bool DirectoryExists(string path) => Directory.Exists(path);

    public string? ReadText(string path)
    {
        try
        {
            return File.ReadAllText(path, Encoding.UTF8);
        }
        catch (IOException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void WriteText(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        string temp = path + ".devsweep-tmp";
        File.WriteAllText(temp, text, Utf8NoBom);
        File.Move(temp, path, overwrite: true);
    }

    public void Delete(string path) => File.Delete(path);

    public void DeleteDirectoryIfEmpty(string path)
    {
        if (Directory.Exists(path) && !Directory.EnumerateFileSystemEntries(path).Any())
        {
            Directory.Delete(path);
        }
    }
}

/// <summary>A profile in memory (sample data, screenshots and tests): files by full path, folders implied by them or added.</summary>
public sealed class MemorySkillFiles : ISkillFiles
{
    private readonly Dictionary<string, string> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _folders = new(StringComparer.OrdinalIgnoreCase);
    private readonly Lock _gate = new();

    /// <summary>Adds an empty folder (an agent's own folder, say).</summary>
    public void AddFolder(string path)
    {
        lock (_gate)
        {
            _folders.Add(Trim(path));
        }
    }

    /// <summary>Adds a file directly (a program on PATH, a skill DevSweep didn't write).</summary>
    public void AddFile(string path, string text = "")
    {
        lock (_gate)
        {
            _files[Trim(path)] = text;
        }
    }

    public bool FileExists(string path)
    {
        lock (_gate)
        {
            return _files.ContainsKey(Trim(path));
        }
    }

    public bool DirectoryExists(string path)
    {
        string folder = Trim(path);
        lock (_gate)
        {
            return _folders.Contains(folder) || _files.Keys.Any(f => f.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase));
        }
    }

    public string? ReadText(string path)
    {
        lock (_gate)
        {
            return _files.TryGetValue(Trim(path), out string? text) ? text : null;
        }
    }

    public void WriteText(string path, string text)
    {
        lock (_gate)
        {
            _files[Trim(path)] = text;
        }
    }

    public void Delete(string path)
    {
        lock (_gate)
        {
            _files.Remove(Trim(path));
        }
    }

    public void DeleteDirectoryIfEmpty(string path)
    {
        string folder = Trim(path);
        lock (_gate)
        {
            if (!_files.Keys.Any(f => f.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)))
            {
                _folders.Remove(folder);
            }
        }
    }

    private static string Trim(string path) => path.Replace('/', '\\').TrimEnd('\\');
}
