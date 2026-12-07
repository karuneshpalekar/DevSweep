using System.Globalization;
using DevSweep.Core.Cleaning;

namespace DevSweep.App.ViewModels;

/// <summary>
/// Which parts of each finding are ticked (one per project, say), shared by Clean up and Review.
/// A part starts the way its rule says (<see cref="FindingPart.SelectedByDefault"/>) the first time a
/// scan shows it; after that only the user changes it, so a new scan never ticks again what they unticked.
/// </summary>
public sealed class PartChoices
{
    private readonly HashSet<string> _excluded = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _seen = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Raised when a part is ticked or unticked.</summary>
    public event EventHandler? Changed;

    /// <summary>After a scan: parts seen for the first time start as their rule says; choices for parts that are gone are forgotten.</summary>
    public void Apply(IEnumerable<Finding> findings)
    {
        ArgumentNullException.ThrowIfNull(findings);
        List<FindingPart> parts = [.. findings.SelectMany(f => f.Parts)];
        var present = parts.Select(p => p.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        _excluded.RemoveWhere(path => !present.Contains(path));
        foreach (FindingPart part in parts.Where(p => !p.SelectedByDefault && !_seen.Contains(p.Path)))
        {
            _excluded.Add(part.Path);
        }

        _seen.Clear();
        _seen.UnionWith(present);
    }

    public bool IsIncluded(FindingPart part)
    {
        ArgumentNullException.ThrowIfNull(part);
        return _seen.Contains(part.Path) ? !_excluded.Contains(part.Path) : part.SelectedByDefault;
    }

    public void Set(FindingPart part, bool included)
    {
        ArgumentNullException.ThrowIfNull(part);
        SetCore(part, included);
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetAll(Finding finding, bool included)
    {
        ArgumentNullException.ThrowIfNull(finding);
        foreach (FindingPart part in finding.Parts)
        {
            SetCore(part, included);
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>The paths of the ticked parts, or null when the finding has no parts (it is cleaned whole).</summary>
    public IReadOnlyList<string>? Selected(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return finding.Parts.Count == 0 ? null : [.. finding.Parts.Where(IsIncluded).Select(p => p.Path)];
    }

    /// <summary>The size of what cleaning the finding removes: its ticked parts, or all of it.</summary>
    public long SizeOf(Finding finding)
    {
        ArgumentNullException.ThrowIfNull(finding);
        return finding.SizeOf(Selected(finding));
    }

    private void SetCore(FindingPart part, bool included)
    {
        _seen.Add(part.Path);
        if (included)
        {
            _excluded.Remove(part.Path);
        }
        else
        {
            _excluded.Add(part.Path);
        }
    }
}

/// <summary>The words for a finding's parts.</summary>
public static class PartLabels
{
    /// <summary>"All 4 projects selected", "1 project selected", "2 of 4 projects selected", "No projects selected, so nothing here is cleaned".</summary>
    public static string Picker(int chosen, int total, string kind)
    {
        ArgumentNullException.ThrowIfNull(kind);
        if (chosen == 0)
        {
            return $"No {kind} selected, so nothing here is cleaned";
        }

        if (chosen == total)
        {
            return total == 1 ? $"1 {Singular(kind)} selected" : string.Create(CultureInfo.InvariantCulture, $"All {total} {kind} selected");
        }

        return string.Create(CultureInfo.InvariantCulture, $"{chosen} of {total} {kind} selected");
    }

    /// <summary>The inspector's line under the parts.</summary>
    public static string Defaults(IReadOnlyList<FindingPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        return parts.All(p => p.SelectedByDefault)
            ? "All are selected. Untick any you want to keep in Review."
            : "None is selected. Tick the ones to remove in Review.";
    }

    /// <summary>"4 projects", "1 project": the heading over the parts.</summary>
    public static string Count(IReadOnlyList<FindingPart> parts)
    {
        ArgumentNullException.ThrowIfNull(parts);
        string kind = parts.Count > 0 ? parts[0].Kind : "parts";
        string text = parts.Count == 1 ? $"1 {Singular(kind)}" : string.Create(CultureInfo.InvariantCulture, $"{parts.Count} {kind}");
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static string Singular(string kind) => kind.EndsWith('s') ? kind[..^1] : kind;
}
