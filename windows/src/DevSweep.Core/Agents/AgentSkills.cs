using System.Text;

namespace DevSweep.Core.Agents;

/// <summary>The coding agents DevSweep can add its skill to (the Mac's two).</summary>
public enum CodingAgent
{
    ClaudeCode,
    Codex,
}

/// <summary>Whether an agent has DevSweep's skill.</summary>
public enum SkillState
{
    NotInstalled,

    /// <summary>Exactly this version's skill (with this copy's path to devsweep.exe).</summary>
    Installed,

    /// <summary>DevSweep's skill, but from another version, another folder of DevSweep, or edited.</summary>
    Outdated,

    /// <summary>A skill called devsweep that DevSweep didn't write: never changed or removed.</summary>
    NotOurs,
}

/// <summary>What an Add, Update or Remove did: the file it changed, or why nothing was changed.</summary>
public sealed record SkillChange(bool Succeeded, string Path, string? Problem = null);

/// <summary>
/// Where things are for the skill: the user's profile, <c>CODEX_HOME</c> when set, the saved PATH (user and machine, as the
/// registry holds them, not this process's copy) and the full path of devsweep.exe that the skill names as a fallback.
/// Tests build one around a temporary folder, so they never touch the real profile or PATH.
/// </summary>
public sealed record AgentSkillEnvironment(string Home, string? CodexHome, string? PathVariable, string DevSweepExe)
{
    /// <summary>Where the installer puts devsweep.exe (per user, Inno Setup's default folder plus the kit's <c>scripts</c>).</summary>
    public static string DefaultInstalledExe(string localAppData) => Path.Join(localAppData, "Programs", "DevSweep", "scripts", "devsweep.exe");

    /// <summary>devsweep.exe beside the app (<c>scripts\devsweep.exe</c> in the installed or portable folder), else the installer's default.</summary>
    public static string LocateDevSweep(string appFolder)
    {
        string beside = Path.Join(appFolder, "scripts", "devsweep.exe");
        return File.Exists(beside) ? beside : DefaultInstalledExe(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    }

    /// <summary>This user's environment: the profile, <c>CODEX_HOME</c>, and PATH as saved for the user and the machine.</summary>
    public static AgentSkillEnvironment Current(string devSweepExe)
    {
        string? user = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.User);
        string? machine = Environment.GetEnvironmentVariable("Path", EnvironmentVariableTarget.Machine);
        string? codex = Environment.GetEnvironmentVariable("CODEX_HOME");
        return new AgentSkillEnvironment(
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            string.IsNullOrWhiteSpace(codex) ? null : codex,
            string.Join(';', new[] { user, machine }.Where(p => !string.IsNullOrEmpty(p))),
            devSweepExe);
    }
}

/// <summary>
/// DevSweep's agent skill (SKILL.md) for Claude Code and Codex, as on the Mac (AgentSkill.swift): where each agent reads it,
/// whether it is added, and Add / Update / Remove. Remove only deletes the file DevSweep wrote (and its folder when empty).
/// The skill lists DevSweep's read-only commands and tells agents to leave cleaning to the app.
/// </summary>
public sealed class AgentSkills
{
    /// <summary>Replaced with the full path of devsweep.exe, so the skill works when devsweep isn't on PATH.</summary>
    public const string ExePlaceholder = "{DEVSWEEP_EXE}";

    private const string ResourceName = "DevSweep.Skill.SKILL.md";
    private const string NameLine = "name: devsweep\n";
    private const string Marker = "\n# DevSweep\n";
    private static readonly Lazy<string> TemplateText = new(LoadTemplate);

    private readonly AgentSkillEnvironment _environment;
    private readonly ISkillFiles _files;

    public AgentSkills(AgentSkillEnvironment environment, ISkillFiles files)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(files);
        _environment = environment;
        _files = files;
    }

    public static IReadOnlyList<CodingAgent> Agents { get; } = [CodingAgent.ClaudeCode, CodingAgent.Codex];

    /// <summary>SKILL.md as shipped (LF line ends), with the <see cref="ExePlaceholder"/> still in it.</summary>
    public static string Template => TemplateText.Value;

    public AgentSkillEnvironment Environment => _environment;

    /// <summary>The skill as it is written: the template with this copy's devsweep.exe path.</summary>
    public string Text => Render(_environment.DevSweepExe);

    public static string Render(string devSweepExe) => Template.Replace(ExePlaceholder, devSweepExe, StringComparison.Ordinal);

    public static string Title(CodingAgent agent) => agent == CodingAgent.ClaudeCode ? "Claude Code" : "Codex";

    /// <summary>Where the agent looks for a user's own skills: Claude Code <c>~\.claude\skills</c>, Codex <c>~\.agents\skills</c> (as on the Mac).</summary>
    public string SkillsFolder(CodingAgent agent) => agent == CodingAgent.ClaudeCode
        ? Path.Join(_environment.Home, ".claude", "skills")
        : Path.Join(_environment.Home, ".agents", "skills");

    public string SkillFile(CodingAgent agent) => Path.Join(SkillsFolder(agent), "devsweep", "SKILL.md");

    /// <summary>The agent's own folder: <c>~\.claude</c>, or <c>CODEX_HOME</c> (default <c>~\.codex</c>).</summary>
    public string AgentHome(CodingAgent agent) => agent == CodingAgent.ClaudeCode
        ? Path.Join(_environment.Home, ".claude")
        : _environment.CodexHome ?? Path.Join(_environment.Home, ".codex");

    /// <summary>True when the agent seems to be on this PC: its folder exists, or its command is on PATH.</summary>
    public bool IsPresent(CodingAgent agent)
    {
        if (_files.DirectoryExists(AgentHome(agent)))
        {
            return true;
        }

        string command = agent == CodingAgent.ClaudeCode ? "claude" : "codex";
        return FindOnPath(command + ".exe", command + ".cmd") is not null;
    }

    public SkillState State(CodingAgent agent)
    {
        string path = SkillFile(agent);
        if (!_files.FileExists(path))
        {
            return SkillState.NotInstalled;
        }

        string? found = _files.ReadText(path);
        if (found is null)
        {
            return SkillState.NotOurs;
        }

        found = Normalize(found);
        if (found == Text)
        {
            return SkillState.Installed;
        }

        return IsDevSweepSkill(found) ? SkillState.Outdated : SkillState.NotOurs;
    }

    /// <summary>Adds the skill, or updates an older one. A different skill called devsweep is left alone.</summary>
    public SkillChange Install(CodingAgent agent)
    {
        string path = SkillFile(agent);
        if (State(agent) == SkillState.NotOurs)
        {
            return new SkillChange(false, path, $"{path} is a different skill, so DevSweep left it alone.");
        }

        try
        {
            _files.WriteText(path, Text);
            return new SkillChange(true, path);
        }
        catch (IOException ex)
        {
            return new SkillChange(false, path, $"Couldn't write {path}: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            return new SkillChange(false, path, $"Couldn't write {path}: {ex.Message}");
        }
    }

    /// <summary>Removes only the file DevSweep wrote, and its folder if nothing else is in it.</summary>
    public SkillChange Remove(CodingAgent agent)
    {
        string path = SkillFile(agent);
        SkillState state = State(agent);
        if (state == SkillState.NotInstalled)
        {
            return new SkillChange(true, path);
        }

        if (state == SkillState.NotOurs)
        {
            return new SkillChange(false, path, $"{path} is a different skill, so DevSweep left it alone.");
        }

        try
        {
            _files.Delete(path);
            _files.DeleteDirectoryIfEmpty(Path.GetDirectoryName(path)!);
            return new SkillChange(true, path);
        }
        catch (IOException ex)
        {
            return new SkillChange(false, path, $"Couldn't remove {path}: {ex.Message}");
        }
        catch (UnauthorizedAccessException ex)
        {
            return new SkillChange(false, path, $"Couldn't remove {path}: {ex.Message}");
        }
    }

    /// <summary>The folder of the first devsweep.exe on the saved PATH, or null when <c>devsweep</c> isn't on PATH.</summary>
    public string? DevSweepOnPath() => FindOnPath("devsweep.exe") is { } exe ? Path.GetDirectoryName(exe) : null;

    /// <summary>The PATH entries, in order, with <c>%VARIABLES%</c> expanded and quotes and trailing separators removed.</summary>
    public static IReadOnlyList<string> PathEntries(string? pathVariable)
    {
        var entries = new List<string>();
        foreach (string raw in (pathVariable ?? string.Empty).Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            string entry = System.Environment.ExpandEnvironmentVariables(raw.Trim('"'));
            if (entry.Length > 3)
            {
                entry = entry.TrimEnd('\\', '/');
            }

            if (entry.Length > 0)
            {
                entries.Add(entry);
            }
        }

        return entries;
    }

    private string? FindOnPath(params string[] names)
    {
        foreach (string folder in PathEntries(_environment.PathVariable))
        {
            foreach (string name in names)
            {
                string candidate = Path.Join(folder, name);
                if (_files.FileExists(candidate))
                {
                    return candidate;
                }
            }
        }

        return null;
    }

    private static bool IsDevSweepSkill(string text) => text.Contains(NameLine, StringComparison.Ordinal) && text.Contains(Marker, StringComparison.Ordinal);

    private static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);

    private static string LoadTemplate()
    {
        using Stream? stream = typeof(AgentSkills).Assembly.GetManifestResourceStream(ResourceName);
        if (stream is null)
        {
            throw new InvalidOperationException("The DevSweep skill (SKILL.md) is missing from this build.");
        }

        using var reader = new StreamReader(stream, Encoding.UTF8);
        return Normalize(reader.ReadToEnd());
    }
}
