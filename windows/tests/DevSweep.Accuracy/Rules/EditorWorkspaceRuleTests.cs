using DevSweep.Core.Cleaning;
using DevSweep.Core.Inventory.Collectors;
using DevSweep.Core.Packs.Detectors;
using DevSweep.Core.Rules;
using DevSweep.Core.Scanning;
using Microsoft.Win32;
using Xunit;

namespace DevSweep.Accuracy.Rules;

/// <summary>
/// An editor's data for deleted and idle projects (Mac 63-editor-workspaces.yml) on a fake profile: one item for projects
/// whose folder is gone (every project ticked), one for projects not opened in 90 days (none ticked), remote workspaces and
/// recently opened projects never offered, readable names, and nothing while the editor isn't installed.
/// </summary>
public sealed class EditorWorkspaceRuleTests(ITestOutputHelper output) : IDisposable
{
    private const long Mb = 1024 * 1024;
    private static readonly string[] MissingHashes = ["c3", "d4", "f6", "g7"];
    private readonly MachineFixture _machine = PackPathRuleTests.Windows(new MachineFixture("editor-workspaces"));

    public void Dispose() => _machine.Dispose();

    private string Storage => Path.Join(_machine.Roaming, "Cursor", "User", "workspaceStorage");

    private string Src => Path.Join(_machine.Profile, "src");

    [Fact]
    public async Task Deleted_projects_are_one_item_with_every_project_ticked()
    {
        SetUpProjects();
        Install("Cursor");

        ScanResult result = await _machine.ScanAsync([Category.IdeVersions, Category.Leftovers]);
        Log(result);

        Finding missing = Assert.Single(result.Findings, f => f.RuleId == "cursor-workspaces-missing");
        Assert.Equal("Cursor data for deleted projects", missing.Title);
        Assert.Equal(Risk.Leftover, missing.Risk);
        Assert.Equal(["deleted", "my app", "team", "Untitled workspace"], missing.Parts.Select(p => p.Title));
        Assert.All(missing.Parts, p => Assert.True(p.SelectedByDefault));
        Assert.All(missing.Parts, p => Assert.Equal(WorkspaceStorageDetector.PartKind, p.Kind));
        Assert.Equal(
            MissingHashes.Select(h => Path.Join(Storage, h)).Order(StringComparer.OrdinalIgnoreCase),
            missing.Paths.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Contains("no longer on this PC · last opened", missing.Parts[0].Subtitle, StringComparison.Ordinal);
        Assert.StartsWith(Path.Join(Src, "my app"), missing.Parts.Single(p => p.Title == "my app").Subtitle, StringComparison.Ordinal);
        Assert.Equal(missing.Size, missing.Parts.Sum(p => p.Size));
        Assert.All(missing.Parts, p => Assert.InRange(p.Size, 6 * Mb, 7 * Mb));
        Assert.Contains(missing.Checks, c => c.Text.Contains("left alone", StringComparison.Ordinal));
        Assert.Equal([CleanActionKind.Trash], missing.Actions.Select(a => a.Kind));
        Assert.Contains("Cursor", missing.Explanation!.What, StringComparison.Ordinal);

        // Remote workspaces and projects that are still here are never in the deleted item.
        Assert.DoesNotContain(result.Findings.SelectMany(f => f.Paths), p => p.EndsWith("e5", StringComparison.Ordinal));
        Assert.DoesNotContain(missing.Paths, p => p.EndsWith("a1", StringComparison.Ordinal) || p.EndsWith("b2", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Projects_not_opened_lately_start_unticked_and_recent_ones_are_left_alone()
    {
        SetUpProjects();
        Install("Cursor");

        ScanResult result = await _machine.ScanAsync([Category.IdeVersions, Category.Leftovers]);

        Finding idle = Assert.Single(result.Findings, f => f.RuleId == "cursor-workspaces-idle");
        Assert.Equal([Path.Join(Storage, "b2")], idle.Paths);
        Assert.Equal(Risk.HoldsData, idle.Risk);
        FindingPart part = Assert.Single(idle.Parts);
        Assert.Equal("old-but-here", part.Title);
        Assert.False(part.SelectedByDefault);
        Assert.InRange(part.Size, 25 * Mb, 26 * Mb);
        Assert.Contains("last opened 6 months ago", part.Subtitle, StringComparison.Ordinal);
        Assert.Contains(idle.Checks, c => c.Status == CheckStatus.Warning && c.Text.Contains("AI chat history", StringComparison.Ordinal));
        Assert.Contains("90 days", idle.Explanation!.What, StringComparison.Ordinal);
        Assert.DoesNotContain(result.Findings.SelectMany(f => f.Paths), p => p.EndsWith("a1", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Nothing_is_offered_while_the_editor_isnt_installed()
    {
        SetUpProjects();

        ScanResult result = await _machine.ScanAsync([Category.IdeVersions]);

        Assert.DoesNotContain(result.Findings, f => f.RuleId.StartsWith("cursor-workspaces", StringComparison.Ordinal));
        Assert.Contains(result.Report.Checks.Single(c => c.Id == "cursor-workspaces-missing").Notes, n => n.Contains("isn't installed", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_chat_database_is_only_explained_never_removed()
    {
        MachineFixture.Allocate(Path.Join(_machine.Roaming, "Cursor", "User", "globalStorage", "state.vscdb"), 520 * Mb);
        Install("Cursor");

        ScanResult result = await _machine.ScanAsync([Category.IdeVersions]);

        Finding state = Assert.Single(result.Findings, f => f.RuleId == "cursor-global-state");
        Assert.Equal([CleanActionKind.Manual], state.Actions.Select(a => a.Kind));
        Assert.Equal("Open Cursor", state.Actions[0].DisplayLabel);
        Assert.Empty(state.Parts);
    }

    /// <summary>
    /// a1: exists, opened 2 days ago. b2: exists, 200 days. c3: deleted. d4: a deleted .code-workspace (workspace key).
    /// e5: an SSH workspace. f6: a deleted folder with a space in its name. g7: an untitled workspace whose file is gone.
    /// </summary>
    private void SetUpProjects()
    {
        string alive = Directory.CreateDirectory(Path.Join(Src, "alive")).FullName;
        string old = Directory.CreateDirectory(Path.Join(Src, "old-but-here")).FullName;
        Entry("a1", FileUri(alive), daysAgo: 2, 6 * Mb);
        Entry("b2", FileUri(old), daysAgo: 200, 25 * Mb);
        Entry("c3", FileUri(Path.Join(Src, "deleted")), daysAgo: 5, 6 * Mb);
        Entry("d4", FileUri(Path.Join(Src, "team.code-workspace")), daysAgo: 400, 6 * Mb, key: "workspace");
        Entry("e5", "vscode-remote://ssh-remote%2Bbox/home/me/app", daysAgo: 300, 30 * Mb);
        Entry("f6", FileUri(Path.Join(Src, "my app")), daysAgo: 30, 6 * Mb);
        Entry("g7", FileUri(Path.Join(_machine.Roaming, "Cursor", "Workspaces", "1729501234", "workspace.json")), daysAgo: 60, 6 * Mb, key: "workspace");
    }

    /// <summary>A workspace-storage folder for <paramref name="uri"/>, last written <paramref name="daysAgo"/> days ago.</summary>
    private void Entry(string hash, string uri, int daysAgo, long bytes, string key = "folder")
    {
        string dir = Path.Join(Storage, hash);
        MachineFixture.Write(Path.Join(dir, "workspace.json"), $$"""{"{{key}}":"{{uri}}"}""");
        MachineFixture.Allocate(Path.Join(dir, "state.vscdb"), bytes);
        MachineFixture.Write(Path.Join(dir, "chatSessions", "s.json"), "{}");
        MachineFixture.Age(dir, DateTime.UtcNow.AddDays(-daysAgo));
    }

    /// <summary>The URI VS Code writes: <c>file:///c%3A/Users/x/my%20app</c>.</summary>
    private static string FileUri(string path)
        => "file:///" + char.ToLowerInvariant(path[0]) + "%3A" + string.Join('/', path[2..].Split('\\').Select(System.Uri.EscapeDataString));

    private void Install(string displayName)
        => _machine.Registry.Set(RegistryHive.CurrentUser, RegistryView.Registry64,
            UninstallCollector.KeyPath + @"\" + displayName.Replace(' ', '_'), ("DisplayName", displayName));

    private void Log(ScanResult result)
    {
        foreach (Finding finding in result.Findings)
        {
            output.WriteLine($"{finding.RuleId}: {finding.Title} ({finding.Size:N0}) [{string.Join("; ", finding.Parts.Select(p => $"{p.Title} {p.Size:N0} {p.Subtitle}"))}]");
        }
    }
}
