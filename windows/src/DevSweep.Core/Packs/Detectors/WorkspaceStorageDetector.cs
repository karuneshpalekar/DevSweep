using System.Globalization;
using System.Text.Json;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Detectors;
using DevSweep.Core.Inventory;
using DevSweep.Core.Locations;
using DevSweep.Core.Rules;

namespace DevSweep.Core.Packs.Detectors;

/// <summary>
/// <c>kind: workspaceStorage</c> (the Mac detector, ported). VS Code and the editors built on it
/// (Cursor, Windsurf, Antigravity...) keep a folder per project under <c>User\workspaceStorage\&lt;hash&gt;</c>:
/// its search index, extension data and AI chat history. They stay when the project is deleted or moved.
/// Each folder's <c>workspace.json</c> names the project (<c>folder</c> or <c>workspace</c>, a <c>file://</c> URI);
/// remote ones (SSH, containers, WSL) and anything that isn't a local path are never touched.
/// <list type="bullet">
/// <item><c>paths</c>: the <c>workspaceStorage</c> folders (required);</item>
/// <item><c>app</c>: the editor's name for the texts ("VS Code");</item>
/// <item><c>staleDays</c>: absent, one item for projects whose folder is gone from this PC (every project ticked);
/// set, one item for projects that still exist but weren't opened in that many days (nothing ticked until chosen in Review);</item>
/// <item><c>requireApps</c>, <c>requireAppExes</c>, <c>requireAppPackageIds</c>: as for <c>paths</c> rules.</item>
/// </list>
/// One part per project, so Review can leave any of them out.
/// </summary>
public sealed class WorkspaceStorageDetector : Detector<WorkspaceStorageDetector.Options>
{
    public const string PartKind = ProjectDataCandidates.PartKind;

    private static readonly string[] ProjectKeys = ["folder", "workspace"];

    private static readonly string[] StateFiles = ["state.vscdb", "state.vscdb.backup", "workspace.json"];

    public override string Kind => "workspaceStorage";

    /// <summary>
    /// The local path a <c>file://</c> URI names (<c>file:///c%3A/Users/x/my%20app</c> is <c>C:\Users\x\my app</c>), or null for
    /// anything else: other schemes (<c>vscode-remote://</c>), a host (a network share), or no drive letter.
    /// </summary>
    public static string? LocalPath(string uri)
    {
        ArgumentNullException.ThrowIfNull(uri);
        const string scheme = "file://";
        if (!uri.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        string rest = uri[scheme.Length..];
        if (!rest.StartsWith('/'))
        {
            return null; // file://server/share: a network share, never looked at.
        }

        string path;
        try
        {
            path = Uri.UnescapeDataString(rest);
        }
        catch (UriFormatException)
        {
            return null;
        }

        if (path.Length < 3 || !char.IsAsciiLetter(path[1]) || path[2] != ':' || (path.Length > 3 && path[3] != '/'))
        {
            return null;
        }

        string local = char.ToUpperInvariant(path[1]) + path[2..].Replace('/', '\\');
        if (local.Length == 2)
        {
            local += "\\";
        }

        return local.Length > 3 ? local.TrimEnd('\\') : local;
    }

    /// <summary>The project a <c>workspace.json</c> names, as a local path; null when it names none or a remote one.</summary>
    public static string? Project(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            foreach (string key in ProjectKeys)
            {
                if (doc.RootElement.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String)
                {
                    return LocalPath(value.GetString()!);
                }
            }

            return null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>A folder's name; a <c>.code-workspace</c> file without its extension; the editor's own untitled workspaces as "Untitled workspace".</summary>
    public static string ProjectName(string project)
    {
        ArgumentNullException.ThrowIfNull(project);
        string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(project));
        if (name.Equals("workspace.json", StringComparison.OrdinalIgnoreCase))
        {
            return "Untitled workspace";
        }

        if (name.EndsWith(".code-workspace", StringComparison.OrdinalIgnoreCase))
        {
            return name[..^".code-workspace".Length];
        }

        return name.Length > 0 ? name : project;
    }

    protected override Options? BindOptions(OptionReader options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return new Options(
            options.Paths("paths", required: true),
            options.Text("app") ?? "the editor",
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

        var entries = new List<ProjectData>();
        int remote = 0;
        foreach (PathTemplate template in options.Paths)
        {
            PathExpansion expansion = run.Expand(template);
            checks.AddRange(expansion.Skipped.Select(path => Check.Warning($"{path} is a link or cloud folder; DevSweep does not follow it.")));
            foreach (ProbeEntry root in expansion.Matches.Where(m => m.CanEnter))
            {
                ProbeListing listing = FileProbe.List(root.Path);
                if (listing.Error == ProbeError.AccessDenied)
                {
                    run.Denied(root.Path);
                }

                foreach (ProbeEntry entry in listing.Entries.Where(e => e.CanEnter))
                {
                    run.ThrowIfCancelled();
                    string? json = run.Context.Locations.Environment.ReadAllText(Path.Join(entry.Path, "workspace.json"));
                    string? project = json is null ? null : Project(json);
                    if (project is null)
                    {
                        remote += json is null ? 0 : 1;
                        continue;
                    }

                    entries.Add(new ProjectData(ProjectName(project), [project], LastOpened(entry), [entry.Path]));
                }
            }
        }

        if (remote > 0)
        {
            checks.Add(Check.Passed(string.Create(CultureInfo.InvariantCulture,
                $"{remote} workspace{(remote == 1 ? " that isn't" : "s that aren't")} a folder on this PC (SSH, containers, WSL) left alone")));
        }

        string app = options.App;
        var text = new ProjectDataText(app, "data", "last opened", "projects not opened lately",
            [Check.Passed("Each project's folder is gone from this PC"), Check.Passed($"Only {app}'s data about these projects is removed")],
            [Check.Passed($"Each project still exists; only {app}'s data about it is removed"), Check.Warning($"This includes {app}'s AI chat history for these projects")]);
        return ProjectDataCandidates.Build(entries, text, options.StaleDays, run.Context.Now.UtcDateTime, checks);
    }

    /// <summary>When the editor last wrote this project's state, which it does while the project is open.</summary>
    private static DateTime LastOpened(ProbeEntry folder)
    {
        DateTime newest = folder.LastWriteUtc;
        foreach (string name in StateFiles)
        {
            if (FileProbe.Stat(Path.Join(folder.Path, name)) is { } file && file.LastWriteUtc > newest)
            {
                newest = file.LastWriteUtc;
            }
        }

        return newest;
    }

    /// <summary>Bound options of a <c>workspaceStorage</c> rule.</summary>
    public sealed record Options(IReadOnlyList<PathTemplate> Paths, string App, int? StaleDays, AppHint? RequireApp);
}
