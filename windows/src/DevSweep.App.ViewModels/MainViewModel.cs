using CommunityToolkit.Mvvm.ComponentModel;
using DevSweep.App.ViewModels.Background;
using DevSweep.App.ViewModels.Services;
using DevSweep.App.ViewModels.Settings;
using DevSweep.Core.Cleaning;

namespace DevSweep.App.ViewModels;

/// <summary>A place in the navigation.</summary>
/// <param name="Id">home, cleanup, projects, health, history, settings.</param>
/// <param name="Title">Shown in the navigation.</param>
/// <param name="Glyph">Segoe Fluent Icons code point.</param>
public sealed record Place(string Id, string Title, string Glyph);

/// <summary>
/// The shell: which places exist (from Core's registered modules and flags), which one is
/// shown, the first-launch Welcome, and the child view models.
/// </summary>
public sealed partial class MainViewModel : ObservableObject
{
    /// <param name="backend">The engine (or sample data).</param>
    /// <param name="settings">App settings.</param>
    /// <param name="integration">What Windows provides (login entry, toasts); null keeps everything in memory.</param>
    public MainViewModel(IDevSweepBackend backend, AppSettingsStore settings, SystemIntegration? integration = null)
    {
        ArgumentNullException.ThrowIfNull(backend);
        ArgumentNullException.ThrowIfNull(settings);
        Backend = backend;
        Settings = settings;
        Scan = new ScanViewModel(backend);
        Health = new HealthViewModel(backend.Health, settings, backend.SetModuleEnabled, () => backend.Now);
        settings.Changed += (_, _) => Health.IgnoredMayHaveChanged();
        Projects = new ProjectsViewModel(backend.Projects, backend.SetModuleEnabled);
        Home = new HomeViewModel(backend, Scan, Health, settings);
        CleanUp = new CleanUpViewModel(Scan, settings, backend.ProfilePath);
        Review = new ReviewViewModel(backend, CleanUp.Parts);
        History = new HistoryViewModel(backend);
        Background = new BackgroundServices(this, integration ?? SystemIntegration.Memory());
        SettingsPage = new SettingsViewModel(settings, backend, Background, Scan);
        Home.LastScheduledRun = () => Background.Alerts.LastScheduledRun;
        Sidebar = new SidebarViewModel(this);
        Places = BuildPlaces(backend.Modules);
        ShowWelcome = !settings.Current.WelcomeDone;
        CleanUp.ReviewRequested += async (_, plan) => await Review.OpenAsync(plan);
        SettingsPage.ExcludedFoldersChanged += async (_, _) => await RescanAfterExcludedChangeAsync();
        Review.Cleaned += (_, ids) =>
        {
            Scan.Remove(ids);
            History.Refresh();
            Home.Refresh();
        };
    }

    public IDevSweepBackend Backend { get; }

    public AppSettingsStore Settings { get; }

    public ScanViewModel Scan { get; }

    public HomeViewModel Home { get; }

    public CleanUpViewModel CleanUp { get; }

    public ReviewViewModel Review { get; }

    /// <summary>Asks a running app to close (the inspector's and Review's "Quit" buttons); tests and screenshots replace it.</summary>
    public IAppQuitter Quitter { get; set; } = new ProcessQuitter();

    public HistoryViewModel History { get; }

    public SettingsViewModel SettingsPage { get; }

    /// <summary>The free-space card, the numbers on the places, the attention cards and the status line in the sidebar.</summary>
    public SidebarViewModel Sidebar { get; }

    public HealthViewModel Health { get; }

    public ProjectsViewModel Projects { get; }

    /// <summary>Open at login, the schedule, alerts, the update check and the tray menu.</summary>
    public BackgroundServices Background { get; }

    /// <summary>The places shown, in order; History and Settings are always there.</summary>
    public IReadOnlyList<Place> Places { get; }

    /// <summary>"Home, Clean up, Projects, Health, History and Settings": every place there is, for the Welcome sheet.</summary>
    public string PlacesLine
    {
        get
        {
            string[] titles = [.. Places.Select(p => p.Title)];
            return titles.Length < 2 ? string.Concat(titles) : string.Join(", ", titles[..^1]) + " and " + titles[^1];
        }
    }

    [ObservableProperty]
    public partial string Current { get; set; } = "home";

    /// <summary>Leaving Clean up drops its undo notice, as on the Mac.</summary>
    partial void OnCurrentChanged(string value)
    {
        if (value != "cleanup")
        {
            CleanUp.DismissUndo();
        }
    }

    [ObservableProperty]
    public partial bool ShowWelcome { get; set; }

    /// <summary>
    /// A place exists when its module is registered and on. Health and Projects also show
    /// when their module is not in this build at all (as "unavailable"), but not when a flag
    /// turned them off.
    /// </summary>
    public static IReadOnlyList<Place> BuildPlaces(IReadOnlyList<ModuleInfo> modules)
    {
        ArgumentNullException.ThrowIfNull(modules);
        bool Shown(string id, bool whenAbsent) => modules.FirstOrDefault(m => m.Id == id) is { } m
            ? m.State == ModuleState.On || (whenAbsent && m.State == ModuleState.NotInThisBuild)
            : whenAbsent;

        var places = new List<Place> { new("home", "Home", "") };
        if (Shown("cleanup", false) || Shown("packs", false))
        {
            places.Add(new Place("cleanup", "Clean up", ""));
        }

        if (Shown("projects", true))
        {
            places.Add(new Place("projects", "Projects", ""));
        }

        if (Shown("health", true))
        {
            places.Add(new Place("health", "Health", ""));
        }

        places.Add(new Place("history", "History", ""));
        places.Add(new Place("settings", "Settings", ""));
        return places;
    }

    /// <summary>After the window is up: the first scan (unless Welcome is showing), Health and Projects.</summary>
    public async Task StartAsync()
    {
        History.Refresh();
        Home.Refresh();
        if (ShowWelcome)
        {
            return;
        }

        await Task.WhenAll(Scan.ScanAsync(), Health.LoadAsync(), Projects.LoadAsync());
    }

    /// <summary>After the excluded folders change: scan again so nothing inside them stays listed.</summary>
    public async Task RescanAfterExcludedChangeAsync()
    {
        if (ShowWelcome)
        {
            return;
        }

        await Task.WhenAll(Scan.ScanAsync(), Projects.LoadAsync());
    }

    public async Task FinishWelcomeAsync()
    {
        Settings.Update(s => s with { WelcomeDone = true });
        ShowWelcome = false;
        await StartAsync();
    }

    /// <summary>Opens the screen a notification or a tray alert is about (Home when that place is not there).</summary>
    public void Open(ToastTarget target)
    {
        switch (target)
        {
            case ToastTarget.CleanUp when Places.Any(p => p.Id == "cleanup"):
                CleanUp.ShowingIgnored = false;
                Go("cleanup");
                break;
            case ToastTarget.HealthTools when Places.Any(p => p.Id == "health"):
                Go("health");
                ShowHealthTab(HealthTab.Tools);
                break;
            case ToastTarget.HealthSecurity when Places.Any(p => p.Id == "health"):
                Go("health");
                ShowHealthTab(HealthTab.Security);
                break;
            case ToastTarget.Projects:
                Go("projects");
                break;
            case ToastTarget.Settings:
                Go("settings");
                break;
            default:
                Go("home");
                break;
        }
    }

    private void ShowHealthTab(HealthTab tab)
    {
        if (Health.Tabs.Contains(tab))
        {
            Health.Tab = tab;
        }
    }

    /// <summary>Opens what a Home "needs attention" row is about: its place, and for Health the tab and the item's panel.</summary>
    public void OpenAttention(AttentionRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.Item is { } finding && finding.StartsWith("finding:", StringComparison.Ordinal))
        {
            OpenFinding(finding["finding:".Length..]);
            return;
        }

        // Choose the tab and the item before going there, so Health is built on that tab with the panel open. Going first
        // built it on the old tab, and its tab bar then put the old tab back, which closed the panel.
        if (row.Place == "health" && row.Item is { } item && Places.Any(p => p.Id == "health"))
        {
            string[] parts = item.Split(':', 2);
            (HealthTab tab, string id) = (parts[0], parts[^1]) switch
            {
                ("security", var key) => (HealthTab.Security, key),
                ("port", var key) => (HealthTab.Ports, key),
                (_, var key) => (HealthTab.Tools, key),
            };
            if (Health.Tabs.Contains(tab))
            {
                Health.Tab = tab;
                switch (tab)
                {
                    case HealthTab.Security:
                        Health.SelectedSecurity = id;
                        break;
                    case HealthTab.Ports:
                        Health.SelectedPort = id;
                        break;
                    default:
                        Health.SelectedTool = id;
                        break;
                }
            }
        }

        Go(row.Place);
    }

    /// <summary>A Home "Since …" line: Grew and New open the item in Clean up with its details; Cleaned opens History.</summary>
    public void OpenChange(ChangeRow row)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.FindingId is { } id)
        {
            OpenFinding(id);
        }
        else
        {
            Go("history");
        }
    }

    /// <summary>Opens Clean up on one item with its details showing (just Clean up when the last scan no longer has it).</summary>
    public void OpenFinding(string id)
    {
        CleanUp.Reveal(id);
        Go("cleanup");
    }

    /// <summary>Opens Settings at a section (see <see cref="SettingsSections"/>), clearing any search so it is visible.</summary>
    public void OpenSettings(string sectionId)
    {
        SettingsPage.Search = string.Empty;
        SettingsPage.JumpTo = null;
        SettingsPage.JumpTo = sectionId;
        Go("settings");
    }

    public void Go(string place)
    {
        if (Places.Any(p => p.Id == place))
        {
            Current = place;
        }
    }

    /// <summary>Opens Review for every selectable finding (screenshots, "Review all" from Home).</summary>
    public Task ReviewAsync(IReadOnlyList<PlannedAction> plan) => Review.OpenAsync(plan);
}
