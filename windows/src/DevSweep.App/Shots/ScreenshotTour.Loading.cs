using DevSweep.App.Design;
using DevSweep.App.Toolkit;
using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Places;
using DevSweep.App.ViewModels.Sample;
using DevSweep.App.Views;
using DevSweep.Core.Scanning;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DevSweep.App.Shots;

/// <summary>
/// P9: the loading states, the Mac's way. One loading state (ring, title, one status line, a calm hint) where a place has nothing to show
/// yet; a refresh with content on screen keeps the content and shows a small ring after the subtitle. No skeleton bars and no list of checks.
/// </summary>
internal sealed partial class ScreenshotTour
{
    /// <summary>What a check row of the old scanning checklist said; none of it may be on screen while scanning.</summary>
    private static readonly string[] OldCheckRowTexts = ["Checking…", "Done"];

    /// <summary>The checks the tour's scan is running (they appear only inside the one status line).</summary>
    private static readonly string[] RunningChecks = ["Large files in Downloads", "Docker images"];

    private static void RequireNoSkeletons()
    {
        bool gone;
        try
        {
            _ = Theme.Style("DsSkeleton");
            gone = false;
        }
        catch (InvalidOperationException)
        {
            gone = true;
        }

        Require(gone, "loading: the old skeleton style DsSkeleton still exists");
        Log.Write("loading: no skeleton style (DsSkeleton is gone)");
    }

    /// <summary>Home while a scan runs: the small ring and "Scanning · status" in the card (the Mac's Home).</summary>
    private async Task HomeScanningAsync(string suffix)
    {
        ScanViewModel scan = model.Scan;
        scan.IsScanning = true;
        scan.OnProgress(new ScanProgress(ScanPhase.Checking, 21, 50, "check-1", true, ["npm cache"]));
        await window.WaitForRenderAsync();
        Require(TextsOnScreen().Contains("Scanning · " + scan.Status), $"home: no 'Scanning · {scan.Status}' line while scanning");
        RequireNoCheckRows("home-scanning");
        await ShotAsync("home-scanning", suffix);
        scan.IsScanning = false;
        scan.Status = SampleData.Report.Summary;
    }

    /// <summary>
    /// Clean up while scanning, fed with progress events the way a real scan sends them: scanning again with the results on screen, the
    /// first scan (one loading state), and the slow-check hint after 25 s on one check.
    /// </summary>
    private async Task ScanningAsync(string suffix)
    {
        await GoAsync("cleanup");
        model.CleanUp.Inspected = null;
        ScanViewModel scan = model.Scan;
        scan.Clock = () => SampleData.Now;

        // Scanning again: the results stay; the subtitle says "· scanning again" with a small ring after it.
        FindingViewModel npm = model.CleanUp.All.First(f => f.Id == "npm-cache");
        scan.IsScanning = true;
        FeedChecks(scan);
        await window.WaitForRenderAsync();
        Require(model.CleanUp.Subtitle.EndsWith(" · scanning again", StringComparison.Ordinal), $"cleanup: the subtitle while scanning again is '{model.CleanUp.Subtitle}'");
        Require(TextsOnScreen().Contains(model.CleanUp.Subtitle), "cleanup: the '· scanning again' subtitle is not on screen");
        Require(LoadingStatesOnScreen().Count == 0, "cleanup: scanning again replaced the results with a loading state");
        Require(window.Find<Button>($"Explain {npm.Title}: what happens if I clean this?") is not null, "cleanup: the results are gone while scanning again");
        RequireNoCheckRows("cleanup-scanning-again");
        await ShotAsync("cleanup-scanning-again", suffix);

        // The first scan: nothing to show yet, so one loading state with "Scanning…" and the status line.
        ShowSample(null, null, scanned: false);
        scan.IsScanning = true;
        FeedChecks(scan);
        await window.WaitForRenderAsync();
        RequireLoadingState("cleanup", "Scanning…");
        Require(scan.Status == "Checking 22 of 60 · Large files in Downloads, Docker images", $"cleanup: the status line is '{scan.Status}'");
        Require(TextsOnScreen().Contains(scan.Status), "cleanup: the status line is not on screen during the first scan");
        RequireNoCheckRows("cleanup-scanning-first");
        await ShotAsync("cleanup-scanning-first", suffix);

        // Measuring, with one item taking 25 s: the calm hint under the status (the Mac's ScanStallHint).
        scan.OnProgress(new ScanProgress(ScanPhase.Measuring, 14, 16, "chrome-cache", false, ["Chrome cache"]));
        scan.Clock = () => SampleData.Now.AddSeconds(25);
        scan.Tick();
        await window.WaitForRenderAsync();
        string hint = scan.StallHint ?? throw new InvalidOperationException("cleanup: no slow-check hint after 25 s on one item");
        Require(hint.StartsWith("Still on Chrome cache after 25 s.", StringComparison.Ordinal), $"cleanup: the slow-check hint is '{hint}'");
        Require(window.Find<Border>(hint) is { Visibility: Visibility.Visible }, "cleanup: the slow-check hint is not on screen");
        Require(TextsOnScreen().Contains("Measuring sizes · 14 of 16 · Chrome cache"), "cleanup: the measuring status line is not on screen");
        RequireLoadingState("cleanup", "Scanning…");
        RequireNoCheckRows("cleanup-scanning-slow");
        await ShotAsync("cleanup-scanning-slow", suffix);

        scan.Clock = () => SampleData.Now;
        scan.IsScanning = false;
        scan.Show(new ScanResult(SampleData.Findings, SampleData.Report), SampleData.Changes, SampleData.Now);
        await window.WaitForRenderAsync();
        Log.Write($"loading: Clean up checked in {suffix} (first scan: one loading state and one status line; scanning again keeps the results; the slow-check hint; no list of checks)");
    }

    /// <summary>Projects looking for the first time: one loading state, no stripes.</summary>
    private async Task ProjectsLoadingAsync(string suffix)
    {
        ProjectsViewModel vm = model.Projects;
        await GoAsync("projects");
        ProjectsReport? before = vm.Report;
        PlaceState state = vm.State;
        vm.Report = null;
        vm.State = PlaceState.Loading;
        await window.WaitForRenderAsync();
        RequireLoadingState("projects", "Looking for your projects…");
        await ShotAsync("projects-loading", suffix);
        vm.Report = before;
        vm.State = state == PlaceState.Loading ? PlaceState.Ready : state;
        await window.WaitForRenderAsync();
        Log.Write($"loading: Projects checked in {suffix} (one loading state while looking for the first time)");
    }

    /// <summary>
    /// P10: Projects opening with the list saved last time while it checks again (the list stays, the subtitle ends in "· Checking…" with a
    /// small ring, no loading state), then half way through a refresh: rows still being checked show a small ring instead of a status tag.
    /// </summary>
    private async Task ProjectsStagedAsync(string suffix)
    {
        ProjectsViewModel vm = model.Projects;
        await GoAsync("projects");
        vm.Tab = ProjectsTab.Projects;
        vm.Filter = ProjectFilter.All;
        vm.Search = string.Empty;
        vm.AccountFilter = null;
        vm.SelectedId = null;
        vm.Dismiss();
        vm.CloseSheet();

        vm.Report = new ProjectsReport(SampleData.Projects, SampleData.Activity);
        vm.ShowingCached = true;
        vm.State = PlaceState.Loading;
        vm.Refreshing = ProjectsRefresh.Checking;
        await window.WaitForRenderAsync();
        Require(LoadingStatesOnScreen().Count == 0, "projects: the cached list was replaced by a loading state while checking");
        Require(vm.Subtitle.EndsWith(" · Checking…", StringComparison.Ordinal), $"projects: the subtitle while checking is '{vm.Subtitle}'");
        Require(TextsOnScreen().Contains(vm.Subtitle), "projects: the '· Checking…' subtitle is not on screen");
        Require(ProjectListTab.ListStats?.Invoke() is { Count: > 0, Realized: > 0 }, "projects: the cached list is not on screen while checking");
        Require(PendingRingsOnScreen() == 0, "projects: the cached list shows pending rings");
        await ShotAsync("projects-cached-checking", suffix);

        vm.Report = new ProjectsReport(SampleData.ProjectsPending, SampleData.Activity);
        vm.ShowingCached = false;
        await window.WaitForRenderAsync();
        int pending = SampleData.ProjectsPending.Projects.Count(p => p.SafetyPending);
        int rings = PendingRingsOnScreen();
        Require(rings > 0 && rings <= pending, $"projects: {rings} rows show a pending ring, {pending} are pending");
        Require(ProjectListTab.ListStats?.Invoke() is { } stats && stats.Count == SampleData.ProjectsPending.Projects.Count, "projects: the list changed size while rows were pending");
        await ShotAsync("projects-pending-status", suffix);
        Log.Write($"projects staged: the cached list stays on screen with '· Checking…'; {rings} rows show a pending ring ({suffix})");

        vm.Report = new ProjectsReport(SampleData.Projects, SampleData.Activity);
        vm.Refreshing = ProjectsRefresh.None;
        vm.State = PlaceState.Ready;
        await window.WaitForRenderAsync();
    }

    /// <summary>Rows whose safety check is still running (a small ring in place of the status tag).</summary>
    private int PendingRingsOnScreen()
        => Visible(window.Root).Count(e => e is FrameworkElement f && AutomationProperties.GetAutomationId(f) == ProjectListTab.PendingStatusId);

    /// <summary>Two checks running: "Checking 22 of 60 · Large files in Downloads, Docker images".</summary>
    private static void FeedChecks(ScanViewModel scan)
    {
        scan.OnProgress(new ScanProgress(ScanPhase.Checking, 20, 60, "large-files", false, RunningChecks[..1]));
        scan.OnProgress(new ScanProgress(ScanPhase.Checking, 21, 60, "docker-images", false, RunningChecks));
    }

    /// <summary>Exactly one loading state with this title is on screen, with its ring.</summary>
    private void RequireLoadingState(string where, string title)
    {
        List<string> shown = LoadingStatesOnScreen();
        Require(shown.Count == 1 && shown[0] == title, $"{where}: expected one loading state '{title}', found [{string.Join(", ", shown)}]");
    }

    /// <summary>The titles of the loading states on screen (not collapsed).</summary>
    private List<string> LoadingStatesOnScreen()
        => [.. Visible(window.Root).Where(e => e is FrameworkElement f && AutomationProperties.GetAutomationId(f) == LoadingState.Id).Select(e => AutomationProperties.GetName(e))];

    /// <summary>The texts on screen, for the checks (not collapsed).</summary>
    private HashSet<string> TextsOnScreen()
        => [.. Visible(window.Root).OfType<TextBlock>().Select(t => t.Text)];

    /// <summary>The old scanning checklist is gone: no check titles of their own and no "Checking…", "Done" or "n items found" states.</summary>
    private void RequireNoCheckRows(string screen)
    {
        HashSet<string> texts = TextsOnScreen();
        string? row = texts.FirstOrDefault(t => OldCheckRowTexts.Contains(t) || RunningChecks.Contains(t)
            || (t.EndsWith(" found", StringComparison.Ordinal) && char.IsAsciiDigit(t[0]) && t.Contains(" item", StringComparison.Ordinal)));
        Require(row is null, $"{screen}: a row of the old list of checks is on screen ('{row}')");
    }

    private static IEnumerable<DependencyObject> Visible(DependencyObject node)
    {
        if (node is UIElement { Visibility: Visibility.Collapsed })
        {
            yield break;
        }

        yield return node;
        int count = VisualTreeHelper.GetChildrenCount(node);
        for (int i = 0; i < count; i++)
        {
            foreach (DependencyObject child in Visible(VisualTreeHelper.GetChild(node, i)))
            {
                yield return child;
            }
        }
    }
}
