using DevSweep.Core.Cleaning;

namespace DevSweep.Core.Scanning;

/// <summary>Gives a finding's parts their measured sizes and drops parts whose path is no longer one of the finding's.</summary>
public static class FindingParts
{
    /// <param name="parts">The parts, one per path.</param>
    /// <param name="paths">The finding's paths after claiming and measuring.</param>
    /// <param name="pathBytes">The size of each of <paramref name="paths"/>, in order (empty when not measured).</param>
    /// <param name="kind">What the parts are called; null keeps each part's own.</param>
    public static IReadOnlyList<FindingPart> Measured(IReadOnlyList<FindingPart> parts, IReadOnlyList<string> paths, IReadOnlyList<long> pathBytes, string? kind = null)
    {
        ArgumentNullException.ThrowIfNull(parts);
        ArgumentNullException.ThrowIfNull(paths);
        ArgumentNullException.ThrowIfNull(pathBytes);
        if (parts.Count == 0)
        {
            return [];
        }

        var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < paths.Count; i++)
        {
            index.TryAdd(PathClaims.Normalize(paths[i]), i);
        }

        var measured = new List<FindingPart>(parts.Count);
        foreach (FindingPart part in parts)
        {
            if (!index.TryGetValue(PathClaims.Normalize(part.Path), out int i))
            {
                continue; // Claimed by an earlier rule, or gone before it was measured.
            }

            measured.Add(part with
            {
                Path = paths[i],
                Size = i < pathBytes.Count ? pathBytes[i] : part.Size,
                Kind = kind ?? part.Kind,
            });
        }

        return measured;
    }
}
