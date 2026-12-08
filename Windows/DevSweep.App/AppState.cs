namespace DevSweep.App;

/// <summary>
/// What every page shares: the link to devsweep.exe, the last scan, and what
/// the user ticked. Kept in one place so Clean up and Review agree.
/// </summary>
public sealed class AppState
{
    public static AppState Shared { get; } = new();

    public DevSweepCli Cli { get; } = new();
    public ScanResult? LastScan { get; private set; }
    public bool IsScanning { get; private set; }

    /// <summary>Findings the user ticked, by id.</summary>
    public HashSet<string> Selected { get; } = new();
    /// <summary>Per finding, the pieces (e.g. browser profiles) left unticked.</summary>
    public Dictionary<string, HashSet<string>> ExcludedParts { get; } = new();
    /// <summary>Per finding, the action chosen if not the first one offered.</summary>
    public Dictionary<string, CleanAction> ChosenAction { get; } = new();

    public event Action? Changed;
    public void NotifyChanged() => Changed?.Invoke();

    public async Task ScanAsync()
    {
        if (IsScanning) return;
        IsScanning = true;
        NotifyChanged();
        try
        {
            LastScan = await Task.Run(() => Cli.ScanAsync());
            // Keep ticks only for what's still there.
            Selected.IntersectWith(LastScan.Findings.Select(f => f.Id));
            foreach (var f in LastScan.Findings.Where(f => f.Parts != null && !ExcludedParts.ContainsKey(f.Id)))
                ExcludedParts[f.Id] = f.Parts!.Where(p => !p.SelectedByDefault).Select(p => p.Path).ToHashSet();
        }
        finally
        {
            IsScanning = false;
            NotifyChanged();
        }
    }

    /// <summary>The ticked findings as a plan devsweep.exe can carry out.</summary>
    public Plan BuildPlan()
    {
        var plan = new Plan();
        foreach (var f in LastScan?.Findings ?? new())
        {
            if (!Selected.Contains(f.Id) || f.DefaultAction is null) continue;
            var action = ChosenAction.GetValueOrDefault(f.Id) ?? f.DefaultAction;
            if (action.Kind == "manual") continue;
            plan.Add(f, action, ExcludedParts.GetValueOrDefault(f.Id));
        }
        return plan;
    }
}
