using System.Globalization;
using System.Text;
using System.Text.Json;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Detectors;
using DevSweep.Core.Locations;
using DevSweep.Core.Rules;
using DevSweep.Core.Safety;

namespace DevSweep.Core.Packs.Detectors;

/// <summary>
/// <c>kind: claudeSessions</c> (the Mac detector, ported). Claude Code saves each session as <c>&lt;id&gt;.jsonl</c> (sometimes with a
/// folder <c>&lt;id&gt;\</c>) under <c>%USERPROFILE%\.claude\projects\&lt;encoded project path&gt;\</c>. The folder name is a lossy
/// encoding of the path (<see cref="FolderName"/>), so a session is only offered when the working directory recorded inside it
/// encodes to the name of the folder it's in. Anything else there, above all <c>memory\</c>, is never offered (and
/// <see cref="SafetyPolicy.IsProtectedClaudeData"/> refuses it whatever a rule says).
/// <list type="bullet">
/// <item><c>paths</c>: <c>%USERPROFILE%\.claude\projects</c> (required);</item>
/// <item><c>app</c>: "Claude Code";</item>
/// <item><c>staleDays</c>: absent, projects whose folder is gone (ticked); set, projects not used that long (unticked).</item>
/// </list>
/// A project with a session used in the last day is left out whole: it may still be open even if its folder was just moved.
/// </summary>
public sealed class ClaudeSessionsDetector : Detector<ClaudeSessionsDetector.Options>
{
    private const int HeadBytes = 512 * 1024;

    public override string Kind => "claudeSessions";

    /// <summary>How Claude Code names a project's folder: every character that isn't an ASCII letter or digit becomes a dash (<c>C:\Users\me\my_app</c> is <c>C--Users-me-my-app</c>).</summary>
    public static string FolderName(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var name = new StringBuilder(path.Length);
        foreach (char c in path)
        {
            name.Append(char.IsAsciiLetterOrDigit(c) ? c : '-');
        }

        return name.ToString();
    }

    /// <summary>The first working directory (<c>"cwd"</c>) a session file records, read from its first 512 KB; null when there is none.</summary>
    public static string? WorkingDirectory(string sessionFile)
    {
        ArgumentNullException.ThrowIfNull(sessionFile);
        byte[] head;
        try
        {
            using var stream = new FileStream(sessionFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            head = new byte[(int)Math.Min(HeadBytes, stream.Length)];
            stream.ReadExactly(head);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        return WorkingDirectory(head);
    }

    /// <summary>The first <c>"cwd"</c> in JSON lines.</summary>
    public static string? WorkingDirectory(ReadOnlySpan<byte> lines)
    {
        while (!lines.IsEmpty)
        {
            int end = lines.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? lines : lines[..end];
            lines = end < 0 ? [] : lines[(end + 1)..];
            if (line.IndexOf("\"cwd\""u8) < 0)
            {
                continue;
            }

            try
            {
                var reader = new Utf8JsonReader(line);
                using JsonDocument doc = JsonDocument.ParseValue(ref reader);
                if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("cwd", out JsonElement cwd)
                    && cwd.ValueKind == JsonValueKind.String && cwd.GetString() is { Length: > 0 } text)
                {
                    return text;
                }
            }
            catch (JsonException)
            {
                // A line cut off at the end of the head, or not JSON: try the next.
            }
        }

        return null;
    }

    protected override Options? BindOptions(OptionReader options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new Options(options.Paths("paths", required: true), options.Text("app") ?? "Claude Code", options.Number("staleDays", 1, 3650));
    }

    protected override IReadOnlyList<Candidate> Detect(DetectorRun run, Options options)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(options);
        DateTime now = run.Context.Now.UtcDateTime;
        DateTime justUsed = now.AddDays(-1);
        var checks = new List<Check>();
        var byProject = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
        var active = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int mismatched = 0;
        foreach (PathTemplate template in options.Paths)
        {
            PathExpansion expansion = run.Expand(template);
            checks.AddRange(expansion.Skipped.Select(path => Check.Warning($"{path} is a link or cloud folder; DevSweep does not follow it.")));
            foreach (ProbeEntry root in expansion.Matches.Where(m => m.CanEnter))
            {
                ProbeListing projects = FileProbe.List(root.Path);
                if (projects.Error == ProbeError.AccessDenied)
                {
                    run.Denied(root.Path);
                }

                foreach (ProbeEntry dir in projects.Entries.Where(e => e.CanEnter))
                {
                    ProbeListing listing = FileProbe.List(dir.Path);
                    foreach (ProbeEntry file in listing.Entries.Where(e => !e.IsDirectory && !e.IsReparsePoint && !e.IsCloudPlaceholder
                        && e.Name.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)))
                    {
                        run.ThrowIfCancelled();
                        string id = file.Name[..^".jsonl".Length];
                        if (!SafetyPolicy.IsUuid(id))
                        {
                            continue;
                        }

                        string? cwd = WorkingDirectory(file.Path);
                        if (cwd is null || !string.Equals(FolderName(cwd), dir.Name, StringComparison.OrdinalIgnoreCase))
                        {
                            mismatched++;
                            continue;
                        }

                        string project = Path.TrimEndingDirectorySeparator(cwd);
                        var owned = new List<string> { file.Path };
                        DateTime used = file.ChangedUtc;
                        if (listing.Entries.FirstOrDefault(e => e.CanEnter && e.Name.Equals(id, StringComparison.OrdinalIgnoreCase)) is { Path.Length: > 0 } extra)
                        {
                            owned.Add(extra.Path);
                            DateTime inside = Newest(extra.Path, extra.ChangedUtc);
                            used = inside > used ? inside : used;
                        }

                        if (used > justUsed)
                        {
                            active.Add(project);
                        }

                        if (!byProject.TryGetValue(project, out Group? group))
                        {
                            byProject[project] = group = new Group();
                        }

                        group.Paths.AddRange(owned);
                        group.LastUsed = used > group.LastUsed ? used : group.LastUsed;
                        group.Count++;
                    }
                }
            }
        }

        if (mismatched > 0)
        {
            checks.Add(Check.Passed(string.Create(CultureInfo.InvariantCulture,
                $"{mismatched} session{(mismatched == 1 ? " whose" : "s whose")} recorded folder doesn't match where {(mismatched == 1 ? "it is" : "they are")} saved left alone")));
        }

        if (active.Count > 0)
        {
            checks.Add(Check.Passed(string.Create(CultureInfo.InvariantCulture,
                $"{active.Count} project{(active.Count == 1 ? string.Empty : "s")} used in the last day left alone")));
        }

        var entries = byProject
            .Where(p => !active.Contains(p.Key))
            .OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase)
            .Select(p => new ProjectData(WorkspaceStorageDetector.ProjectName(p.Key), [p.Key], p.Value.LastUsed, p.Value.Paths,
                string.Create(CultureInfo.InvariantCulture, $"{p.Value.Count} session{(p.Value.Count == 1 ? string.Empty : "s")}")))
            .ToList();
        string app = options.App;
        var text = new ProjectDataText(app, "chat history", "last used", "projects not used lately",
            [Check.Passed("Each project's folder is gone from this PC"), Check.Passed($"Only saved sessions are removed; {app}'s memory and settings are never touched")],
            [Check.Passed($"Each project still exists; only its saved {app} sessions are removed"), Check.Warning("Removed sessions can't be resumed")]);
        return ProjectDataCandidates.Build(entries, text, options.StaleDays, now, checks);
    }

    /// <summary>The newest write time in a session's folder (two levels deep is plenty: it holds tool output files).</summary>
    private static DateTime Newest(string folder, DateTime newest, int depth = 0)
    {
        foreach (ProbeEntry entry in FileProbe.List(folder).Entries)
        {
            if (entry.ChangedUtc > newest)
            {
                newest = entry.ChangedUtc;
            }

            if (entry.CanEnter && depth < 2)
            {
                newest = Newest(entry.Path, newest, depth + 1);
            }
        }

        return newest;
    }

    /// <summary>The sessions of one project, as they are gathered.</summary>
    private sealed class Group
    {
        public List<string> Paths { get; } = [];

        public DateTime LastUsed { get; set; } = DateTime.MinValue;

        public int Count { get; set; }
    }

    /// <summary>Bound options of a <c>claudeSessions</c> rule.</summary>
    public sealed record Options(IReadOnlyList<PathTemplate> Paths, string App, int? StaleDays);
}
