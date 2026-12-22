using DevSweep.Core.Detectors;
using DevSweep.Core.Scanning;

namespace DevSweep.Core.Cleaning;

/// <summary>What <see cref="PartSelection.Choose"/> decided: the ticked part paths per finding id (null = the whole item), or why it can't.</summary>
public sealed record PartChoice(IReadOnlyDictionary<string, IReadOnlyList<string>?> Selected, IReadOnlyList<string> Problems)
{
    /// <summary>The parts chosen for <paramref name="finding"/>: null cleans the whole item (it has no parts).</summary>
    public IReadOnlyList<string>? For(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return Selected.TryGetValue(finding.Id, out IReadOnlyList<string>? chosen) ? chosen : null;
    }
}

/// <summary>
/// Choosing a finding's parts without Review (P16, <c>devsweep clean --part / --all-parts</c>). Without either, the parts
/// ticked by default are chosen, as Review would start. <c>--part</c> matches a part's name (letter case ignored) or one of its
/// paths, across every chosen finding; a name that matches nothing, or two parts of one finding, is a problem and nothing runs.
/// </summary>
public static class PartSelection
{
    /// <summary>The parts Review would start with ticked; null when the finding has no parts.</summary>
    public static IReadOnlyList<string>? Defaults(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return finding.Parts.Count == 0 ? null : [.. finding.Parts.Where(p => p.SelectedByDefault).Select(p => p.Path)];
    }

    /// <summary>The parts of <paramref name="finding"/> called <paramref name="name"/>, or covering it as a path.</summary>
    public static IReadOnlyList<FindingPart> Matching(Finding finding, string name)
    {
        ArgumentNullException.ThrowIfNull(finding);
        ArgumentNullException.ThrowIfNull(name);
        string trimmed = name.Trim();
        string asPath = Path.TrimEndingDirectorySeparator(trimmed);
        return [.. finding.Parts.Where(p => string.Equals(p.Title, trimmed, StringComparison.OrdinalIgnoreCase) || p.Covers(asPath))];
    }

    /// <summary>Which parts of each finding go.</summary>
    /// <param name="findings">The findings to clean.</param>
    /// <param name="names">The <c>--part</c> values (names or paths); empty for the defaults.</param>
    /// <param name="allParts"><c>--all-parts</c>: every part of every finding.</param>
    public static PartChoice Choose(IReadOnlyList<Finding> findings, IReadOnlyList<string> names, bool allParts)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(names);
        var problems = new List<string>();
        var selected = new Dictionary<string, IReadOnlyList<string>?>(StringComparer.Ordinal);
        if (allParts && names.Count > 0)
        {
            problems.Add("Use --part or --all-parts, not both.");
            return new PartChoice(selected, problems);
        }

        var matched = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Finding finding in findings)
        {
            if (finding.Parts.Count == 0)
            {
                selected[finding.Id] = null;
                continue;
            }

            if (allParts)
            {
                selected[finding.Id] = [.. finding.Parts.Select(p => p.Path)];
                continue;
            }

            if (names.Count == 0)
            {
                selected[finding.Id] = Defaults(finding);
                continue;
            }

            var chosen = new List<string>();
            foreach (string name in names)
            {
                IReadOnlyList<FindingPart> parts = Matching(finding, name);
                if (parts.Count > 1)
                {
                    problems.Add($"\"{name}\" matches {parts.Count} {finding.Parts[0].Kind} of {finding.Title} ({string.Join(", ", parts.Select(p => p.Path))}). Give the path instead.");
                }
                else if (parts.Count == 1)
                {
                    matched.Add(name);
                    if (!chosen.Contains(parts[0].Path, StringComparer.OrdinalIgnoreCase))
                    {
                        chosen.Add(parts[0].Path);
                    }
                }
            }

            // In the finding's order, as Review lists them.
            selected[finding.Id] = [.. finding.Parts.Select(p => p.Path).Where(p => chosen.Contains(p, StringComparer.OrdinalIgnoreCase))];
        }

        foreach (string name in names.Where(n => !matched.Contains(n)).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (problems.Exists(p => p.StartsWith($"\"{name}\" matches", StringComparison.Ordinal)))
            {
                continue;
            }

            List<Finding> withParts = [.. findings.Where(f => f.Parts.Count > 0)];
            problems.Add(withParts.Count == 0
                ? $"There is no part called \"{name}\": {Words.Join([.. findings.Select(f => f.Title)])} {(findings.Count == 1 ? "is" : "are")} cleaned as a whole."
                : $"There is no part called \"{name}\". The parts are: {string.Join("; ", withParts.Select(f => $"{f.Title}: {string.Join(", ", f.Parts.Select(p => p.Title))}"))}.");
        }

        return new PartChoice(selected, problems);
    }

    /// <summary>
    /// One line per part for text output: <c>[x] name  size  subtitle</c> (<c>[ ]</c> when not chosen). <paramref name="chosen"/>
    /// null means the parts ticked by default.
    /// </summary>
    public static IReadOnlyList<string> Lines(Finding finding, IReadOnlyCollection<string>? chosen = null)
    {
        ArgumentNullException.ThrowIfNull(finding);
        if (finding.Parts.Count == 0)
        {
            return [];
        }

        int width = Math.Min(32, finding.Parts.Max(p => p.Title.Length));
        return [.. finding.Parts.Select(p =>
        {
            bool ticked = chosen is null ? p.SelectedByDefault : chosen.Contains(p.Path, StringComparer.OrdinalIgnoreCase);
            string line = $"[{(ticked ? "x" : " ")}] {p.Title.PadRight(width)}  {SizeText.Format(p.Size),9}";
            return p.Subtitle.Length == 0 ? line : $"{line}  {p.Subtitle}";
        })];
    }

    /// <summary>"2 of 3 profiles chosen" and the like.</summary>
    public static string Summary(Finding finding, IReadOnlyCollection<string>? chosen)
    {
        ArgumentNullException.ThrowIfNull(finding);
        if (finding.Parts.Count == 0)
        {
            return "the whole item";
        }

        int count = chosen?.Count ?? finding.Parts.Count;
        string kind = finding.Parts[0].Kind;
        string one = kind.EndsWith('s') ? kind[..^1] : kind;
        return count == 0 ? $"no {kind}"
            : finding.Parts.Count == 1 ? $"1 {one}"
            : count == finding.Parts.Count ? $"all {count} {kind}"
            : $"{count} of {finding.Parts.Count} {kind}";
    }
}

/// <summary>Finding the items named on the command line: a finding id (<c>chrome-cache:profiles</c>) or a rule id (all its findings).</summary>
public static class FindingLookup
{
    public static (IReadOnlyList<Finding> Found, IReadOnlyList<string> Problems) Find(IReadOnlyList<Finding> findings, IReadOnlyList<string> ids)
    {
        ArgumentNullException.ThrowIfNull(findings);
        ArgumentNullException.ThrowIfNull(ids);
        var found = new List<Finding>();
        var problems = new List<string>();
        foreach (string id in ids)
        {
            List<Finding> matches = [.. findings.Where(f => string.Equals(f.Id, id, StringComparison.OrdinalIgnoreCase))];
            if (matches.Count == 0)
            {
                matches = [.. findings.Where(f => string.Equals(f.RuleId, id, StringComparison.OrdinalIgnoreCase))];
            }

            if (matches.Count == 0)
            {
                problems.Add($"Nothing called \"{id}\" was found by this scan. devsweep scan lists each item's id.");
            }

            found.AddRange(matches.Where(m => !found.Exists(f => string.Equals(f.Id, m.Id, StringComparison.Ordinal))));
        }

        return (found, problems);
    }
}
