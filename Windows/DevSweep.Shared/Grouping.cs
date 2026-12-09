namespace DevSweep;

/// <summary>Findings grouped by risk, safest first, as the Clean up list shows them.</summary>
public sealed record FindingGroup(RiskInfo Risk, IReadOnlyList<Finding> Findings)
{
    public long Size => Findings.Sum(f => f.Size);
    public string Header => $"{Risk.Title} · {Findings.Count} item{(Findings.Count == 1 ? "" : "s")} · {Sizes.Format(Size)}";

    public static IReadOnlyList<FindingGroup> Of(IEnumerable<Finding> findings) =>
        findings.GroupBy(f => f.RiskInfo)
            .OrderBy(g => g.Key.Order)
            .Select(g => new FindingGroup(g.Key, g.OrderByDescending(f => f.Size).ToList()))
            .ToList();
}
