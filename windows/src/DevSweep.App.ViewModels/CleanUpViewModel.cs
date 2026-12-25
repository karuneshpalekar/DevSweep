using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DevSweep.App.ViewModels.Settings;
using DevSweep.App.ViewModels.Text;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Scanning;

namespace DevSweep.App.ViewModels;

/// <summary>One row in Clean up, and everything the ⓘ inspector shows about it.</summary>
public sealed partial class FindingViewModel : ObservableObject
{
    public FindingViewModel(Finding finding, string? profile)
    {
        ArgumentNullException.ThrowIfNull(finding);
        Finding = finding;
        Profile = profile;
        Kind = CleanupKinds.Of(finding);
        ChosenAction = finding.Actions.Count > 0 ? finding.Actions[0] : new CleanAction(CleanActionKind.Manual);
    }

    public Finding Finding { get; }

    public string? Profile { get; }

    public string Id => Finding.Id;

    public string Title => Finding.Title;

    public string Subtitle => Finding.Subtitle.Length > 0 ? Finding.Subtitle : Finding.Paths.Count > 0 ? Words.Path(Finding.Paths[0], Profile) : string.Empty;

    public CleanupKind Kind { get; }

    public string SizeText => SizeLabels.Size(Finding);

    public IReadOnlyList<SizeBadge> Badges => SizeLabels.Badges(Finding);

    public string SizeTooltip => SizeLabels.Tooltip(Finding);

    public string RiskTitle => RiskLabels.Title(Finding.Risk);

    public string RiskSummary => RiskLabels.Summary(Finding.Risk);

    public Tone RiskTone => RiskLabels.Tone(Finding.Risk);

    /// <summary>Manual-only items (admin commands) can't be selected; the inspector shows their commands.</summary>
    public bool CanSelect => Finding.Actions.Any(a => a.Kind != CleanActionKind.Manual);

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    [ObservableProperty]
    public partial CleanAction ChosenAction { get; set; }

    public IReadOnlyList<CleanAction> Actions => Finding.Actions;

    /// <summary>The pieces the user chooses between in Review (one per project), or empty.</summary>
    public IReadOnlyList<FindingPart> Parts => Finding.Parts;

    /// <summary>"4 projects": the heading over the parts in the inspector.</summary>
    public string PartsHeading => PartLabels.Count(Finding.Parts);

    /// <summary>"All are selected. Untick any you want to keep in Review." or "None is selected…".</summary>
    public string PartsNote => PartLabels.Defaults(Finding.Parts);

    public string What => Finding.Explanation?.What ?? string.Empty;

    public string Why => Finding.Explanation?.Why ?? string.Empty;

    public string IfDeleted => Finding.Explanation?.IfDeleted ?? string.Empty;

    public string? WontLose => Finding.Explanation?.WontLose;

    public string? Before => Finding.Explanation?.Before;

    public string? Undo => Finding.Explanation?.Undo;

    public string? Better => Finding.Explanation?.Better;

    public IReadOnlyList<Check> Checks => Finding.Checks;

    public IReadOnlyList<string> BlockingApps => Finding.BlockingApps;

    public IReadOnlyList<string> Locations => [.. Finding.Paths.Select((p, i) =>
        Finding.PathSizes.Count == Finding.Paths.Count ? $"{Words.Path(p, Profile)}  ·  {SizeLabels.Size(Finding.PathSizes[i])}" : Words.Path(p, Profile))];

    /// <summary>The command lines of a manual action, for the inspector's copy box.</summary>
    public string? ManualCommand => ChosenAction.Kind == CleanActionKind.Manual && ChosenAction.Command is { Count: > 0 } c
        ? Core.Review.CommandLineText.Join(c) : null;

    public static string Detail(CleanAction action)
    {
        ArgumentNullException.ThrowIfNull(action);
        return action.Detail ?? action.Kind switch
        {
            CleanActionKind.Delete => "Removed for good right away. It rebuilds on its own.",
            CleanActionKind.Trash => "Goes to the Recycle Bin (or DevSweep's quarantine when the bin wouldn't keep it). Restore it from History.",
            CleanActionKind.Command => "Runs the tool's own command. Its output is kept in History.",
            _ => "Shows the commands. You run them; DevSweep doesn't change anything.",
        };
    }

    partial void OnChosenActionChanged(CleanAction value) => OnPropertyChanged(nameof(ManualCommand));
}

/// <summary>Findings of one risk, as one section of the list.</summary>
public sealed record RiskGroup(Risk Risk, IReadOnlyList<FindingViewModel> Items)
{
    public string Title => RiskLabels.Title(Risk);

    public string Summary => RiskLabels.Summary(Risk);

    public Tone Tone => RiskLabels.Tone(Risk);

    public string Detail => $"{Words.Items(Items.Count)} · {SizeLabels.Size(Items.Sum(i => i.Finding.Size))}";

    public bool CanSelectAll => Risk != Risk.NeedsAdmin && Items.Any(i => i.CanSelect);
}

/// <summary>One item on the saved ignore list, in words (Clean up, Ignored; the undo notice).</summary>
/// <param name="Id">The finding's id, such as <c>npm-cache:C:\Users\alex\AppData\Local\npm-cache</c>.</param>
/// <param name="Title">The name it had when it was ignored.</param>
/// <param name="Detail">Where it is: its path, or what kind of item it is.</param>
/// <param name="InLastScan">The last scan found it, so Stop ignoring shows it again at once.</param>
public sealed record IgnoredRow(string Id, string Title, string Detail, bool InLastScan);

/// <summary>A filter chip.</summary>
public sealed record KindFilter(CleanupKind? Kind, string Title, string Detail);

/// <summary>Clean up: filter by kind, grouped by risk, selection, the ⓘ inspector and Review.</summary>
public sealed partial class CleanUpViewModel : ObservableObject
{
    private readonly ScanViewModel _scan;
    private readonly AppSettingsStore _settings;
    private readonly string? _profile;
    private List<FindingViewModel> _all = [];
    private HashSet<string> _ignored;

    public CleanUpViewModel(ScanViewModel scan, AppSettingsStore settings, string? profile, PartChoices? parts = null)
    {
        ArgumentNullException.ThrowIfNull(scan);
        ArgumentNullException.ThrowIfNull(settings);
        _scan = scan;
        _settings = settings;
        _profile = profile;
        Parts = parts ?? new PartChoices();
        Parts.Changed += (_, _) => UpdateSelection();
        _ignored = IgnoredIdsNow();
        scan.IgnoredIds = () => _ignored;
        settings.Changed += (_, _) => OnIgnoredChanged();
        scan.Shown += (_, _) =>
        {
            // A new scan: the undo and the note were about the old list.
            JustIgnored = null;
            IgnoredNote = null;
            OnPropertyChanged(nameof(IgnoredItems));
        };
        scan.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScanViewModel.Findings))
            {
                Reload();
                OnPropertyChanged(nameof(IgnoredItems));
            }
            else
            {
                OnPropertyChanged(nameof(Subtitle));
            }
        };
        Reload();
    }

    public ScanViewModel Scan => _scan;

    /// <summary>Which parts of each item are ticked (shared with Review).</summary>
    public PartChoices Parts { get; }

    public ObservableCollection<RiskGroup> Groups { get; } = [];

    public ObservableCollection<KindFilter> Filters { get; } = [];

    [ObservableProperty]
    public partial CleanupKind? SelectedKind { get; set; }

    [ObservableProperty]
    public partial string Search { get; set; } = string.Empty;

    [ObservableProperty]
    public partial FindingViewModel? Inspected { get; set; }

    [ObservableProperty]
    public partial string SelectionText { get; set; } = "Select items to clean. Nothing changes until you review and confirm.";

    [ObservableProperty]
    public partial int SelectedCount { get; set; }

    /// <summary>The item ignored a moment ago, offered back with Undo (null when there is nothing to undo).</summary>
    [ObservableProperty]
    public partial IgnoredRow? JustIgnored { get; set; }

    /// <summary>Clean up shows what's left out of scans (the sidebar's Ignored row) instead of what was found.</summary>
    [ObservableProperty]
    public partial bool ShowingIgnored { get; set; }

    /// <summary>What the last Stop ignoring did: "npm cache is back in Clean up." or "… will show after the next scan."</summary>
    [ObservableProperty]
    public partial string? IgnoredNote { get; set; }

    /// <summary>How many items are on the saved ignore list (known before any scan).</summary>
    public int IgnoredCount => _ignored.Count;

    /// <summary>"3 ignored": the link in Clean up's command bar.</summary>
    public string IgnoredLinkText => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{IgnoredCount} ignored");

    /// <summary>Everything on the saved ignore list, by name.</summary>
    public IReadOnlyList<IgnoredRow> IgnoredItems => [.. _settings.Current.Ignored
        .DistinctBy(i => i.Id, StringComparer.Ordinal)
        .Select(Row)
        .OrderBy(r => r.Title, StringComparer.CurrentCultureIgnoreCase)
        .ThenBy(r => r.Id, StringComparer.Ordinal)];

    /// <summary>Asks the shell to open Review with these items.</summary>
    public event EventHandler<IReadOnlyList<PlannedAction>>? ReviewRequested;

    public IReadOnlyList<FindingViewModel> All => _all;

    public string Subtitle
    {
        get
        {
            if (ShowingIgnored)
            {
                return (IgnoredCount == 0 ? "Nothing ignored" : $"{Words.Items(IgnoredCount)} ignored") + (_scan.IsScanning ? " · scanning again" : string.Empty);
            }

            if (!_scan.HasScanned)
            {
                return _scan.IsScanning ? "Scanning · " + _scan.Status : "Not scanned yet";
            }

            // The Mac: the results stay on screen while a new scan runs, and the subtitle says so.
            if (_all.Count == 0)
            {
                return _scan.IsScanning ? "Scanning again…" : "Nothing to clean";
            }

            return $"{Words.Items(_all.Count)} · {SizeLabels.Size(_scan.TotalBytes)} can be cleaned" + (_scan.IsScanning ? " · scanning again" : string.Empty);
        }
    }

    public IReadOnlyList<FindingViewModel> Selected => [.. _all.Where(f => f.IsSelected)];

    partial void OnSelectedKindChanged(CleanupKind? value) => Regroup();

    partial void OnShowingIgnoredChanged(bool value)
    {
        if (value)
        {
            Inspected = null;
            JustIgnored = null;
        }
        else
        {
            IgnoredNote = null;
        }

        OnPropertyChanged(nameof(Subtitle));
    }

    partial void OnSearchChanged(string value) => Regroup();

    public void Reload()
    {
        HashSet<string> wasSelected = _all.Where(f => f.IsSelected).Select(f => f.Id).ToHashSet(StringComparer.Ordinal);
        foreach (FindingViewModel old in _all)
        {
            old.PropertyChanged -= OnItemChanged;
        }

        Parts.Apply(_scan.Findings);
        _all = [.. _scan.Findings.Select(f => new FindingViewModel(f, _profile) { IsSelected = wasSelected.Contains(f.Id) })];
        foreach (FindingViewModel item in _all)
        {
            item.PropertyChanged += OnItemChanged;
        }

        Filters.Clear();
        Filters.Add(new KindFilter(null, "All", _all.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        foreach (CleanupKind kind in CleanupKinds.All.Where(k => _all.Any(f => f.Kind == k)))
        {
            Filters.Add(new KindFilter(kind, CleanupKinds.Title(kind), SizeLabels.Size(_all.Where(f => f.Kind == kind).Sum(f => f.Finding.Size))));
        }

        if (SelectedKind is { } selected && _all.TrueForAll(f => f.Kind != selected))
        {
            SelectedKind = null;
        }

        if (Inspected is { } inspected)
        {
            Inspected = _all.Find(f => f.Id == inspected.Id);
        }

        Regroup();
        OnPropertyChanged(nameof(Subtitle));
        UpdateSelection();
    }

    private void Regroup()
    {
        Groups.Clear();
        IEnumerable<FindingViewModel> visible = _all.Where(f =>
            (SelectedKind is null || f.Kind == SelectedKind)
            && (Search.Length == 0
                || f.Title.Contains(Search, StringComparison.OrdinalIgnoreCase)
                || f.Subtitle.Contains(Search, StringComparison.OrdinalIgnoreCase)));
        foreach (IGrouping<Risk, FindingViewModel> group in visible.GroupBy(f => f.Finding.Risk).OrderBy(g => g.Key))
        {
            Groups.Add(new RiskGroup(group.Key, [.. group.OrderByDescending(f => f.Finding.Size)]));
        }
    }

    private void OnItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(FindingViewModel.IsSelected))
        {
            UpdateSelection();
        }
    }

    private void UpdateSelection()
    {
        IReadOnlyList<FindingViewModel> selected = Selected;
        SelectedCount = selected.Count;
        SelectionText = selected.Count == 0
            ? "Select items to clean. Nothing changes until you review and confirm."
            : $"{Words.Count(selected.Count, "item")} selected · {SizeLabels.Size(selected.Sum(f => Parts.SizeOf(f.Finding)))}";
        ReviewCommand.NotifyCanExecuteChanged();
    }

    public static void ToggleGroup(RiskGroup group)
    {
        ArgumentNullException.ThrowIfNull(group);
        bool all = group.Items.Where(i => i.CanSelect).All(i => i.IsSelected);
        foreach (FindingViewModel item in group.Items.Where(i => i.CanSelect))
        {
            item.IsSelected = !all;
        }
    }

    public void Inspect(FindingViewModel? item) => Inspected = item is not null && Inspected?.Id == item.Id ? null : item;

    /// <summary>
    /// Shows one item with its details open (a click on Home): leaves Ignored, and clears a filter or search that would hide it.
    /// Returns false when the last scan no longer has it (cleaned or gone), leaving the list as it is.
    /// </summary>
    public bool Reveal(string id)
    {
        if (_all.Find(f => f.Id == id) is not { } item)
        {
            return false;
        }

        ShowingIgnored = false;
        if (SelectedKind is { } kind && kind != item.Kind)
        {
            SelectedKind = null;
        }

        if (Search.Length > 0 && !Groups.Any(g => g.Items.Any(i => i.Id == id)))
        {
            Search = string.Empty;
        }

        Inspected = item;
        return true;
    }

    [RelayCommand]
    public void ClearSelection()
    {
        foreach (FindingViewModel item in _all)
        {
            item.IsSelected = false;
        }
    }

    /// <summary>Leaves the item out of every scan from now on, and offers Undo (Clean up, Ignored brings it back later).</summary>
    public void Ignore(FindingViewModel item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (Inspected?.Id == item.Id)
        {
            Inspected = null;
        }

        item.IsSelected = false;
        // Remembered with its place first, so the settings change below finds it hidden.
        _scan.Hide(item.Id);
        _settings.Update(s => s with { Ignored = [.. s.Ignored.Where(i => i.Id != item.Id), new IgnoredItem(item.Id, item.Title)] });
        JustIgnored = new IgnoredRow(item.Id, item.Title, item.Subtitle, true);
    }

    /// <summary>Takes back the last Always ignore: the item is on the list again, where it was, without a scan.</summary>
    public void UndoIgnore()
    {
        if (JustIgnored is { } row)
        {
            JustIgnored = null;
            Unignore(row.Id);
        }
    }

    /// <summary>Closes the undo notice (the item stays ignored).</summary>
    public void DismissUndo() => JustIgnored = null;

    /// <summary>Opens Clean up, Ignored.</summary>
    public void ShowIgnored() => ShowingIgnored = true;

    /// <summary>Opens Clean up's list on a kind (null for all).</summary>
    public void ShowCleanup(CleanupKind? kind)
    {
        ShowingIgnored = false;
        SelectedKind = kind;
    }

    /// <summary>Stop ignoring on the Ignored page: shows it again from the last scan, or says when it will show.</summary>
    public void StopIgnoring(IgnoredRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        bool back = _scan.Hidden(row.Id) is not null;
        Unignore(row.Id);
        IgnoredNote = back ? $"{row.Title} is back in Clean up." : $"{row.Title} will show after the next scan.";
    }

    private void Unignore(string id)
    {
        if (JustIgnored?.Id == id)
        {
            JustIgnored = null;
        }

        _settings.Update(s => s with { Ignored = [.. s.Ignored.Where(i => i.Id != id)] });
    }

    private HashSet<string> IgnoredIdsNow() => _settings.Current.Ignored.Select(i => i.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>The saved list changed (here, in Settings or in Health): whatever left it comes back from the last scan.</summary>
    private void OnIgnoredChanged()
    {
        HashSet<string> now = IgnoredIdsNow();
        string[] gone = [.. _ignored.Where(id => !now.Contains(id))];
        if (!now.SetEquals(_ignored))
        {
            // The note was about an earlier change (Stop ignoring sets a new one right after this).
            IgnoredNote = null;
        }

        _ignored = now;
        foreach (string id in gone)
        {
            _scan.Unhide(id);
        }

        if (JustIgnored is { } just && !now.Contains(just.Id))
        {
            JustIgnored = null;
        }

        OnPropertyChanged(nameof(IgnoredCount));
        OnPropertyChanged(nameof(IgnoredLinkText));
        OnPropertyChanged(nameof(IgnoredItems));
        OnPropertyChanged(nameof(Subtitle));
    }

    private IgnoredRow Row(IgnoredItem item)
    {
        if (_scan.Hidden(item.Id) is { } finding)
        {
            return new IgnoredRow(item.Id, item.Title, new FindingViewModel(finding, _profile).Subtitle, true);
        }

        string detail = IgnoredDetail(item.Id, _profile);
        return new IgnoredRow(item.Id, item.Title, _scan.HasScanned ? detail + " · not in the last scan" : detail, false);
    }

    /// <summary>The line under an ignored item the last scan didn't have: its path, or what kind of item it is.</summary>
    public static string IgnoredDetail(string id, string? profile)
    {
        ArgumentNullException.ThrowIfNull(id);
        int colon = id.IndexOf(':', StringComparison.Ordinal);
        string head = colon < 0 ? id : id[..colon];
        string key = colon < 0 ? string.Empty : id[(colon + 1)..];
        bool isPath = key.Contains('\\', StringComparison.Ordinal) || key.Contains('/', StringComparison.Ordinal);
        return head switch
        {
            "security" => "Health, Security · " + Words.Path(key, profile),
            "project" => "Idle project",
            _ when isPath => Words.Path(key, profile),
            _ when key.Length > 0 => key,
            _ => $"From the {head} check",
        };
    }

    private bool CanReview() => SelectedCount > 0;

    [RelayCommand(CanExecute = nameof(CanReview))]
    public void Review()
        => ReviewRequested?.Invoke(this, [.. Selected.Where(f => f.CanSelect).Select(f => new PlannedAction(f.Finding, f.ChosenAction, Parts.Selected(f.Finding)))]);
}
