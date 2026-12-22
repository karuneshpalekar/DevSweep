using System.Globalization;
using System.Text.Json;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Detectors;
using DevSweep.Core.Inventory;
using DevSweep.Core.Locations;
using DevSweep.Core.Platform;
using DevSweep.Core.Rules;
using DevSweep.Core.Safety;

namespace DevSweep.Core.Packs.Detectors;

/// <summary>
/// <c>kind: agentConversations</c> (the Mac detector, ported). Antigravity 2 is an agent app: it keeps each conversation as
/// files named after the conversation's ID in the subfolders of its data folder (<c>conversations\&lt;id&gt;.db</c>,
/// <c>brain\&lt;id&gt;\</c>, <c>annotations\&lt;id&gt;.pbtxt</c>...), and lists them in <c>conversation_summaries.db</c> with the
/// project and folders each was for. Projects are JSON files (<c>%USERPROFILE%\.gemini\config\projects</c>).
/// <list type="bullet">
/// <item><c>paths</c>: the data folder (<c>%USERPROFILE%\.gemini\antigravity</c>, required);</item>
/// <item><c>roots</c>: the folders holding the projects' JSON;</item>
/// <item><c>app</c>: the app's name for the texts;</item>
/// <item><c>staleDays</c>: absent, projects whose folders are gone (ticked, and the project's entry goes too); set, projects not
/// worked on in that long (unticked);</item>
/// <item><c>requireApps</c>, <c>requireAppExes</c>, <c>requireAppPackageIds</c>: as for <c>paths</c> rules.</item>
/// </list>
/// The index is read from a copy with its <c>-wal</c> (<see cref="WinSqlite.QueryCopy"/>); the live database is never opened.
/// Conversations on remote machines, or with no folder, are never offered. One part per project, covering every file of its
/// conversations (<see cref="FindingPart.Also"/>).
/// </summary>
public sealed class AgentConversationsDetector : Detector<AgentConversationsDetector.Options>
{
    public const string IndexFile = "conversation_summaries.db";

    public const string IndexQuery = "SELECT conversation_id, project_id, workspace_uris FROM conversation_summaries";

    public override string Kind => "agentConversations";

    /// <summary>The conversations an index lists: ID, project ID, folder URIs.</summary>
    public static IReadOnlyList<ConversationRow> Rows(IReadOnlyList<string?[]> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var list = new List<ConversationRow>();
        foreach (string?[] row in rows)
        {
            string id = row.Length > 0 ? row[0] ?? string.Empty : string.Empty;
            if (id.Length == 0 || id.Contains('/', StringComparison.Ordinal) || id.Contains('\\', StringComparison.Ordinal))
            {
                continue;
            }

            list.Add(new ConversationRow(id, row.Length > 1 ? row[1] ?? string.Empty : string.Empty, Uris(row.Length > 2 ? row[2] : null)));
        }

        return list;
    }

    /// <summary>A project's JSON: its ID, name, local folders and whether any of its folders is remote; null when it isn't one.</summary>
    public static AgentProject? Project(string json, string file)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("id", out JsonElement idValue)
                || idValue.ValueKind != JsonValueKind.String || idValue.GetString() is not { Length: > 0 } id)
            {
                return null;
            }

            string name = root.TryGetProperty("name", out JsonElement n) && n.ValueKind == JsonValueKind.String ? n.GetString() ?? id : id;
            var folders = new List<string>();
            bool remote = false;
            if (root.TryGetProperty("projectResources", out JsonElement resources) && resources.ValueKind == JsonValueKind.Object
                && resources.TryGetProperty("resources", out JsonElement list) && list.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement resource in list.EnumerateArray().Where(r => r.ValueKind == JsonValueKind.Object))
                {
                    foreach (JsonProperty kind in resource.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object))
                    {
                        if (!kind.Value.TryGetProperty("folderUri", out JsonElement uri) || uri.ValueKind != JsonValueKind.String)
                        {
                            continue;
                        }

                        if (WorkspaceStorageDetector.LocalPath(uri.GetString()!) is { } local)
                        {
                            folders.Add(local);
                        }
                        else
                        {
                            remote = true;
                        }
                    }
                }
            }

            return new AgentProject(id, name, folders, remote, file);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Files and folders in the data folder's subfolders named after a conversation ID (<c>&lt;id&gt;</c>, <c>&lt;id&gt;.db</c>...), by ID.</summary>
    private static Dictionary<string, List<ProbeEntry>> Files(string dataFolder)
    {
        ArgumentNullException.ThrowIfNull(dataFolder);
        var all = new Dictionary<string, List<ProbeEntry>>(StringComparer.OrdinalIgnoreCase);
        foreach (ProbeEntry sub in FileProbe.List(dataFolder).Entries.Where(e => e.CanEnter))
        {
            foreach (ProbeEntry item in FileProbe.List(sub.Path).Entries.Where(e => !e.IsReparsePoint && !e.IsCloudPlaceholder))
            {
                int dot = item.Name.IndexOf('.', StringComparison.Ordinal);
                string id = dot < 0 ? item.Name : item.Name[..dot];
                // Conversation IDs are UUIDs; anything else isn't one conversation's.
                if (!SafetyPolicy.IsUuid(id))
                {
                    continue;
                }

                if (!all.TryGetValue(id, out List<ProbeEntry>? owned))
                {
                    all[id] = owned = [];
                }

                owned.Add(item);
            }
        }

        return all;
    }

    protected override Options? BindOptions(OptionReader options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new Options(
            options.Paths("paths", required: true),
            options.Paths("roots"),
            options.Text("app") ?? "the agent",
            options.Number("staleDays", 1, 3650),
            PathsDetector.RequiredApp(options.TextList("requireApps"), options.TextList("requireAppExes"), options.TextList("requireAppPackageIds")));
    }

    protected override IReadOnlyList<Candidate> Detect(DetectorRun run, Options options)
    {
        ArgumentNullException.ThrowIfNull(run);
        ArgumentNullException.ThrowIfNull(options);
        var checks = new List<Check>();
        if (!PathsDetector.RequiredAppIsThere(run, options.RequireApp, checks))
        {
            return [];
        }

        string? data = options.Paths.SelectMany(t => run.Expand(t).Matches).Where(m => m.CanEnter).Select(m => m.Path).FirstOrDefault();
        if (data is null)
        {
            return [];
        }

        IReadOnlyList<string?[]>? raw = WinSqlite.QueryCopy(Path.Join(data, IndexFile), IndexQuery, 3);
        if (raw is null)
        {
            run.Note($"{Path.Join(data, IndexFile)} couldn't be read, so no conversations were looked at");
            return [];
        }

        IReadOnlyList<ConversationRow> rows = Rows(raw);
        if (rows.Count == 0)
        {
            return [];
        }

        var projects = new Dictionary<string, AgentProject>(StringComparer.Ordinal);
        foreach (ProbeEntry folder in options.Roots.SelectMany(t => run.Expand(t).Matches).Where(m => m.CanEnter))
        {
            foreach (ProbeEntry file in FileProbe.List(folder.Path).Entries.Where(e => !e.IsDirectory && e.Name.EndsWith(".json", StringComparison.OrdinalIgnoreCase)))
            {
                if (run.Context.Locations.Environment.ReadAllText(file.Path) is { } json && Project(json, file.Path) is { } project)
                {
                    projects[project.Id] = project;
                }
            }
        }

        Dictionary<string, List<ProbeEntry>> files = Files(data);
        var byProject = new Dictionary<string, Group>(StringComparer.OrdinalIgnoreCase);
        var order = new List<string>();
        int skipped = 0;
        foreach (ConversationRow row in rows)
        {
            run.ThrowIfCancelled();
            if (!files.TryGetValue(row.Id, out List<ProbeEntry>? owned) || owned.Count == 0)
            {
                continue;
            }

            AgentProject? project = projects.GetValueOrDefault(row.ProjectId);
            var folders = new List<string>(project?.Folders ?? []);
            bool remote = project?.Remote == true;
            foreach (string uri in row.WorkspaceUris)
            {
                if (WorkspaceStorageDetector.LocalPath(uri) is not { } local)
                {
                    remote = true;
                }
                else if (!folders.Contains(local, StringComparer.OrdinalIgnoreCase))
                {
                    folders.Add(local);
                }
            }

            // Never guess about conversations on remote machines or with no folder.
            if (remote || folders.Count == 0)
            {
                skipped++;
                continue;
            }

            string key = project?.Id ?? string.Join('\n', folders.Order(StringComparer.OrdinalIgnoreCase));
            DateTime used = owned.Max(o => o.ChangedUtc);
            if (!byProject.TryGetValue(key, out Group? group))
            {
                order.Add(key);
                byProject[key] = group = new Group(project?.Name ?? WorkspaceStorageDetector.ProjectName(folders[0]), folders, project);
            }

            group.Paths.AddRange(owned.Select(o => o.Path));
            group.LastUsed = used > group.LastUsed ? used : group.LastUsed;
            group.Count++;
        }

        if (skipped > 0)
        {
            checks.Add(Check.Passed(string.Create(CultureInfo.InvariantCulture,
                $"{skipped} conversation{(skipped == 1 ? " on a remote machine or with no folder was" : "s on remote machines or with no folder were")} left alone")));
        }

        var entries = new List<ProjectData>();
        foreach (Group group in order.Select(key => byProject[key]))
        {
            var paths = new List<string>(group.Paths);
            // A project whose folder is gone goes too, so the app stops listing it.
            if (options.StaleDays is null && group.Project is { } project && ProjectDataCandidates.Exists(group.Folders) == false)
            {
                paths.Add(project.File);
            }

            entries.Add(new ProjectData(group.Name, group.Folders, group.LastUsed, paths,
                string.Create(CultureInfo.InvariantCulture, $"{group.Count} conversation{(group.Count == 1 ? string.Empty : "s")}")));
        }

        string app = options.App;
        var text = new ProjectDataText(app, "conversations", "last used", "projects not used lately",
            [Check.Passed("Each project's folder is gone from this PC"), Check.Passed($"Only {app}'s conversations about these projects are removed, with the project's entry in {app}")],
            [Check.Passed($"Each project still exists and stays in {app}; only its earlier conversations are removed"), Check.Warning("Removed conversations can't be opened again")]);
        return ProjectDataCandidates.Build(entries, text, options.StaleDays, run.Context.Now.UtcDateTime, checks);
    }

    private static List<string> Uris(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Array
                ? [.. doc.RootElement.EnumerateArray().Where(u => u.ValueKind == JsonValueKind.String).Select(u => u.GetString()!)]
                : [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>The conversations of one project, as they are gathered.</summary>
    private sealed class Group(string name, List<string> folders, AgentProject? project)
    {
        public string Name { get; } = name;

        public List<string> Folders { get; } = folders;

        public AgentProject? Project { get; } = project;

        public List<string> Paths { get; } = [];

        public DateTime LastUsed { get; set; } = DateTime.MinValue;

        public int Count { get; set; }
    }

    /// <summary>One conversation in the index.</summary>
    public sealed record ConversationRow(string Id, string ProjectId, IReadOnlyList<string> WorkspaceUris);

    /// <summary>One project's JSON.</summary>
    public sealed record AgentProject(string Id, string Name, IReadOnlyList<string> Folders, bool Remote, string File);

    /// <summary>Bound options of an <c>agentConversations</c> rule.</summary>
    public sealed record Options(IReadOnlyList<PathTemplate> Paths, IReadOnlyList<PathTemplate> Roots, string App, int? StaleDays, AppHint? RequireApp);
}
