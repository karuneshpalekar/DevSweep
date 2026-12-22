using System.Globalization;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Detectors;

namespace DevSweep.Core.Packs.Detectors;

/// <summary>What an app keeps about one project: its folders, when the app last used it, and the files that hold the data.</summary>
/// <param name="Name">The project's name ("payments-api").</param>
/// <param name="Folders">The project's local folders (one for an editor workspace; an agent project can have several).</param>
/// <param name="LastUsed">When the app last used it (UTC).</param>
/// <param name="Paths">The files and folders that hold the app's data about it; the first is the part's own path.</param>
/// <param name="Detail">Shown after the path ("3 conversations"), or null.</param>
public sealed record ProjectData(string Name, IReadOnlyList<string> Folders, DateTime LastUsed, IReadOnlyList<string> Paths, string? Detail = null);

/// <summary>How the shared builder words an app's item.</summary>
/// <param name="App">The app's name ("VS Code").</param>
/// <param name="Noun">What is kept ("data", "conversations", "chat history").</param>
/// <param name="Used">How the subtitle says when ("last opened", "last used").</param>
/// <param name="IdleTitle">The end of the idle item's title ("projects not opened lately").</param>
/// <param name="MissingChecks">The first checks of the item for deleted projects.</param>
/// <param name="IdleChecks">The first checks of the item for idle projects.</param>
public sealed record ProjectDataText(string App, string Noun, string Used, string IdleTitle, IReadOnlyList<Check> MissingChecks, IReadOnlyList<Check> IdleChecks);

/// <summary>
/// Editor and agent project data share one item shape (Mac <c>projectDataCandidates</c>): one item per rule with one part per
/// project. Without <c>staleDays</c>, projects whose folders are all gone from this PC (every part ticked); with it, projects
/// still here but unused that long (nothing ticked until chosen in Review). A project with a folder on a drive that isn't
/// connected, or on a network path, is never called deleted.
/// </summary>
public static class ProjectDataCandidates
{
    public const string PartKind = "projects";

    /// <param name="entries">Every project the app keeps data about.</param>
    /// <param name="text">The wording.</param>
    /// <param name="staleDays">Null for deleted projects; else days without use.</param>
    /// <param name="now">The scan's time (UTC).</param>
    /// <param name="checks">Checks gathered so far (sources skipped and so on); the head checks go before them.</param>
    public static IReadOnlyList<Candidate> Build(IReadOnlyList<ProjectData> entries, ProjectDataText text, int? staleDays, DateTime now, List<Check> checks)
    {
        ArgumentNullException.ThrowIfNull(entries);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(checks);
        DateTime? idleBefore = staleDays is int days ? now.AddDays(-days) : null;
        bool idle = idleBefore is not null;
        var found = new List<(ProjectData Entry, FindingPart Part)>();
        int unknown = 0;
        foreach (ProjectData e in entries)
        {
            if (e.Paths.Count == 0 || e.Folders.Count == 0)
            {
                continue;
            }

            if (Exists(e.Folders) is not bool exists)
            {
                unknown++;
                continue;
            }

            string ago = LargeOldFilesDetector.Ago(e.LastUsed, now);
            string detail = e.Detail is null ? string.Empty : " · " + e.Detail;
            string shown = e.Folders[0];
            IReadOnlyList<string>? also = e.Paths.Count > 1 ? e.Paths.Skip(1).ToList() : null;
            if (idle)
            {
                if (!exists || e.LastUsed >= idleBefore)
                {
                    continue;
                }

                found.Add((e, new FindingPart(e.Paths[0], e.Name, $"{shown}{detail} · {text.Used} {ago}", 0, PartKind, SelectedByDefault: false, also)));
            }
            else if (!exists)
            {
                found.Add((e, new FindingPart(e.Paths[0], e.Name, $"{shown} · no longer on this PC{detail} · {text.Used} {ago}", 0, PartKind, Also: also)));
            }
        }

        if (unknown > 0)
        {
            checks.Add(Check.Passed(string.Create(CultureInfo.InvariantCulture,
                $"{unknown} project{(unknown == 1 ? " is" : "s are")} on a drive that isn't connected now, so {(unknown == 1 ? "it was" : "they were")} left alone")));
        }

        if (found.Count == 0)
        {
            return [];
        }

        found.Sort((a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Part.Title, b.Part.Title));
        var head = new List<Check>(idle ? text.IdleChecks : text.MissingChecks);
        if (idle)
        {
            head.Add(Check.Passed("Nothing is selected until you tick it in Review"));
        }

        head.Add(Check.Passed("Each project can be left out in Review"));
        checks.InsertRange(0, head);
        int n = found.Count;
        string app = text.App;
        return
        [
            new Candidate
            {
                Key = idle ? "idle" : "missing",
                Paths = [.. found.SelectMany(f => f.Part.AllPaths)],
                Title = idle ? $"{app} {text.Noun} for {text.IdleTitle}" : $"{app} {text.Noun} for deleted projects",
                Subtitle = string.Create(CultureInfo.InvariantCulture, $"{n} project{(n == 1 ? string.Empty : "s")} · choose which in Review"),
                Facts = new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["app"] = app,
                    ["days"] = staleDays?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                    ["projects"] = n.ToString(CultureInfo.InvariantCulture),
                },
                Checks = checks,
                Parts = [.. found.Select(f => f.Part)],
                PartKind = PartKind,
            },
        ];
    }

    /// <summary>
    /// Whether any of the project's folders is still there; null when none is and at least one can't be told
    /// (its drive isn't connected, or a network path).
    /// </summary>
    public static bool? Exists(IReadOnlyList<string> folders)
    {
        ArgumentNullException.ThrowIfNull(folders);
        bool unknown = false;
        foreach (string folder in folders)
        {
            switch (Exists(folder))
            {
                case true:
                    return true;
                case null:
                    unknown = true;
                    break;
            }
        }

        return unknown ? null : false;
    }

    private static bool? Exists(string project)
    {
        string? root = Path.GetPathRoot(project);
        if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal) || FileProbe.Stat(root) is null)
        {
            return null;
        }

        return FileProbe.Stat(project) is not null;
    }
}
