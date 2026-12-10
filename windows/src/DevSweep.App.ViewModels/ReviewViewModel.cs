using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevSweep.App.ViewModels.Services;
using DevSweep.App.ViewModels.Text;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Review;

namespace DevSweep.App.ViewModels;

public enum ReviewStage
{
    Closed,

    /// <summary>Measuring every selected item exactly (streams on).</summary>
    Measuring,

    /// <summary>Showing what will happen.</summary>
    Ready,

    Cleaning,

    /// <summary>Showing outcomes.</summary>
    Done,
}

/// <summary>One part in Review's picker (a project).</summary>
public sealed record PartOption(FindingPart Part, bool IsSelected)
{
    public string Title => Part.Title;

    public string Subtitle => Part.Subtitle;

    public string SizeText => SizeLabels.Size(Part.Size);
}

/// <summary>The ticks for one item's parts, with Select all and Select none.</summary>
public sealed record PartPicker(Finding Finding, IReadOnlyList<PartOption> Options, bool IsExpanded)
{
    public int Chosen => Options.Count(o => o.IsSelected);

    public string Kind => Options.Count > 0 ? Options[0].Part.Kind : "parts";

    /// <summary>"All 4 projects selected", "2 of 4 projects selected", "No projects selected, so nothing here is cleaned".</summary>
    public string Label => PartLabels.Picker(Chosen, Options.Count, Kind);

    public bool NothingChosen => Chosen == 0;

    public bool AllChosen => Chosen == Options.Count;
}

/// <summary>One item in a Review group.</summary>
public sealed record ReviewRow(ReviewItem Item)
{
    public string Title => Item.Finding.Title;

    /// <summary>The ticks for its parts, or null when it is cleaned whole.</summary>
    public PartPicker? Parts { get; init; }

    /// <summary>The size of what is cleaned: follows the ticked parts.</summary>
    public string SizeText => Item.Finding.Parts.Count > 0 ? SizeLabels.Size(Item.Bytes) : SizeLabels.Size(Item.Finding);

    public IReadOnlyList<SizeBadge> Badges => SizeLabels.Badges(Item.Finding);

    public string SizeTooltip => SizeLabels.Tooltip(Item.Finding);

    public string Summary => Item.Summary;

    public IReadOnlyList<string> Blockers => Item.Blockers;

    public IReadOnlyList<string> Notes => Item.Notes;

    /// <summary>The apps that must close first (the rule's process names that the planner found running), for the "Quit" buttons.</summary>
    public IReadOnlyList<string> QuitApps => Item.Blockers.Count == 0 ? []
        : [.. Item.Finding.Blockers.Select(ProcessQuitter.Bare).Where(n => Item.Blockers.Any(b => b.Contains(n, StringComparison.OrdinalIgnoreCase))).Distinct(StringComparer.OrdinalIgnoreCase)];

    public string? Command => Item.Outcome is ReviewOutcome.RunCommand or ReviewOutcome.Manual && Item.Commands.Count > 0 ? "Runs " + Item.Commands[0] : null;
}

/// <summary>Items that will have the same fate.</summary>
public sealed record ReviewGroup(ReviewOutcome Outcome, IReadOnlyList<ReviewRow> Rows)
{
    public string Title => Outcome switch
    {
        ReviewOutcome.RecycleBin => "Moved to the Recycle Bin",
        ReviewOutcome.Quarantine => "Moved to DevSweep's quarantine",
        ReviewOutcome.DeleteForGood => "Deleted right away",
        ReviewOutcome.RunCommand => "Cleaned by the tool's own command",
        ReviewOutcome.Manual => "You run these yourself",
        _ => "Can't be cleaned right now",
    };

    public string Note => Outcome switch
    {
        ReviewOutcome.RecycleBin => "You can restore these from History until you empty the Recycle Bin.",
        ReviewOutcome.Quarantine => "The Recycle Bin wouldn't keep these (too big for its limit, turned off, or a path too long for it), so they move to a quarantine folder on the same drive. Restore them from History; they take space until you empty the quarantine.",
        ReviewOutcome.DeleteForGood => "These rebuild on their own, so there's nothing to restore. This can't be undone.",
        ReviewOutcome.RunCommand => "DevSweep runs the command below and keeps its output in History. This can't be undone.",
        ReviewOutcome.Manual => "DevSweep doesn't change anything here. Copy the commands and run them in a terminal; Windows asks for an administrator (UAC) only if a command needs one.",
        _ => "Nothing is changed for these. Fix what's listed and review again.",
    };

    public Tone Tone => Outcome switch
    {
        ReviewOutcome.DeleteForGood or ReviewOutcome.RunCommand => Tone.Caution,
        ReviewOutcome.Blocked => Tone.Critical,
        ReviewOutcome.Manual => Tone.Neutral,
        _ => Tone.Good,
    };

    public string SizeText => SizeLabels.Size(Rows.Sum(r => r.Item.Bytes));
}

/// <summary>What happened to one item.</summary>
public sealed record OutcomeRow(ActionOutcome Outcome)
{
    public string Title => Outcome.Finding.Title;

    public bool Succeeded => Outcome.Succeeded;

    public string Message => Outcome.Message;

    public string FreedText => SizeLabels.Size(Outcome.Freed);

    public string Reconciliation => ReconciliationText.Describe(Outcome);
}

/// <summary>
/// The Review sheet: re-measures every selected item exactly, asks Core what will actually
/// happen to each (Recycle Bin, quarantine, delete, command, manual, or blocked and why),
/// shows the exact operations, then runs the cleaner and shows outcomes with freed-space
/// reconciliation.
/// </summary>
public sealed partial class ReviewViewModel(IDevSweepBackend backend, PartChoices? parts = null) : ObservableObject, IDisposable
{
    private readonly PartChoices _parts = parts ?? new PartChoices();
    private readonly HashSet<string> _collapsed = new(StringComparer.Ordinal);
    private CancellationTokenSource? _cancel;
    private ReviewPlan? _plan;
    private IReadOnlyList<PlannedAction> _selection = [];
    private List<PlannedAction> _measured = [];

    [ObservableProperty]
    public partial ReviewStage Stage { get; set; }

    [ObservableProperty]
    public partial string Status { get; set; } = string.Empty;

    [ObservableProperty]
    public partial double Progress { get; set; }

    public ObservableCollection<ReviewGroup> Groups { get; } = [];

    public ObservableCollection<OutcomeRow> Outcomes { get; } = [];

    [ObservableProperty]
    public partial string Heading { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string Subheading { get; set; } = string.Empty;

    /// <summary>"Some of these can't be undone…", or null.</summary>
    [ObservableProperty]
    public partial string? Warning { get; set; }

    [ObservableProperty]
    public partial string Footer { get; set; } = "Every change is logged in History.";

    [ObservableProperty]
    public partial bool FooterIsWarning { get; set; }

    [ObservableProperty]
    public partial string CommandsText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CleanLabel { get; set; } = "Clean";

    /// <summary>While cleaning: the titles of the items being cleaned, in order.</summary>
    public IReadOnlyList<string> RunTitles { get; private set; } = [];

    /// <summary>While cleaning: how many of <see cref="RunTitles"/> are finished (the next one is the one in progress).</summary>
    public int CleanedCount { get; private set; }

    /// <summary>Raised after cleaning with the ids of findings that are gone.</summary>
    public event EventHandler<IReadOnlyCollection<string>>? Cleaned;

    public bool IsOpen => Stage != ReviewStage.Closed;

    /// <summary>What Clean would hand to the cleaner now (only the ticked parts of each item).</summary>
    public IReadOnlyList<PlannedAction> Runnable => _plan?.Runnable ?? [];

    partial void OnStageChanged(ReviewStage value)
    {
        OnPropertyChanged(nameof(IsOpen));
        CleanCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Opens Review for the selected items: exact re-measure first, then the plan.</summary>
    public async Task OpenAsync(IReadOnlyList<PlannedAction> selection)
    {
        ArgumentNullException.ThrowIfNull(selection);
        _selection = selection;
        _cancel?.Cancel();
        _cancel?.Dispose();
        _cancel = new CancellationTokenSource();
        CancellationToken token = _cancel.Token;
        Groups.Clear();
        Outcomes.Clear();
        Warning = null;
        CommandsText = string.Empty;
        Stage = ReviewStage.Measuring;
        Heading = $"Review {Words.Items(selection.Count)}";
        Subheading = "Measuring each item exactly before anything changes…";
        try
        {
            var measured = new List<PlannedAction>(selection.Count);
            for (int i = 0; i < selection.Count; i++)
            {
                PlannedAction item = selection[i];
                Status = $"Measuring exactly · {i + 1} of {selection.Count} · {item.Finding.Title}";
                Progress = (double)i / Math.Max(1, selection.Count);
                Finding exact = await backend.RemeasureAsync(item.Finding, token);
                measured.Add(WithChoices(item with { Finding = exact }));
            }

            _measured = measured;
            Status = "Checking what will happen to each item…";
            Progress = 1;
            ReviewPlan plan = await backend.PrepareAsync(measured, token);
            ShowPlan(plan);
        }
        catch (OperationCanceledException)
        {
            Stage = ReviewStage.Closed;
        }
    }

    /// <summary>The parts ticked for an item, from the shared choices (a selection passed in is applied to them first).</summary>
    private PlannedAction WithChoices(PlannedAction item)
    {
        if (item.Finding.Parts.Count == 0)
        {
            return item;
        }

        if (item.SelectedParts is { } given)
        {
            foreach (FindingPart part in item.Finding.Parts)
            {
                bool included = given.Contains(part.Path, StringComparer.OrdinalIgnoreCase);
                if (_parts.IsIncluded(part) != included)
                {
                    _parts.Set(part, included);
                }
            }
        }

        return item with { SelectedParts = _parts.Selected(item.Finding) };
    }

    /// <summary>Ticks or unticks one part of an item, then works out again what happens to that item.</summary>
    public Task SetPartAsync(string findingId, string path, bool included)
    {
        if (_measured.Find(p => p.Finding.Id == findingId)?.Finding.Parts.FirstOrDefault(p => string.Equals(p.Path, path, StringComparison.OrdinalIgnoreCase)) is not { } part)
        {
            return Task.CompletedTask;
        }

        _parts.Set(part, included);
        return ReplanAsync(findingId);
    }

    /// <summary>Select all or Select none for an item's parts.</summary>
    public Task SetAllPartsAsync(string findingId, bool included)
    {
        if (_measured.Find(p => p.Finding.Id == findingId) is not { } item)
        {
            return Task.CompletedTask;
        }

        _parts.SetAll(item.Finding, included);
        return ReplanAsync(findingId);
    }

    /// <summary>Remembers whether an item's part list is open (it stays so when the sheet redraws).</summary>
    public void SetPartsExpanded(string findingId, bool expanded)
    {
        if (expanded)
        {
            _collapsed.Remove(findingId);
        }
        else
        {
            _collapsed.Add(findingId);
        }
    }

    private async Task ReplanAsync(string findingId)
    {
        int index = _measured.FindIndex(p => p.Finding.Id == findingId);
        if (index < 0 || Stage != ReviewStage.Ready || _plan is null)
        {
            return;
        }

        PlannedAction updated = _measured[index] with { SelectedParts = _parts.Selected(_measured[index].Finding) };
        _measured[index] = updated;
        ReviewPlan again = await backend.PrepareAsync([updated], _cancel?.Token ?? CancellationToken.None);
        if (!ReferenceEquals(_measured.ElementAtOrDefault(index), updated) || Stage != ReviewStage.Ready || _plan is null || again.Items.Count != 1)
        {
            return; // Changed again meanwhile, or Review moved on.
        }

        ShowPlan(new ReviewPlan([.. _plan.Items.Select(i => i.Finding.Id == findingId ? again.Items[0] : i)]));
    }

    private PartPicker? Picker(ReviewItem item)
        => item.Finding.Parts.Count == 0 ? null
            : new PartPicker(item.Finding, [.. item.Finding.Parts.Select(p => new PartOption(p, _parts.IsIncluded(p)))], !_collapsed.Contains(item.Finding.Id));

    /// <summary>Measures and plans the same items again (after an app was closed), so the blockers are checked afresh.</summary>
    public Task RecheckAsync() => OpenAsync([.. _selection.Select(s => s with { SelectedParts = null })]); // The parts as ticked now.

    /// <summary>Shows a prepared plan (tests and screenshots call this directly).</summary>
    public void ShowPlan(ReviewPlan plan)
    {
        ArgumentNullException.ThrowIfNull(plan);
        _plan = plan;
        Groups.Clear();
        ReviewOutcome[] order = [ReviewOutcome.Blocked, ReviewOutcome.DeleteForGood, ReviewOutcome.RunCommand, ReviewOutcome.RecycleBin, ReviewOutcome.Quarantine, ReviewOutcome.Manual];
        foreach (ReviewOutcome outcome in order)
        {
            IReadOnlyList<ReviewItem> items = plan.In(outcome);
            if (items.Count > 0)
            {
                Groups.Add(new ReviewGroup(outcome, [.. items.Select(i => new ReviewRow(i) { Parts = Picker(i) })]));
            }
        }

        IReadOnlyList<PlannedAction> runnable = plan.Runnable;
        long freedNow = plan.Items.Where(i => i.Outcome == ReviewOutcome.DeleteForGood && !i.Skipped).Sum(i => i.FreeableBytes);
        long moved = plan.Items.Where(i => i.CanBeUndone && !i.Skipped).Sum(i => i.Bytes);
        long commands = plan.Items.Where(i => i.Outcome == ReviewOutcome.RunCommand).Sum(i => i.Bytes);
        Heading = $"Review {Words.Items(plan.Items.Count)}";
        var parts = new List<string>();
        if (freedNow > 0)
        {
            parts.Add($"{SizeLabels.Size(freedNow)} is freed right away");
        }

        if (commands > 0)
        {
            parts.Add($"about {SizeLabels.Size(commands)} by the tools' own commands");
        }

        if (moved > 0)
        {
            parts.Add($"{SizeLabels.Size(moved)} moves where you can restore it (space comes free when you empty it)");
        }

        Subheading = (parts.Count == 0 ? "Nothing here can be cleaned automatically." : string.Join("; ", parts) + ".")
            + " Sizes were measured exactly just now. Here's exactly what happens to each item.";
        Warning = plan.HasPermanentChanges
            ? "Some of these can't be undone: items deleted right away and changes made by commands are not kept anywhere."
            : null;
        CommandsText = string.Join(Environment.NewLine, plan.Items.SelectMany(i => i.Commands.Select(c => i.Outcome == ReviewOutcome.Manual ? "(you run) " + c : c)));
        List<string> blockers = [.. plan.Items.SelectMany(i => i.Blockers).Distinct(StringComparer.Ordinal)];
        FooterIsWarning = blockers.Count > 0;
        Footer = blockers.Count > 0 ? string.Join(" ", blockers) + " Then review again to clean everything." : "Every change is logged in History.";
        CleanLabel = runnable.Count == 0 ? "Nothing to clean" : $"Clean {Words.Items(runnable.Count)}";
        Stage = ReviewStage.Ready;
        Status = string.Empty;
    }

    private bool CanClean() => Stage == ReviewStage.Ready && _plan is { Runnable.Count: > 0 };

    [RelayCommand(CanExecute = nameof(CanClean))]
    public async Task CleanAsync()
    {
        if (_plan is null)
        {
            return;
        }

        IReadOnlyList<PlannedAction> runnable = _plan.Runnable;
        RunTitles = [.. runnable.Select(r => r.Finding.Title)];
        CleanedCount = 0;
        Status = $"Cleaning {Words.Items(runnable.Count)}…";
        Progress = 0;
        Stage = ReviewStage.Cleaning;
        int done = 0;
        var progress = new Progress<string>(title =>
        {
            done++;
            CleanedCount = done;
            Status = $"Cleaning {done} of {runnable.Count} · {title}";
            Progress = (double)done / Math.Max(1, runnable.Count);
        });
        IReadOnlyList<ActionOutcome> outcomes = await backend.CleanAsync(runnable, progress, CancellationToken.None);
        ShowOutcomes(outcomes);
    }

    public void ShowOutcomes(IReadOnlyList<ActionOutcome> outcomes)
    {
        ArgumentNullException.ThrowIfNull(outcomes);
        Outcomes.Clear();
        foreach (ActionOutcome outcome in outcomes)
        {
            Outcomes.Add(new OutcomeRow(outcome));
        }

        long freed = outcomes.Sum(o => o.Freed);
        int failed = outcomes.Count(o => !o.Succeeded);
        long volumeFreed = outcomes.Where(o => o.Reconciliation is not null).Sum(o => Math.Max(0, o.Reconciliation!.FreedBytes));
        Heading = $"Removed {SizeLabels.Size(freed)}";
        Subheading = (failed == 0 ? "Everything went as planned." : $"{Words.Items(failed)} couldn't be cleaned.")
            + $" The drive reports {SizeLabels.Size(volumeFreed)} actually freed; anything in the Recycle Bin or quarantine frees space when you empty it.";
        Stage = ReviewStage.Done;
        Cleaned?.Invoke(this, outcomes.Where(o => o.Succeeded).Select(o => o.Finding.Id).ToHashSet(StringComparer.Ordinal));
    }

    public void Dispose() => _cancel?.Dispose();

    [RelayCommand]
    public void Close()
    {
        _cancel?.Cancel();
        Stage = ReviewStage.Closed;
    }
}
