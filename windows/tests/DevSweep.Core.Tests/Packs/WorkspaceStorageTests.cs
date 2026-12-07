using DevSweep.Core.Cleaning;
using DevSweep.Core.Packs.Detectors;
using DevSweep.Core.Platform;
using DevSweep.Core.Platform.Recycling;
using DevSweep.Core.Review;
using DevSweep.Core.Safety;
using DevSweep.Core.Scanning;
using Xunit;

namespace DevSweep.Core.Tests.Packs;

/// <summary>Reading an editor's workspace.json, naming projects, and parts on findings and plans.</summary>
public sealed class WorkspaceStorageTests
{
    [Theory]
    [InlineData("file:///c%3A/Users/x/proj", @"C:\Users\x\proj")]
    [InlineData("file:///d%3A/src/my%20app", @"D:\src\my app")]
    [InlineData("file:///C:/Work/api/", @"C:\Work\api")]
    [InlineData("FILE:///e%3a/a%2Bb/c%23d", @"E:\a+b\c#d")]
    [InlineData("file:///c%3A/Users/x/team.code-workspace", @"C:\Users\x\team.code-workspace")]
    [InlineData("file:///c%3A", @"C:\")]
    public void File_uris_become_windows_paths(string uri, string path)
        => Assert.Equal(path, WorkspaceStorageDetector.LocalPath(uri));

    [Theory]
    [InlineData("vscode-remote://ssh-remote%2Bbox/home/me/app")]
    [InlineData("vscode-remote://wsl%2BUbuntu/home/me/app")]
    [InlineData("vscode-vfs://github/org/repo")]
    [InlineData("file://server/share/proj")]
    [InlineData("file:///home/me/app")]
    [InlineData("https://example.com/x")]
    [InlineData("")]
    public void Anything_but_a_local_path_is_left_alone(string uri)
        => Assert.Null(WorkspaceStorageDetector.LocalPath(uri));

    [Fact]
    public void Workspace_json_names_a_folder_or_a_workspace_file()
    {
        Assert.Equal(@"C:\src\api", WorkspaceStorageDetector.Project("""{"folder":"file:///c%3A/src/api"}"""));
        Assert.Equal(@"C:\src\team.code-workspace", WorkspaceStorageDetector.Project("""{"workspace":"file:///c%3A/src/team.code-workspace"}"""));
        Assert.Null(WorkspaceStorageDetector.Project("""{"folder":"vscode-remote://ssh-remote%2Bbox/srv/app"}"""));
        Assert.Null(WorkspaceStorageDetector.Project("""{"other":1}"""));
        Assert.Null(WorkspaceStorageDetector.Project("not json"));
        Assert.Null(WorkspaceStorageDetector.Project("[]"));
    }

    [Theory]
    [InlineData(@"C:\src\payments-api", "payments-api")]
    [InlineData(@"C:\src\team.code-workspace", "team")]
    [InlineData(@"C:\Users\x\AppData\Roaming\Code\Workspaces\1729501234\workspace.json", "Untitled workspace")]
    [InlineData(@"C:\", @"C:\")]
    public void Projects_get_readable_names(string project, string name)
        => Assert.Equal(name, WorkspaceStorageDetector.ProjectName(project));

    [Fact]
    public void Parts_take_the_measured_sizes_and_drop_paths_that_are_gone()
    {
        IReadOnlyList<FindingPart> parts =
        [
            new(@"C:\s\a", "a", "", 0, "parts"),
            new(@"C:\s\b", "b", "", 0, "parts", SelectedByDefault: false),
            new(@"C:\s\c", "c", "", 0, "parts"),
        ];

        IReadOnlyList<FindingPart> measured = FindingParts.Measured(parts, [@"C:\s\a", @"C:\S\C\"], [10, 30], "projects");

        Assert.Equal(["a", "c"], measured.Select(p => p.Title));
        Assert.Equal([10L, 30L], measured.Select(p => p.Size));
        Assert.All(measured, p => Assert.Equal("projects", p.Kind));
    }

    [Fact]
    public void A_plan_cleans_only_the_ticked_parts_and_says_so()
    {
        Finding finding = WithParts();
        var all = new PlannedAction(finding, new CleanAction(CleanActionKind.Trash));
        var some = all with { SelectedParts = [@"C:\s\c", @"C:\s\a"] };
        var none = all with { SelectedParts = [] };
        var foreign = all with { SelectedParts = [@"C:\s\a", @"C:\Windows"] };

        Assert.Equal(finding.Paths, all.ChosenPaths);
        Assert.Equal(60, all.ChosenSize);
        Assert.Equal([@"C:\s\a", @"C:\s\c"], some.ChosenPaths);
        Assert.Equal(40, some.ChosenSize);
        Assert.True(none.NothingChosen);
        Assert.Equal(0, none.ChosenSize);
        Assert.Equal(@"C:\Windows", foreign.ForeignPart);
        Assert.Null(some.ForeignPart);
    }

    [Fact]
    public void Review_skips_an_item_with_no_parts_ticked_and_refuses_a_foreign_path()
    {
        Finding finding = WithParts();
        var planner = new ReviewPlanner(new AllowAll());
        ReviewPlan plan = planner.Prepare(
        [
            new PlannedAction(finding, new CleanAction(CleanActionKind.Trash), [@"C:\s\b"]),
            new PlannedAction(finding with { Id = "x:2" }, new CleanAction(CleanActionKind.Trash), []),
            new PlannedAction(finding with { Id = "x:3" }, new CleanAction(CleanActionKind.Trash), [@"C:\Windows"]),
        ], TestContext.Current.CancellationToken);

        ReviewItem picked = plan.Items[0];
        Assert.Equal(ReviewOutcome.RecycleBin, picked.Outcome);
        Assert.Single(picked.Commands);
        Assert.Contains(@"C:\s\b", picked.Commands[0], StringComparison.Ordinal);
        Assert.Equal(20, picked.Bytes);

        ReviewItem skipped = plan.Items[1];
        Assert.True(skipped.Skipped);
        Assert.Empty(skipped.Commands);
        Assert.Equal(0, skipped.Bytes);
        Assert.Equal(ReviewOutcome.Blocked, plan.Items[2].Outcome);

        PlannedAction runnable = Assert.Single(plan.Runnable);
        Assert.Equal([@"C:\s\b"], runnable.SelectedParts);
    }

    private static Finding WithParts() => new()
    {
        Id = "x:1",
        Title = "Editor data",
        Risk = Risk.Leftover,
        Paths = [@"C:\s\a", @"C:\s\b", @"C:\s\c"],
        PathSizes = [10, 20, 30],
        Size = 60,
        FreeableBytes = 60,
        Parts =
        [
            new(@"C:\s\a", "a", "", 10, "projects"),
            new(@"C:\s\b", "b", "", 20, "projects"),
            new(@"C:\s\c", "c", "", 30, "projects"),
        ],
    };

    private sealed class AllowAll : IReviewProbe
    {
        public SafetyVerdict Check(string path) => SafetyVerdict.Allow(path);

        public RecycleAssessment AssessRecycle(string path)
            => new(path, RecycleVerdict.Recyclable, "Fits.", 1, 1L << 30, DriveKind.Fixed);

        public string? QuarantineRoot(string path, out string reason)
        {
            reason = string.Empty;
            return null;
        }

        public LockReport Locks(string path) => new([], 10, false);

        public IReadOnlyList<string> Running(IReadOnlyList<string> names) => [];
    }
}
