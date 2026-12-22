using System.Text.Json;
using System.Text.Json.Serialization;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Packs.Detectors;
using Xunit;

namespace DevSweep.Core.Tests.Cleaning;

/// <summary>P16: choosing parts without Review (<c>devsweep clean --part / --all-parts</c>), the scan's part lines and the JSON shape.</summary>
public sealed class PartSelectionTests
{
    private const long Mb = 1024 * 1024;
    private const string UserData = @"C:\Users\a\AppData\Local\Google\Chrome\User Data";

    private static Finding Chrome() => new()
    {
        Id = "chrome-cache:profiles",
        RuleId = "chrome-cache",
        Title = "Chrome cache",
        Risk = Risk.Rebuilds,
        Paths = [$@"{UserData}\Default\Cache", $@"{UserData}\Default\Code Cache", $@"{UserData}\Profile 1\Cache", $@"{UserData}\Profile 2\Cache"],
        Size = 90 * Mb,
        Parts =
        [
            new FindingPart($@"{UserData}\Default\Cache", "Alex", "the profile Chrome opens with", 50 * Mb, "profiles", Also: [$@"{UserData}\Default\Code Cache"]),
            new FindingPart($@"{UserData}\Profile 1\Cache", "Work", "alex@work.example", 30 * Mb, "profiles"),
            new FindingPart($@"{UserData}\Profile 2\Cache", "Testing", "used 3 months ago", 10 * Mb, "profiles", SelectedByDefault: false),
        ],
        Actions = [new CleanAction(CleanActionKind.Delete)],
    };

    private static Finding Npm() => new()
    {
        Id = "npm-cache",
        RuleId = "npm-cache",
        Title = "npm cache",
        Risk = Risk.Rebuilds,
        Paths = [@"C:\Users\a\AppData\Local\npm-cache"],
        Size = 5 * Mb,
    };

    [Fact]
    public void Without_part_options_the_parts_ticked_by_default_are_chosen()
    {
        Finding chrome = Chrome();
        PartChoice choice = PartSelection.Choose([chrome, Npm()], [], allParts: false);

        Assert.Empty(choice.Problems);
        Assert.Equal([chrome.Parts[0].Path, chrome.Parts[1].Path], choice.For(chrome));
        Assert.Null(choice.For(Npm()));
        Assert.Equal(80 * Mb, chrome.SizeOf([.. choice.For(chrome)!]));
    }

    [Fact]
    public void All_parts_chooses_every_part_including_unticked_ones()
    {
        Finding chrome = Chrome();
        Assert.Equal(chrome.Parts.Select(p => p.Path), PartSelection.Choose([chrome], [], allParts: true).For(chrome));
        Assert.Single(PartSelection.Choose([chrome], ["Work"], allParts: true).Problems);
    }

    [Fact]
    public void Parts_are_chosen_by_name_ignoring_case_or_by_path_and_kept_in_the_findings_order()
    {
        Finding chrome = Chrome();
        PartChoice choice = PartSelection.Choose([chrome], ["testing", $@"{UserData}\Default\Code Cache\"], allParts: false);

        Assert.Empty(choice.Problems);
        Assert.Equal([chrome.Parts[0].Path, chrome.Parts[2].Path], choice.For(chrome));

        // The cleaner then removes the chosen parts with all their folders, and nothing else.
        var plan = new PlannedAction(chrome, chrome.Actions[0], choice.For(chrome));
        Assert.Equal([$@"{UserData}\Default\Cache", $@"{UserData}\Default\Code Cache", $@"{UserData}\Profile 2\Cache"], plan.ChosenPaths);
        Assert.Null(plan.ForeignPart);
    }

    [Fact]
    public void An_unknown_or_ambiguous_name_is_a_problem()
    {
        Finding chrome = Chrome();
        PartChoice unknown = PartSelection.Choose([chrome], ["Personal"], allParts: false);
        string problem = Assert.Single(unknown.Problems);
        Assert.Contains("no part called \"Personal\"", problem, StringComparison.Ordinal);
        Assert.Contains("Chrome cache: Alex, Work, Testing", problem, StringComparison.Ordinal);

        Finding twins = chrome with { Parts = [chrome.Parts[0], chrome.Parts[1] with { Title = "Alex" }] };
        string ambiguous = Assert.Single(PartSelection.Choose([twins], ["alex"], allParts: false).Problems);
        Assert.Contains("matches 2 profiles of Chrome cache", ambiguous, StringComparison.Ordinal);

        string whole = Assert.Single(PartSelection.Choose([Npm()], ["x"], allParts: false).Problems);
        Assert.Contains("npm cache is cleaned as a whole", whole, StringComparison.Ordinal);
    }

    [Fact]
    public void A_name_matching_one_finding_leaves_the_others_with_nothing_chosen()
    {
        Finding chrome = Chrome();
        Finding edge = chrome with
        {
            Id = "edge-cache:profiles",
            Title = "Microsoft Edge cache",
            Parts = [new FindingPart(@"C:\Edge\Default\Cache", "Personal", string.Empty, Mb, "profiles")],
            Paths = [@"C:\Edge\Default\Cache"],
        };
        PartChoice choice = PartSelection.Choose([chrome, edge], ["Work"], allParts: false);

        Assert.Empty(choice.Problems);
        Assert.Equal([chrome.Parts[1].Path], choice.For(chrome));
        Assert.Empty(choice.For(edge)!);
        Assert.True(new PlannedAction(edge, edge.Actions[0], choice.For(edge)).NothingChosen);
    }

    [Fact]
    public void Findings_are_found_by_id_or_by_rule_id()
    {
        Finding chrome = Chrome();
        Finding npm = Npm();
        (IReadOnlyList<Finding> found, IReadOnlyList<string> problems) = FindingLookup.Find([chrome, npm], ["chrome-cache", "CHROME-CACHE:profiles", "npm-cache", "nope"]);

        Assert.Equal(["chrome-cache:profiles", "npm-cache"], found.Select(f => f.Id));
        Assert.Contains("\"nope\"", Assert.Single(problems), StringComparison.Ordinal);
    }

    [Fact]
    public void Scan_lines_show_each_part_ticked_or_not_with_its_size()
    {
        Finding chrome = Chrome();
        IReadOnlyList<string> lines = PartSelection.Lines(chrome);

        Assert.Equal(
        [
            "[x] Alex         50 MB  the profile Chrome opens with",
            "[x] Work         30 MB  alex@work.example",
            "[ ] Testing      10 MB  used 3 months ago",
        ], lines);
        Assert.StartsWith("[ ] Alex", PartSelection.Lines(chrome, [chrome.Parts[1].Path])[0], StringComparison.Ordinal);
        Assert.Empty(PartSelection.Lines(Npm()));
        Assert.Equal("2 of 3 profiles", PartSelection.Summary(chrome, [chrome.Parts[0].Path, chrome.Parts[1].Path]));
        Assert.Equal("all 3 profiles", PartSelection.Summary(chrome, null));
        Assert.Equal("no profiles", PartSelection.Summary(chrome, []));
        Assert.Equal("the whole item", PartSelection.Summary(Npm(), null));
    }

    [Fact]
    public void Scan_json_has_each_part_with_its_name_size_default_tick_and_other_folders()
    {
        string json = JsonSerializer.Serialize(Chrome(), PartsJsonContext.Default.Finding);
        using var doc = JsonDocument.Parse(json);
        JsonElement parts = doc.RootElement.GetProperty("parts");

        Assert.Equal(3, parts.GetArrayLength());
        JsonElement first = parts[0];
        Assert.Equal("Alex", first.GetProperty("title").GetString());
        Assert.Equal(50 * Mb, first.GetProperty("size").GetInt64());
        Assert.True(first.GetProperty("selectedByDefault").GetBoolean());
        Assert.Equal("profiles", first.GetProperty("kind").GetString());
        Assert.Equal($@"{UserData}\Default\Code Cache", first.GetProperty("also")[0].GetString());
        Assert.False(first.TryGetProperty("allPaths", out _));
        Assert.False(parts[2].GetProperty("selectedByDefault").GetBoolean());
    }

    [Fact]
    public void A_browser_profiles_subtitle_follows_the_mac()
    {
        ChromiumProfiles state = ChromiumProfiles.Parse(
            """{"profile":{"last_used":"Default","info_cache":{"Default":{"name":"Alex"},"Profile 1":{"name":"Work","user_name":"a@w.example","active_time":1767225600},"Profile 2":{"name":"Alex"}}}}""")!;
        var now = new DateTime(2026, 3, 1, 0, 0, 0, DateTimeKind.Utc);
        string[] names = ["Alex", "Work", "Alex"];

        Assert.Equal("Default · the profile Chrome opens with", BrowserCachesDetector.PartSubtitle("Chrome", "Default", state, names, now));
        Assert.Equal("a@w.example · used 59 days ago", BrowserCachesDetector.PartSubtitle("Chrome", "Profile 1", state, names, now));
        Assert.Equal("Profile 2", BrowserCachesDetector.PartSubtitle("Chrome", "Profile 2", state, names, now));
        Assert.Equal(string.Empty, BrowserCachesDetector.PartSubtitle("Chrome", "Guest Profile", state, names, now));
    }
}

/// <summary>The same options as the CLI's JSON (<c>CliJsonContext</c>), for the shape of a finding's parts.</summary>
[JsonSourceGenerationOptions(
    WriteIndented = true,
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(Finding))]
internal sealed partial class PartsJsonContext : JsonSerializerContext;
