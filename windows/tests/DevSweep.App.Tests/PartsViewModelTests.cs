using DevSweep.App.ViewModels;
using DevSweep.App.ViewModels.Sample;
using DevSweep.App.ViewModels.Settings;
using DevSweep.App.ViewModels.Text;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Scanning;
using Xunit;

namespace DevSweep.App.Tests;

/// <summary>Items with parts (an editor's data, one part per project): defaults, the inspector's and Review's words, and what gets cleaned.</summary>
public sealed class PartsViewModelTests
{
    private const string Missing = "vscode-workspaces-missing:missing";
    private const string Idle = "cursor-workspaces-idle:idle";

    [Theory]
    [InlineData(4, 4, "All 4 projects selected")]
    [InlineData(1, 1, "1 project selected")]
    [InlineData(2, 4, "2 of 4 projects selected")]
    [InlineData(1, 4, "1 of 4 projects selected")]
    [InlineData(0, 4, "No projects selected, so nothing here is cleaned")]
    public void The_picker_says_how_many_are_ticked(int chosen, int total, string label)
        => Assert.Equal(label, PartLabels.Picker(chosen, total, "projects"));

    [Fact]
    public void The_inspector_lists_the_parts_and_says_whether_they_start_ticked()
    {
        MainViewModel model = Scanned();
        FindingViewModel missing = model.CleanUp.All.Single(f => f.Id == Missing);
        FindingViewModel idle = model.CleanUp.All.Single(f => f.Id == Idle);

        Assert.Equal("3 projects", missing.PartsHeading);
        Assert.Equal("All are selected. Untick any you want to keep in Review.", missing.PartsNote);
        Assert.Equal("None is selected. Tick the ones to remove in Review.", idle.PartsNote);
        Assert.Equal(missing.Finding.Size, missing.Parts.Sum(p => p.Size));
        Assert.Equal(CleanupKind.Leftovers, missing.Kind);
        Assert.Equal(CleanupKind.OldVersions, idle.Kind);
    }

    [Fact]
    public void Defaults_apply_once_and_a_new_scan_never_ticks_again_what_was_unticked()
    {
        MainViewModel model = Scanned();
        PartChoices parts = model.CleanUp.Parts;
        Finding missing = model.Scan.Findings.Single(f => f.Id == Missing);
        Finding idle = model.Scan.Findings.Single(f => f.Id == Idle);
        Assert.Equal(missing.Paths, parts.Selected(missing)!);
        Assert.Empty(parts.Selected(idle)!);

        parts.Set(missing.Parts[0], false);
        parts.Set(idle.Parts[1], true);
        model.Scan.Show(new ScanResult(SampleData.Findings, SampleData.Report), SampleData.Changes, SampleData.Now);

        Assert.Equal([missing.Parts[1].Path, missing.Parts[2].Path], parts.Selected(missing)!);
        Assert.Equal([idle.Parts[1].Path], parts.Selected(idle)!);
        Assert.Null(parts.Selected(model.Scan.Findings.Single(f => f.Id == "npm-cache")));
    }

    [Fact]
    public async Task Review_follows_the_ticks_and_cleans_only_the_ticked_parts()
    {
        MainViewModel model = Scanned();
        FindingViewModel missing = model.CleanUp.All.Single(f => f.Id == Missing);
        FindingViewModel idle = model.CleanUp.All.Single(f => f.Id == Idle);
        missing.IsSelected = true;
        idle.IsSelected = true;
        Assert.EndsWith(SizeLabels.Size(missing.Finding.Size), model.CleanUp.SelectionText, StringComparison.Ordinal);

        ReviewViewModel review = model.Review;
        await review.OpenAsync([new PlannedAction(missing.Finding, missing.ChosenAction), new PlannedAction(idle.Finding, idle.ChosenAction)]);
        Assert.Equal(ReviewStage.Ready, review.Stage);
        ReviewRow idleRow = review.Groups.SelectMany(g => g.Rows).Single(r => r.Item.Finding.Id == Idle);
        Assert.Equal("No projects selected, so nothing here is cleaned", idleRow.Parts!.Label);
        Assert.True(idleRow.Item.Skipped);
        Assert.Equal("All 3 projects selected", review.Groups.SelectMany(g => g.Rows).Single(r => r.Item.Finding.Id == Missing).Parts!.Label);
        Assert.Equal("Clean 1 item", review.CleanLabel);

        string kept = missing.Finding.Parts[0].Path;
        await review.SetPartAsync(Missing, kept, false);
        await review.SetPartAsync(Idle, idle.Finding.Parts[0].Path, true);

        ReviewRow missingRow = review.Groups.SelectMany(g => g.Rows).Single(r => r.Item.Finding.Id == Missing);
        Assert.Equal("2 of 3 projects selected", missingRow.Parts!.Label);
        Assert.Equal(SizeLabels.Size(missing.Finding.Parts[1].Size + missing.Finding.Parts[2].Size), missingRow.SizeText);
        Assert.Equal("1 of 2 projects selected", review.Groups.SelectMany(g => g.Rows).Single(r => r.Item.Finding.Id == Idle).Parts!.Label);
        Assert.Equal("Clean 2 items", review.CleanLabel);
        Assert.DoesNotContain(kept, review.CommandsText, StringComparison.OrdinalIgnoreCase);
        Assert.False(model.CleanUp.Parts.IsIncluded(missing.Finding.Parts[0]));

        await review.CleanAsync();
        ActionOutcome cleaned = review.Outcomes.Single(o => o.Outcome.Finding.Id == Missing).Outcome;
        Assert.DoesNotContain(cleaned.Items, i => i.Original == kept);
        Assert.Equal(2, cleaned.Items.Count);
        Assert.Equal(["old-web-prototype", "Untitled workspace"], cleaned.Items.Select(i => i.Title));
        Assert.Equal(idle.Finding.Parts[0].Path, Assert.Single(review.Outcomes.Single(o => o.Outcome.Finding.Id == Idle).Outcome.Items).Original);
    }

    [Fact]
    public async Task Select_none_skips_the_item_and_select_all_brings_it_back()
    {
        MainViewModel model = Scanned();
        FindingViewModel missing = model.CleanUp.All.Single(f => f.Id == Missing);
        ReviewViewModel review = model.Review;
        await review.OpenAsync([new PlannedAction(missing.Finding, missing.ChosenAction)]);

        await review.SetAllPartsAsync(Missing, false);
        Assert.Empty(review.Runnable);
        Assert.Equal("Nothing to clean", review.CleanLabel);
        Assert.Equal("—", review.Groups.Single().Rows.Single().SizeText);

        review.SetPartsExpanded(Missing, false);
        await review.SetAllPartsAsync(Missing, true);
        PartPicker picker = review.Groups.Single().Rows.Single().Parts!;
        Assert.False(picker.IsExpanded);
        Assert.True(picker.AllChosen);
        Assert.Null(Assert.Single(review.Runnable).ForeignPart);
        Assert.Equal(3, review.Runnable[0].SelectedParts!.Count);
    }

    [Fact]
    public async Task An_agent_project_is_one_part_and_ticking_it_cleans_all_its_files()
    {
        MainViewModel model = Scanned();
        FindingViewModel claude = model.CleanUp.All.Single(f => f.Id == "claude-code-history-missing:missing");
        FindingViewModel agy = model.CleanUp.All.Single(f => f.Id == "antigravity-conversations-idle:idle");
        FindingViewModel vm = model.CleanUp.All.Single(f => f.Id == "claude-desktop-vm");
        Assert.Equal("2 projects", claude.PartsHeading);
        Assert.Equal(CleanupKind.Leftovers, claude.Kind);
        Assert.Equal(CleanupKind.OldVersions, agy.Kind);
        Assert.Equal(claude.Finding.Paths.Count, claude.Finding.Parts.Sum(p => p.AllPaths.Count));
        Assert.All(vm.Finding.Actions, a => Assert.Equal(CleanActionKind.Manual, a.Kind));

        ReviewViewModel review = model.Review;
        await review.OpenAsync([new PlannedAction(agy.Finding, agy.ChosenAction)]);
        Assert.Empty(review.Runnable);
        FindingPart part = agy.Finding.Parts[1];
        await review.SetPartAsync(agy.Id, part.Path, true);

        PlannedAction plan = Assert.Single(review.Runnable);
        Assert.Equal(part.AllPaths.Order(StringComparer.Ordinal), plan.ChosenPaths.Order(StringComparer.Ordinal));
        Assert.Equal(part.Size, plan.ChosenSize);
        Assert.DoesNotContain(agy.Finding.Parts[0].AllPaths[1], review.CommandsText, StringComparison.OrdinalIgnoreCase);
        await review.CleanAsync();
        Assert.All(review.Outcomes.Single().Outcome.Items, i => Assert.Equal(part.Title, i.Title));
        model.CleanUp.Parts.Set(part, false);
    }

    [Fact]
    public async Task A_browser_cache_is_one_item_with_a_ticked_part_per_profile()
    {
        MainViewModel model = Scanned();
        FindingViewModel chrome = model.CleanUp.All.Single(f => f.Id == "chrome-cache");
        FindingViewModel edge = model.CleanUp.All.Single(f => f.Id == "edge-cache");
        Assert.Equal("3 profiles", chrome.PartsHeading);
        Assert.Equal("All are selected. Untick any you want to keep in Review.", chrome.PartsNote);
        Assert.Equal(["Alex", "Work", "Old test"], chrome.Finding.Parts.Select(p => p.Title));
        Assert.Equal(chrome.Finding.Size, chrome.Finding.Parts.Sum(p => p.Size));
        Assert.Equal(chrome.Finding.Paths.Count, chrome.Finding.Parts.Sum(p => p.AllPaths.Count));
        Assert.Equal(5, chrome.Locations.Count);

        ReviewViewModel review = model.Review;
        await review.OpenAsync([new PlannedAction(chrome.Finding, chrome.ChosenAction), new PlannedAction(edge.Finding, edge.ChosenAction)]);
        Assert.Equal("All 3 profiles selected", review.Groups.SelectMany(g => g.Rows).Single(r => r.Item.Finding.Id == "chrome-cache").Parts!.Label);
        FindingPart work = edge.Finding.Parts[1];
        await review.SetPartAsync(edge.Id, work.Path, false);

        Assert.Equal("1 of 2 profiles selected", review.Groups.SelectMany(g => g.Rows).Single(r => r.Item.Finding.Id == "edge-cache").Parts!.Label);
        PlannedAction plan = Assert.Single(review.Runnable); // Chrome is running in the sample, so only Edge can be cleaned.
        Assert.Equal(edge.Finding.Parts[0].AllPaths, plan.ChosenPaths);
        Assert.DoesNotContain(work.Path, review.CommandsText, StringComparison.OrdinalIgnoreCase);
        await review.SetPartAsync(edge.Id, work.Path, true);
    }

    [Fact]
    public void The_old_claude_code_versions_sample_counts_its_three_folders()
    {
        FindingViewModel versions = Scanned().CleanUp.All.Single(f => f.Id == "claude-code-old-versions:claude");
        Assert.Equal(3, versions.Locations.Count);
        Assert.Equal(versions.Finding.Size, versions.Finding.PathSizes.Sum());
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
