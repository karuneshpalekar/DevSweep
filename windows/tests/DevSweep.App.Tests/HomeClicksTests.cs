using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Sample;
using DevSweep.App.ViewModels.Settings;
using DevSweep.App.ViewModels.Text;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Scanning;
using Xunit;

namespace DevSweep.App.Tests;

/// <summary>A click on a Home line lands on the page it is about, with that item's details open.</summary>
public sealed class HomeClicksTests
{
    [Fact]
    public void A_grew_or_new_line_opens_the_item_in_Clean_up_with_its_details()
    {
        MainViewModel model = Scanned();
        model.Home.Refresh();
        ChangeRow grew = model.Home.Changes.First(c => c.Tag == "Grew");
        Assert.Equal("gradle-caches", grew.FindingId);

        model.OpenChange(grew);

        Assert.Equal("cleanup", model.Current);
        Assert.Equal("gradle-caches", model.CleanUp.Inspected?.Id);

        ChangeRow added = model.Home.Changes.First(c => c.Tag == "New");
        model.OpenChange(added);
        Assert.Equal(added.FindingId, model.CleanUp.Inspected?.Id);
    }

    [Fact]
    public void Opening_an_item_clears_a_filter_search_or_Ignored_view_that_would_hide_it()
    {
        MainViewModel model = Scanned();
        FindingViewModel gradle = model.CleanUp.All.Single(f => f.Id == "gradle-caches");
        model.CleanUp.SelectedKind = Enum.GetValues<CleanupKind>().First(k => k != gradle.Kind && model.CleanUp.All.Any(f => f.Kind == k));
        model.CleanUp.Search = "zzz-nothing-matches";
        model.CleanUp.ShowingIgnored = true;

        model.OpenFinding("gradle-caches");

        Assert.Null(model.CleanUp.SelectedKind);
        Assert.Equal(string.Empty, model.CleanUp.Search);
        Assert.False(model.CleanUp.ShowingIgnored);
        Assert.Equal("gradle-caches", model.CleanUp.Inspected?.Id);
        Assert.Contains(model.CleanUp.Groups, g => g.Items.Any(i => i.Id == "gradle-caches"));
    }

    [Fact]
    public void An_item_the_last_scan_no_longer_has_just_opens_Clean_up()
    {
        MainViewModel model = Scanned();

        model.OpenFinding("gone-since-the-last-scan");

        Assert.Equal("cleanup", model.Current);
        Assert.Null(model.CleanUp.Inspected);
    }

    [Fact]
    public void A_Clean_up_attention_line_opens_the_item_it_names()
    {
        MainViewModel model = Scanned();
        model.Home.Refresh();
        AttentionRow? blocked = model.Home.Attention.FirstOrDefault(a => a.Tag == "Clean up");
        Assert.NotNull(blocked);
        Assert.StartsWith("finding:", blocked.Item, StringComparison.Ordinal);

        model.OpenAttention(blocked);

        Assert.Equal("cleanup", model.Current);
        Assert.Equal(blocked.Item!["finding:".Length..], model.CleanUp.Inspected?.Id);
    }

    [Fact]
    public void The_cleaned_line_opens_History()
    {
        MainViewModel model = Scanned();

        model.OpenChange(new ChangeRow("Cleaned", Tone.Good, "You cleaned 2 items", "1 GB"));

        Assert.Equal("history", model.Current);
    }

    private static MainViewModel Scanned()
    {
        var settings = new AppSettingsStore(null);
        settings.Update(s => s with { WelcomeDone = true });
        var model = new MainViewModel(new SampleBackend(), settings);
        model.Scan.Show(new ScanResult(SampleData.Findings, SampleData.Report), SampleData.Changes, SampleData.Now);
        return model;
    }
}
