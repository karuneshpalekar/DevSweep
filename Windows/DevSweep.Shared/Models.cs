using System.Text.Json;
using System.Text.Json.Serialization;

namespace DevSweep;

/// <summary>
/// One thing DevSweep found, as devsweep.exe prints it. The raw JSON is kept
/// and sent back unchanged when cleaning, so the core sees exactly what the
/// user reviewed.
/// </summary>
public sealed class Finding
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("ruleID")] public string RuleId { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("subtitle")] public string Subtitle { get; set; } = "";
    [JsonPropertyName("category")] public string Category { get; set; } = "";
    [JsonPropertyName("risk")] public string Risk { get; set; } = "";
    [JsonPropertyName("paths")] public List<string> Paths { get; set; } = new();
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("sizeIsLowerBound")] public bool? SizeIsLowerBound { get; set; }
    [JsonPropertyName("explanation")] public Explanation Explanation { get; set; } = new();
    [JsonPropertyName("checks")] public List<Check> Checks { get; set; } = new();
    [JsonPropertyName("actions")] public List<CleanAction> Actions { get; set; } = new();
    [JsonPropertyName("blockingApps")] public List<string> BlockingApps { get; set; } = new();
    [JsonPropertyName("parts")] public List<FindingPart>? Parts { get; set; }

    [JsonIgnore] public JsonElement Raw { get; set; }

    [JsonIgnore] public RiskInfo RiskInfo => RiskInfo.Of(Risk);
    [JsonIgnore] public string SizeText => (SizeIsLowerBound == true ? "at least " : "") + Sizes.Format(Size);
    [JsonIgnore] public CleanAction? DefaultAction => Actions.FirstOrDefault();
}

public sealed class Explanation
{
    [JsonPropertyName("what")] public string What { get; set; } = "";
    [JsonPropertyName("why")] public string Why { get; set; } = "";
    [JsonPropertyName("ifDeleted")] public string IfDeleted { get; set; } = "";
    [JsonPropertyName("wontLose")] public string? WontLose { get; set; }
    [JsonPropertyName("before")] public string? Before { get; set; }
    [JsonPropertyName("undo")] public string? Undo { get; set; }
    [JsonPropertyName("better")] public string? Better { get; set; }
}

public sealed class Check
{
    [JsonPropertyName("status")] public string Status { get; set; } = "passed";
    [JsonPropertyName("text")] public string Text { get; set; } = "";
    [JsonIgnore] public bool IsWarning => Status == "warning";
}

public sealed class CleanAction
{
    [JsonPropertyName("kind")] public string Kind { get; set; } = "";
    [JsonPropertyName("label")] public string? Label { get; set; }
    [JsonPropertyName("command")] public List<string>? Command { get; set; }
    [JsonPropertyName("detail")] public string? Detail { get; set; }

    /// <summary>Same wording as the Mac app, with Windows names for the bin.</summary>
    [JsonIgnore]
    public string DisplayLabel => Label ?? Kind switch
    {
        "delete" => "Delete",
        "trash" => "Move to Recycle Bin",
        "command" => $"Run {Command?.FirstOrDefault() ?? "command"}",
        _ => "Show commands",
    };

    [JsonIgnore]
    public string DisplayDetail => Detail ?? Kind switch
    {
        "delete" => "Removed right away. It rebuilds when needed.",
        "trash" => "Restorable from History while it's in the Recycle Bin.",
        "command" => $"Runs {string.Join(' ', Command ?? new())}.",
        _ => "DevSweep shows the commands; you run them.",
    };
}

public sealed class FindingPart
{
    [JsonPropertyName("path")] public string Path { get; set; } = "";
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("subtitle")] public string Subtitle { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("kind")] public string Kind { get; set; } = "parts";
    [JsonPropertyName("selectedByDefault")] public bool SelectedByDefault { get; set; } = true;
}

/// <summary>What <c>devsweep scan --json-full</c> prints.</summary>
public sealed class ScanResult
{
    [JsonPropertyName("findings")] public List<Finding> Findings { get; set; } = new();
    [JsonPropertyName("totalSize")] public long TotalSize { get; set; }
    [JsonPropertyName("diskFree")] public long? DiskFree { get; set; }
    [JsonPropertyName("diskTotal")] public long? DiskTotal { get; set; }
    [JsonPropertyName("summary")] public string? Summary { get; set; }
    [JsonPropertyName("blockedFolders")] public List<string> BlockedFolders { get; set; } = new();
    [JsonPropertyName("ruleErrors")] public List<string> RuleErrors { get; set; } = new();
    [JsonPropertyName("platform")] public string Platform { get; set; } = "";
}

public sealed class HistoryEntry
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("date")] public DateTimeOffset Date { get; set; }
    [JsonPropertyName("title")] public string Title { get; set; } = "";
    [JsonPropertyName("actionKind")] public string ActionKind { get; set; } = "";
    [JsonPropertyName("actionLabel")] public string ActionLabel { get; set; } = "";
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("items")] public List<MovedItem> Items { get; set; } = new();
    [JsonPropertyName("note")] public string? Note { get; set; }
    [JsonPropertyName("restoredAt")] public DateTimeOffset? RestoredAt { get; set; }

    [JsonIgnore] public bool CanRestore => RestoredAt == null && Items.Any(i => i.Trashed != null);
    [JsonIgnore] public string SizeText => Sizes.Format(Size);
}

public sealed class MovedItem
{
    [JsonPropertyName("original")] public string Original { get; set; } = "";
    [JsonPropertyName("trashed")] public string? Trashed { get; set; }
}

/// <summary>One line of <c>devsweep apply-plan</c>'s answer.</summary>
public sealed class Outcome
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("succeeded")] public bool Succeeded { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; } = "";
    [JsonPropertyName("freed")] public long Freed { get; set; }
}
