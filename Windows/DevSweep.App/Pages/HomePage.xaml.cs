using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Navigation;

namespace DevSweep.App.Pages;

public sealed partial class HomePage : Page
{
    readonly AppState state = AppState.Shared;

    public HomePage() => InitializeComponent();

    protected override void OnNavigatedTo(NavigationEventArgs e)
    {
        state.Changed += Refresh;
        Refresh();
    }

    protected override void OnNavigatedFrom(NavigationEventArgs e) => state.Changed -= Refresh;

    async void OnScan(object sender, RoutedEventArgs e)
    {
        ErrorBar.IsOpen = false;
        try { await state.ScanAsync(); }
        catch (Exception ex) { ErrorBar.Message = ex.Message; ErrorBar.IsOpen = true; }
    }

    void OnGoToCleanUp(object sender, RoutedEventArgs e) => App.Window?.Show("cleanup");

    void Refresh()
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            Busy.IsActive = state.IsScanning;
            ScanButton.IsEnabled = !state.IsScanning;
            ScanButton.Content = state.LastScan == null ? "Scan" : "Scan again";
            Status.Text = state.IsScanning ? "Looking through caches, tools and projects. This only reads." : state.LastScan?.Summary ?? "";
            var scan = state.LastScan;
            Summary.Visibility = scan == null ? Visibility.Collapsed : Visibility.Visible;
            ReviewButton.Visibility = scan is { Findings.Count: > 0 } ? Visibility.Visible : Visibility.Collapsed;
            Groups.Children.Clear();
            if (scan == null) return;
            Total.Text = Sizes.Format(scan.TotalSize);
            Items.Text = $"{scan.Findings.Count} item{(scan.Findings.Count == 1 ? "" : "s")}";
            Free.Text = scan.DiskFree is long free ? Sizes.Format(free) : "—";
            Of.Text = scan.DiskTotal is long total ? $"of {Sizes.Format(total)}" : "";
            foreach (var g in FindingGroup.Of(scan.Findings))
                Groups.Children.Add(new TextBlock { Text = $"{g.Header}  ·  {g.Risk.Summary}", TextWrapping = TextWrapping.Wrap });
            foreach (var err in scan.RuleErrors)
                Groups.Children.Add(new InfoBar { Severity = InfoBarSeverity.Warning, IsOpen = true, IsClosable = false, Title = "A rule pack didn't load", Message = err });
        });
    }
}
