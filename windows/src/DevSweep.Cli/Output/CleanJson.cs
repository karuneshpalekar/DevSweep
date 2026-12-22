using DevSweep.Core.Cleaning;
using DevSweep.Core.Review;

namespace DevSweep.Cli.Output;

/// <summary><c>devsweep clean --json</c>: each item as Review planned it (with the parts chosen), and what happened when confirmed.</summary>
internal sealed record CleanJson(bool Confirmed, IReadOnlyList<CleanItemJson> Items, IReadOnlyList<CleanOutcomeJson> Outcomes)
{
    public static CleanJson From(ReviewPlan review, IReadOnlyList<ActionOutcome> outcomes, bool confirmed)
    {
        ArgumentNullException.ThrowIfNull(review);
        ArgumentNullException.ThrowIfNull(outcomes);
        return new CleanJson(
            confirmed,
            [.. review.Items.Select(i => new CleanItemJson(
                i.Finding.Id,
                i.Finding.Title,
                i.Action.Kind,
                i.Outcome,
                i.Skipped,
                i.Summary,
                i.Bytes,
                [.. i.Finding.Parts.Select(p => new CleanPartJson(p.Title, p.Path, p.Size, i.SelectedParts is null || i.SelectedParts.Contains(p.Path, StringComparer.OrdinalIgnoreCase)))],
                i.Commands,
                i.Blockers))],
            [.. outcomes.Select(o => new CleanOutcomeJson(o.Finding.Id, o.Succeeded, o.Message, o.Freed, o.HistoryId))]);
    }
}

/// <summary>One planned item.</summary>
internal sealed record CleanItemJson(
    string Id, string Title, CleanActionKind Action, ReviewOutcome Outcome, bool Skipped, string Summary, long Bytes,
    IReadOnlyList<CleanPartJson> Parts, IReadOnlyList<string> Commands, IReadOnlyList<string> Blockers);

/// <summary>One part and whether it is cleaned.</summary>
internal sealed record CleanPartJson(string Name, string Path, long Size, bool Chosen);

/// <summary>What the cleaner did with one item.</summary>
internal sealed record CleanOutcomeJson(string Id, bool Succeeded, string Message, long Freed, Guid? HistoryId);
