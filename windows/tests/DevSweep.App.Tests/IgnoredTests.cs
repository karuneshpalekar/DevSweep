using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Sample;
using DevSweep.App.ViewModels.Settings;
using DevSweep.Core.Scanning;
using Xunit;

namespace DevSweep.App.Tests;

/// <summary>P25: Undo right after Always ignore, Clean up, Ignored, and bringing an item back without a scan (in memory, never the real profile).</summary>
public sealed class IgnoredTests
{
    [Fact]
    public void Undo_puts_the_item_back_where_it_was_without_a_scan()
    {
        (MainViewModel model, AppSettingsStore settings) = Model();
        Show(model);
        CleanUpViewModel vm = model.CleanUp;
        string[] before = [.. model.Scan.Findings.Select(f => f.Id)];
        FindingViewModel postman = vm.All.Single(f => f.Id == "leftover:postman");
        postman.IsSelected = true;

        vm.Ignore(postman);
        Assert.Equal("Postman", vm.JustIgnored?.Title);
        Assert.DoesNotContain(model.Scan.Findings, f => f.Id == "leftover:postman");
        Assert.Equal(0, vm.SelectedCount);
        Assert.Equal(1, vm.IgnoredCount);
        Assert.Equal("1 ignored", vm.IgnoredLinkText);

        vm.UndoIgnore();
        Assert.Null(vm.JustIgnored);
        Assert.Empty(settings.Current.Ignored);
        Assert.Equal(before, model.Scan.Findings.Select(f => f.Id));
        Assert.Contains(vm.All, f => f.Id == "leftover:postman");
        Assert.Equal(0, vm.IgnoredCount);
        Assert.False(model.Scan.IsScanning);
    }

    [Fact]
    public void Stop_ignoring_shows_the_item_again_from_the_last_scan()
    {
        (MainViewModel model, _) = Model();
        Show(model);
        CleanUpViewModel vm = model.CleanUp;
        string[] before = [.. model.Scan.Findings.Select(f => f.Id)];
        vm.Ignore(vm.All.Single(f => f.Id == "npm-cache"));
        vm.DismissUndo();
        Assert.Null(vm.JustIgnored);

        vm.ShowIgnored();
        Assert.True(vm.ShowingIgnored);
        Assert.Equal("1 item ignored", vm.Subtitle);
        IgnoredRow row = Assert.Single(vm.IgnoredItems);
        Assert.Equal("npm cache", row.Title);
        Assert.Equal(@"~\AppData\Local\npm-cache", row.Detail);
        Assert.True(row.InLastScan);

        vm.StopIgnoring(row);
        Assert.Equal("npm cache is back in Clean up.", vm.IgnoredNote);
        Assert.Empty(vm.IgnoredItems);
        Assert.Equal("Nothing ignored", vm.Subtitle);
        Assert.Equal(before, model.Scan.Findings.Select(f => f.Id));
        Assert.False(model.Scan.IsScanning);

        // Another change to the list replaces the note.
        vm.Ignore(vm.All.Single(f => f.Id == "pnpm-store"));
        Assert.Null(vm.IgnoredNote);

        vm.ShowCleanup(null);
        Assert.False(vm.ShowingIgnored);
        Assert.Null(vm.IgnoredNote);
        Assert.Contains(vm.All, f => f.Id == "npm-cache");
    }

    [Fact]
    public void The_list_and_its_count_are_there_before_a_scan_and_one_the_last_scan_lacks_shows_next_time()
    {
        (MainViewModel model, AppSettingsStore settings) = Model(new IgnoredItem("chrome-profiles:Profile 3", "Chrome profile 3 (unused)"));
        CleanUpViewModel vm = model.CleanUp;
        Assert.False(model.Scan.HasScanned);
        Assert.Equal(1, vm.IgnoredCount);
        IgnoredRow row = Assert.Single(vm.IgnoredItems);
        Assert.Equal("Profile 3", row.Detail);
        Assert.False(row.InLastScan);
        vm.ShowIgnored();
        Assert.Equal("1 item ignored", vm.Subtitle);

        Show(model);
        Assert.Equal("Profile 3 · not in the last scan", Assert.Single(vm.IgnoredItems).Detail);
        int count = model.Scan.Findings.Count;
        vm.StopIgnoring(vm.IgnoredItems[0]);
        Assert.Equal("Chrome profile 3 (unused) will show after the next scan.", vm.IgnoredNote);
        Assert.Empty(settings.Current.Ignored);
        Assert.Equal(count, model.Scan.Findings.Count);
        Assert.False(model.Scan.IsScanning);
    }

    [Fact]
    public void A_scan_result_keeps_ignored_items_out_and_can_bring_them_back()
    {
        (MainViewModel model, _) = Model(new IgnoredItem("npm-cache", "npm cache"));
        Show(model);
        CleanUpViewModel vm = model.CleanUp;
        Assert.DoesNotContain(model.Scan.Findings, f => f.Id == "npm-cache");
        Assert.Equal(SampleData.Findings.Count - 1, model.Scan.Findings.Count);
        IgnoredRow row = Assert.Single(vm.IgnoredItems);
        Assert.True(row.InLastScan);

        vm.StopIgnoring(row);
        Assert.Equal(SampleData.Findings.Select(f => f.Id), model.Scan.Findings.Select(f => f.Id));
    }

    [Fact]
    public void Stop_ignoring_in_Settings_brings_the_item_back_too()
    {
        (MainViewModel model, _) = Model();
        Show(model);
        CleanUpViewModel vm = model.CleanUp;
        vm.Ignore(vm.All.Single(f => f.Id == "leftover:postman"));
        IgnoredItem saved = Assert.Single(model.SettingsPage.Ignored);

        model.SettingsPage.StopIgnoring(saved);
        Assert.Contains(model.Scan.Findings, f => f.Id == "leftover:postman");
        Assert.Null(vm.JustIgnored);
        Assert.Equal(0, vm.IgnoredCount);
    }

    [Fact]
    public void The_undo_goes_when_leaving_Clean_up_opening_Ignored_or_scanning_again()
    {
        (MainViewModel model, _) = Model();
        Show(model);
        CleanUpViewModel vm = model.CleanUp;
        model.Go("cleanup");
        vm.Ignore(vm.All.Single(f => f.Id == "leftover:postman"));
        Assert.NotNull(vm.JustIgnored);
        model.Go("home");
        Assert.Null(vm.JustIgnored);

        model.Go("cleanup");
        vm.Ignore(vm.All.Single(f => f.Id == "npm-cache"));
        Assert.Equal("npm cache", vm.JustIgnored?.Title);
        vm.ShowIgnored();
        Assert.Null(vm.JustIgnored);

        vm.ShowCleanup(null);
        vm.Ignore(vm.All.Single(f => f.Id == "pnpm-store"));
        Assert.NotNull(vm.JustIgnored);
        Show(model);
        Assert.Null(vm.JustIgnored);
        // The new scan still leaves all three out.
        Assert.DoesNotContain(model.Scan.Findings, f => f.Id is "leftover:postman" or "npm-cache" or "pnpm-store");
        Assert.Equal(3, vm.IgnoredCount);
    }

    [Fact]
    public void Ignored_items_without_a_finding_are_described_from_their_id()
    {
        const string Profile = @"C:\Users\alex";
        Assert.Equal(@"Health, Security · D:\src\web-shop\.env", CleanUpViewModel.IgnoredDetail(@"security:D:\src\web-shop\.env", Profile));
        Assert.Equal(@"~\AppData\Local\Temp\x", CleanUpViewModel.IgnoredDetail(@"temp-files:C:\Users\alex\AppData\Local\Temp\x", Profile));
        Assert.Equal("Idle project", CleanUpViewModel.IgnoredDetail("project:alex/game-jam", Profile));
        Assert.Equal("Profile 3", CleanUpViewModel.IgnoredDetail("chrome-profiles:Profile 3", Profile));
        Assert.Equal("From the npm-cache check", CleanUpViewModel.IgnoredDetail("npm-cache", Profile));
    }

    private static (MainViewModel Model, AppSettingsStore Settings) Model(params IgnoredItem[] ignored)
    {
        var settings = new AppSettingsStore(null);
        settings.Update(s => s with { WelcomeDone = true, Ignored = ignored });
        return (new MainViewModel(new SampleBackend(), settings), settings);
    }

    private static void Show(MainViewModel model)
        => model.Scan.Show(new ScanResult(SampleData.Findings, SampleData.Report), SampleData.Changes, SampleData.Now);
}
