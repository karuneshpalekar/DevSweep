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
