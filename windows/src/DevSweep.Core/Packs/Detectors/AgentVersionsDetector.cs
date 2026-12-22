using System.Text.RegularExpressions;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Detectors;
using DevSweep.Core.Locations;
using DevSweep.Core.Platform;
using DevSweep.Core.Rules;
using DevSweep.Core.Scanning;

namespace DevSweep.Core.Packs.Detectors;

/// <summary>
/// <c>kind: agentVersions</c> (Mac <c>agentVersions</c>). Claude Code, cursor-agent and the Copilot CLI update
/// themselves by downloading each build next to the old ones and pointing their command at the new one. Keeps the
/// build the command leads to and the newest other one (<c>keep</c>); the rest are offered, one item per tool.
/// <list type="bullet">
/// <item><c>parents</c>: folders holding one child per build (wildcards allowed);</item>
/// <item><c>activeLink</c>: the command's possible locations; the first that exists is used;</item>
/// <item><c>keep</c>: other builds kept besides the one in use (default 1);</item>
/// <item><c>pattern</c>: what a build's name looks like (default a version, with an optional <c>.exe</c>).</item>
/// </list>
/// The build in use is found from the command: a link's target, the same file (a hard link) or the same bytes (a copy),
/// or the one build whose path a <c>.cmd</c>/<c>.ps1</c> launcher names. When that can't be told, nothing is offered.
/// A build a running program was started from also stays.
/// </summary>
public sealed partial class AgentVersionsDetector : Detector<AgentVersionsDetector.Options>
{
    /// <summary>Launchers bigger than this are never read as text.</summary>
    private const long MaxScriptBytes = 64 * 1024;

    /// <summary>Copies bigger than this are not compared byte by byte (nothing is offered instead).</summary>
    private const long MaxCompareBytes = 1024L * 1024 * 1024;

    public override string Kind => "agentVersions";

    /// <summary>The version text of a build's name (<c>2.0.31.exe</c> is <c>2.0.31</c>).</summary>
    public static string VersionOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? name[..^4] : name;
    }

    protected override Options? BindOptions(OptionReader options)
    {
        ArgumentNullException.ThrowIfNull(options);
        IReadOnlyList<PathTemplate> parents = options.Paths("parents", required: true);
        IReadOnlyList<PathTemplate> links = options.Paths("activeLink", required: true);
        int keep = options.Number("keep", 0, 10) ?? 1;
        Regex pattern = options.Has("pattern") ? options.Pattern("pattern", required: false) ?? DefaultPattern() : DefaultPattern();
        return new Options(parents, links, keep, pattern);
    }

    protected override IReadOnlyList<Candidate> Detect(DetectorRun run, Options options)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(options);
        ProbeEntry? command = null;
        foreach (PathTemplate template in options.ActiveLinks)
        {
            command = Command(run, template);
            if (command is not null)
            {
                break;
            }
        }

        var candidates = new List<Candidate>();
        foreach (PathTemplate template in options.Parents)
        {
            foreach (ProbeEntry root in run.Expand(template).Matches.Where(m => m.CanEnter))
            {
                run.ThrowIfCancelled();
                List<ProbeEntry> builds = FileProbe.List(root.Path).Entries
                    .Where(e => options.Pattern.IsMatch(e.Name) && !e.IsReparsePoint && !e.IsCloudPlaceholder)
                    .ToList();
                if (builds.Count <= options.Keep + 1)
                {
                    continue;
                }

                if (command is not { } link)
                {
                    run.Note($"{root.Path}: the command that uses these builds isn't there, so which one is in use can't be told; nothing is offered");
                    continue;
                }

                if (ActiveBuild(link, builds, out string how) is not { } active)
                {
                    run.Note($"{root.Path}: which build {link.Name} uses can't be told ({how}); nothing is offered");
                    continue;
                }

                if (Offer(run, link, root, builds, active, how, options.Keep) is { } candidate)
                {
                    candidates.Add(candidate);
                }
            }
        }

        return candidates;
    }

    /// <summary>
    /// The command at <paramref name="template"/>, links included (a symbolic link is how many installers point the
    /// command at the build in use, and path expansion never returns links); a pattern takes its first match.
    /// </summary>
    private static ProbeEntry? Command(DetectorRun run, PathTemplate template)
    {
        if (template.Segments.Any(s => s.Contains('*', StringComparison.Ordinal) || s.Contains('?', StringComparison.Ordinal)))
        {
            return run.Expand(template).Matches is [var first, ..] ? first : null;
        }

        if (run.Context.Locations.Resolve(template.Root).Path is not { } path)
        {
            return null;
        }

        foreach (string segment in template.Segments)
        {
            path = Path.Join(path, segment);
        }

        return FileProbe.Stat(path);
    }

    /// <summary>
    /// The build <paramref name="command"/> leads to, or null when it can't be told; <paramref name="how"/> says how it was
    /// found, or why not.
    /// </summary>
    public static ProbeEntry? ActiveBuild(ProbeEntry command, IReadOnlyList<ProbeEntry> builds, out string how)
    {
        ArgumentNullException.ThrowIfNull(builds);
        if (command.IsReparsePoint)
        {
            if (ToolVersionsDetector.LinkTarget(command.Path) is not { } target)
            {
                how = "its link can't be read";
                return null;
            }

            foreach (ProbeEntry build in builds)
            {
                if (PathClaims.IsSameOrInside(target, Path.TrimEndingDirectorySeparator(build.Path)))
                {
                    how = $"its link leads to {target}";
                    return build;
                }
            }

            how = $"its link leads to {target}, which is none of them";
            return null;
        }

        if (command.IsDirectory)
        {
            how = "it is a folder";
            return null;
        }

        string extension = Path.GetExtension(command.Name).ToLowerInvariant();
        if (extension is ".cmd" or ".bat" or ".ps1" or ".sh" or "")
        {
            ProbeEntry? named = NamedInScript(command, builds, out how);
            if (named is not null || extension != string.Empty)
            {
                return named;
            }
        }

        return SameFile(command, builds, out how);
    }

    private static ProbeEntry? NamedInScript(ProbeEntry command, IReadOnlyList<ProbeEntry> builds, out string how)
    {
        if (command.Length > MaxScriptBytes)
        {
            how = "the launcher is too big to read";
            return null;
        }

        string text;
        try
        {
            text = File.ReadAllText(command.Path).Replace('/', '\\');
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            how = "the launcher can't be read";
            return null;
        }

        var named = builds.Where(b => text.Contains(b.Path, StringComparison.OrdinalIgnoreCase)
            || text.Contains("\\" + Path.GetFileName(Path.GetDirectoryName(b.Path)) + "\\" + b.Name + "\\", StringComparison.OrdinalIgnoreCase)
            || text.Contains("\\" + Path.GetFileName(Path.GetDirectoryName(b.Path)) + "\\" + b.Name + "\"", StringComparison.OrdinalIgnoreCase))
            .ToList();
        how = named.Count switch
        {
            1 => "the launcher names it",
            0 => "the launcher names none of them",
            _ => "the launcher names more than one",
        };
        return named.Count == 1 ? named[0] : null;
    }

    /// <summary>A hard link to one build (same file ID), or a copy of one (same bytes).</summary>
    private static ProbeEntry? SameFile(ProbeEntry command, IReadOnlyList<ProbeEntry> builds, out string how)
    {
        FileIdentity? commandId = Identity(command.Path);
        foreach (ProbeEntry build in builds)
        {
            string file = BuildFile(build, command.Name);
            if (commandId is { } id && Identity(file) == id)
            {
                how = "the command is the same file";
                return build;
            }
        }

        var same = builds.Where(b => SameBytes(command.Path, BuildFile(b, command.Name))).ToList();
        how = same.Count switch
        {
            1 => "the command is a copy of it",
            0 => "the command matches none of them",
            _ => "the command matches more than one",
        };
        return same.Count == 1 ? same[0] : null;
    }

    /// <summary>A build that is a file is itself; a build folder holds the program under the command's name.</summary>
    private static string BuildFile(ProbeEntry build, string commandName)
        => build.IsDirectory ? Path.Join(build.Path, commandName) : build.Path;

    private static FileIdentity? Identity(string path)
    {
        try
        {
            return File.Exists(path) ? FileInspector.Inspect(path).Identity : null;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool SameBytes(string a, string b)
    {
        try
        {
            var left = new FileInfo(a);
            var right = new FileInfo(b);
            if (!left.Exists || !right.Exists || left.Length != right.Length || left.Length > MaxCompareBytes)
            {
                return false;
            }

            using FileStream x = File.OpenRead(a);
            using FileStream y = File.OpenRead(b);
            byte[] bx = new byte[81920];
            byte[] by = new byte[81920];
            while (true)
            {
                int nx = x.ReadAtLeast(bx, bx.Length, throwOnEndOfStream: false);
                int ny = y.ReadAtLeast(by, by.Length, throwOnEndOfStream: false);
                if (nx != ny || !bx.AsSpan(0, nx).SequenceEqual(by.AsSpan(0, ny)))
                {
                    return false;
                }

                if (nx == 0)
                {
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static Candidate? Offer(DetectorRun run, ProbeEntry command, ProbeEntry root, List<ProbeEntry> builds, ProbeEntry active, string how, int keep)
    {
        List<ProbeEntry> others = builds.Where(b => !string.Equals(b.Path, active.Path, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(b => VersionOf(b.Name), SemVerComparer.Instance)
            .ToList();
        List<ProbeEntry> kept = others.Take(keep).ToList();
        List<ProbeEntry> old = others.Skip(keep).ToList();
        IReadOnlyList<string> programs = run.Context.Processes.ExecutablePaths();
        List<ProbeEntry> running = old.Where(b => programs.Any(p => PathClaims.IsSameOrInside(p, b.Path))).ToList();
        old.RemoveAll(b => running.Contains(b));
        if (old.Count == 0)
        {
            return null;
        }

        string commandName = Path.GetFileNameWithoutExtension(command.Name);
        string activeVersion = VersionOf(active.Name);
        List<string> versions = old.Select(b => VersionOf(b.Name)).Order(SemVerComparer.Instance).ToList();
        List<string> keptVersions = kept.Select(b => VersionOf(b.Name)).ToList();
        var checks = new List<Check>
        {
            Check.Passed($"{commandName} uses {activeVersion} ({how}), which stays"),
        };
        if (keptVersions.Count > 0)
        {
            checks.Add(Check.Passed($"{Words.Join(keptVersions)} also stay{(keptVersions.Count == 1 ? "s" : string.Empty)} as a spare"));
        }

        if (running.Count > 0)
        {
            checks.Add(Check.Passed($"{Words.Join(running.Select(b => VersionOf(b.Name)).ToList())} still running, so left alone"));
        }

        return new Candidate
        {
            Key = root.Path,
            Paths = old.Select(b => b.Path).ToList(),
            Subtitle = $"Versions {Words.Join(versions)}",
            Facts = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["versions"] = Words.Join(versions),
                ["active"] = activeVersion,
                ["kept"] = Words.Join([activeVersion, .. keptVersions]),
                ["command"] = commandName,
            },
            Checks = checks,
        };
    }

    [GeneratedRegex(@"^[0-9]+(\.[0-9]+)*([-+][0-9A-Za-z.-]+?)?(\.exe)?$", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex DefaultPattern();

    /// <summary>Bound options of an <c>agentVersions</c> rule.</summary>
    public sealed record Options(IReadOnlyList<PathTemplate> Parents, IReadOnlyList<PathTemplate> ActiveLinks, int Keep, Regex Pattern);
}
