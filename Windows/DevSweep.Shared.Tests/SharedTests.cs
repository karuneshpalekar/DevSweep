using System.Text.Json;
using System.Text.Json.Nodes;
using DevSweep;
using Xunit;

/// <summary>
/// The Windows app's side of the conversation with devsweep.exe. The sample is
/// real output of <c>devsweep scan --json-full</c> from a test home folder.
/// </summary>
public class SharedTests
{
    static ScanResult Sample() => DevSweepCli.ParseScan(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "sample-scan.json")));

    [Fact]
    public void ReadsARealScan()
    {
        var scan = Sample();
        Assert.Equal(4, scan.Findings.Count);
        Assert.True(scan.TotalSize > 0);
        var uv = scan.Findings.Single(f => f.RuleId == "uv-cache");
        Assert.Equal("rebuilds", uv.Risk);
        Assert.Equal("Rebuilds itself", uv.RiskInfo.Title);
        Assert.False(string.IsNullOrEmpty(uv.Explanation.What));
        Assert.Contains(uv.Actions, a => a.Kind == "command");
        var emulator = scan.Findings.Single(f => f.RuleId == "android-emulators");
        Assert.Equal("Move to Recycle Bin", emulator.DefaultAction!.DisplayLabel);
        Assert.All(scan.Findings, f => Assert.Equal(JsonValueKind.Object, f.Raw.ValueKind));
    }

    [Fact]
    public void GroupsSafestFirst()
    {
        var groups = FindingGroup.Of(Sample().Findings);
        Assert.Equal(new[] { "rebuilds", "oldVersion", "holdsData" }, groups.Select(g => g.Risk.Key));
        Assert.StartsWith("Rebuilds itself · 2 items · ", groups[0].Header);
    }

    [Fact]
    public void PlanSendsEachFindingBackUnchanged()
    {
        var scan = Sample();
        var plan = new Plan();
        var uv = scan.Findings.Single(f => f.RuleId == "uv-cache");
        plan.Add(uv, uv.Actions.Single(a => a.Kind == "delete"));
        var json = JsonNode.Parse(plan.ToJson())!.AsArray();
        var item = json.Single()!.AsObject();
        Assert.True(JsonNode.DeepEquals(JsonNode.Parse(uv.Raw.GetRawText()), item["finding"]), "the finding goes back as it came");
        Assert.Equal("delete", item["action"]!["kind"]!.GetValue<string>());
        Assert.Null(item["action"]!["command"]);
        Assert.Empty(item["excludedParts"]!.AsArray());
    }

    [Fact]
    public void PlanRefusesActionsTheFindingDoesntOffer()
    {
        var emulator = Sample().Findings.Single(f => f.RuleId == "android-emulators");
        Assert.Throws<ArgumentException>(() => new Plan().Add(emulator, new CleanAction { Kind = "delete" }));
    }

    [Fact]
    public void PlanSizeLeavesOutUntickedParts()
    {
        var f = new Finding
        {
            Id = "chrome:profiles", Size = 300, Actions = { new CleanAction { Kind = "delete" } },
            Parts = new() { new FindingPart { Path = "/a", Size = 100 }, new FindingPart { Path = "/b", Size = 200 } },
        };
        var plan = new Plan();
        plan.Add(f, excludedParts: new[] { "/b" });
        Assert.Equal(100, plan.Size);
    }

    [Theory]
    [InlineData(999, "1 KB")]
    [InlineData(1_500_000, "1.5 MB")]
    [InlineData(120_000_000, "120 MB")]
    [InlineData(2_340_000_000, "2.3 GB")]
    public void SizesReadLikeTheMacApp(long bytes, string text) => Assert.Equal(text, Sizes.Format(bytes));
}

public class UpdateTests
{
    [Theory]
    [InlineData("v1.0.0", "0.9.9", true)]
    [InlineData("0.10.0", "0.9.9", true)]
    [InlineData("1.0", "1.0.0", false)]
    [InlineData("v1.2.0-beta.1", "1.1.9", true)]
    [InlineData("0.9.8", "0.9.9", false)]
    public void ComparesVersions(string candidate, string current, bool newer) =>
        Assert.Equal(newer, Updates.IsNewer(candidate, current));

    [Fact]
    public void FindsTheWindowsDownload()
    {
        var json = """
        {"tag_name":"v1.0.0","html_url":"https://github.com/karuneshpalekar/DevSweep/releases/tag/v1.0.0",
         "assets":[{"name":"DevSweep-1.0.0.dmg","browser_download_url":"https://x/mac.dmg"},
                   {"name":"DevSweep-1.0.0-windows-x64-setup.exe","browser_download_url":"https://x/win.exe"}]}
        """;
        var r = Updates.ParseRelease(json)!;
        Assert.Equal("v1.0.0", r.Version);
        Assert.Equal("https://x/win.exe", r.WindowsDownload);
    }

    [Fact]
    public void PrefersTheInstallerOverTheZips()
    {
        var json = """
        {"tag_name":"v0.10.0","html_url":"https://github.com/karuneshpalekar/DevSweep/releases/tag/v0.10.0",
         "assets":[{"name":"devsweep-0.10.0-windows-x64.zip","browser_download_url":"https://x/cli.zip"},
                   {"name":"devsweep-0.10.0-windows-x64.zip.sha256","browser_download_url":"https://x/cli.sha"},
                   {"name":"DevSweep-0.10.0-windows-x64.zip","browser_download_url":"https://x/app.zip"},
                   {"name":"DevSweep-0.10.0-windows-x64-setup.exe","browser_download_url":"https://x/setup.exe"},
                   {"name":"DevSweep-0.10.0.dmg","browser_download_url":"https://x/mac.dmg"}]}
        """;
        Assert.Equal("https://x/setup.exe", Updates.ParseRelease(json)!.WindowsDownload);
    }
}
