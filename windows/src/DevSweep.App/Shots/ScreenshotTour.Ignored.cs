using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Sample;
using DevSweep.App.ViewModels.Settings;
using DevSweep.App.Views;
using DevSweep.Core.Scanning;
using Microsoft.UI.Xaml.Controls;

namespace DevSweep.App.Shots;

/// <summary>P25: the Undo notice after Always ignore, Clean up, Ignored in the sidebar, and bringing an item back without a scan.</summary>
internal sealed partial class ScreenshotTour
{
    private async Task IgnoredAsync(string suffix, bool full)
    {
        CleanUpViewModel vm = model.CleanUp;
        await GoAsync("cleanup");
        vm.ShowCleanup(null);
        vm.Inspected = null;
        await window.WaitForRenderAsync();

        // Always ignore, then Undo: the item is back where it was and nothing scanned.
        string[] before = [.. model.Scan.Findings.Select(f => f.Id)];
        vm.Ignore(vm.All.First(f => f.Id == "npm-cache"));
        await window.WaitForRenderAsync();
        const string Notice = "npm cache will be left out of every scan.";
        Require(window.Find<InfoBar>(Notice) is not null, "ignored: the undo notice is not on screen after Always ignore");
        Require(model.Scan.Findings.All(f => f.Id != "npm-cache"), "ignored: npm cache is still in the list after Always ignore");
        Log.Write("ignored: undo button " + (window.Find<Button>("Undo: show npm cache in Clean up again") is { } undo ? $"on screen, {undo.ActualWidth:0} px wide" : "not found by name"));
        await ShotAsync("cleanup-ignored-undo", suffix);
        vm.UndoIgnore();
        await window.WaitForRenderAsync();
        Require(model.Scan.Findings.Select(f => f.Id).SequenceEqual(before) && !model.Scan.IsScanning, "ignored: Undo did not put npm cache back where it was without a scan");
        Require(window.Find<InfoBar>(Notice) is null, "ignored: the undo notice stayed after Undo");
        Log.Write("ignored: undo puts the item back where it was, without a scan");

        // Clean up, Ignored from the sidebar: Postman (in the last scan) and the sample's Chrome profile 3 (not in it).
        vm.Ignore(vm.All.First(f => f.Id == "leftover:postman"));
        model.Go(SidebarSubRows.Open(model, "cleanup:ignored"));
        await window.WaitForRenderAsync();
        IReadOnlyList<string> rows = window.SubRowTags("cleanup");
        Require(rows.Count > 1 && rows[^1] == "cleanup:ignored", $"ignored: Clean up's last row in the sidebar should be Ignored; it shows [{string.Join(", ", rows)}]");
        Require(window.HighlightedSubRow("cleanup") == "cleanup:ignored", $"ignored: the sidebar highlight is on '{window.HighlightedSubRow("cleanup") ?? "no row"}', not on Ignored");
        Require(vm.ShowingIgnored && vm.IgnoredItems.Count == 2, $"ignored: the page should list 2 items; it lists {vm.IgnoredItems.Count}");
        RequireOnScreen("Stop ignoring Postman", "Clean up, Ignored");
        Log.Write("ignored: list " + string.Join("; ", vm.IgnoredItems.Select(r => $"{r.Title} | {r.Detail}")));
        await ShotAsync("cleanup-ignored", suffix);

        vm.StopIgnoring(vm.IgnoredItems.First(r => r.Id == "leftover:postman"));
        await window.WaitForRenderAsync();
        Require(model.Scan.Findings.Any(f => f.Id == "leftover:postman") && !model.Scan.IsScanning, "ignored: Stop ignoring did not show Postman again without a scan");
        Require(window.Find<InfoBar>("Postman is back in Clean up.") is not null, "ignored: no note after Stop ignoring");
        Log.Write("ignored: stop ignoring shows the item again from the last scan, without a scan");
        if (full)
        {
            await ShotAsync("cleanup-ignored-back", suffix);

            IReadOnlyList<IgnoredItem> saved = model.Settings.Current.Ignored;
            model.Settings.Update(s => s with { Ignored = [] });
            await window.WaitForRenderAsync();
            Require(vm.IgnoredItems.Count == 0 && vm.Subtitle == "Nothing ignored", $"ignored: the empty page says '{vm.Subtitle}'");
            await ShotAsync("cleanup-ignored-empty", suffix);
            model.Settings.Update(s => s with { Ignored = saved });

            // Before any scan the sidebar still has All and Ignored, read from the saved list.
            model.Scan.Report = null;
            model.Scan.Findings = [];
            await window.WaitForRenderAsync();
            IReadOnlyList<string> unscanned = window.SubRowTags("cleanup");
            Require(unscanned.SequenceEqual(["cleanup:all", "cleanup:ignored"]), $"ignored: before a scan Clean up should show All and Ignored; it shows [{string.Join(", ", unscanned)}]");
            Require(vm.IgnoredCount == 1, $"ignored: the count before a scan is {vm.IgnoredCount}, not 1");
            await ShotAsync("sidebar-ignored-not-scanned", suffix);
            model.Scan.Show(new ScanResult(SampleData.Findings, SampleData.Report), SampleData.Changes, SampleData.Now);
            Log.Write("ignored: before a scan Clean up shows All and Ignored (1)");
        }

        vm.ShowCleanup(null);
        await window.WaitForRenderAsync();
    }
}
