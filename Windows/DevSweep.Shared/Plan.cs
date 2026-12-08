using System.Text.Json;
using System.Text.Json.Nodes;

namespace DevSweep;

/// <summary>
/// What the user ticked in Review: each finding with the action they chose and
/// the pieces they left out. Serialised for <c>devsweep apply-plan</c>.
/// </summary>
public sealed class Plan
{
    public sealed record Item(Finding Finding, CleanAction Action, IReadOnlyCollection<string> ExcludedParts);

    public List<Item> Items { get; } = new();

    public void Add(Finding finding, CleanAction? action = null, IEnumerable<string>? excludedParts = null)
    {
        var chosen = action ?? finding.DefaultAction ?? throw new ArgumentException($"{finding.Id} has no action");
        if (!finding.Actions.Any(a => a.Kind == chosen.Kind && SameCommand(a, chosen)))
            throw new ArgumentException($"{chosen.Kind} isn't offered for {finding.Id}");
        Items.Add(new Item(finding, chosen, (excludedParts ?? Array.Empty<string>()).ToArray()));
    }

    /// <summary>Space this plan frees, leaving out unticked pieces.</summary>
    public long Size => Items.Sum(i => i.Finding.Parts is { Count: > 0 } parts
        ? parts.Where(p => !i.ExcludedParts.Contains(p.Path)).Sum(p => p.Size)
        : i.Finding.Size);

    /// <summary>Programs that must quit first, across the plan.</summary>
    public IReadOnlyList<string> BlockingApps =>
        Items.SelectMany(i => i.Finding.BlockingApps).Distinct().OrderBy(a => a).ToList();

    /// <summary>
    /// The JSON devsweep.exe reads. Each finding goes back exactly as it came,
    /// so nothing the user reviewed can change on the way.
    /// </summary>
    public string ToJson()
    {
        var array = new JsonArray();
        foreach (var item in Items)
        {
            var finding = item.Finding.Raw.ValueKind == JsonValueKind.Object
                ? JsonNode.Parse(item.Finding.Raw.GetRawText())
                : JsonSerializer.SerializeToNode(item.Finding);
            array.Add(new JsonObject
            {
                ["finding"] = finding,
                ["action"] = JsonSerializer.SerializeToNode(item.Action, JsonOptions.Write),
                ["excludedParts"] = new JsonArray(item.ExcludedParts.Select(p => (JsonNode?)JsonValue.Create(p)).ToArray()),
            });
        }
        return array.ToJsonString();
    }

    static bool SameCommand(CleanAction a, CleanAction b) =>
        (a.Command ?? new()).SequenceEqual(b.Command ?? new());
}

static class JsonOptions
{
    public static readonly JsonSerializerOptions Read = new() { PropertyNameCaseInsensitive = false };
    public static readonly JsonSerializerOptions Write = new()
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
    };
}
