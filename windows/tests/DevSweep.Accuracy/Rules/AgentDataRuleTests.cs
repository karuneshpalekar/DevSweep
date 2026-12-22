using System.Text;
using DevSweep.Accuracy.Projects;
using DevSweep.Core.Cleaning;
using DevSweep.Core.Inventory.Collectors;
using DevSweep.Core.Packs.Detectors;
using DevSweep.Core.Platform;
using DevSweep.Core.Platform.Quarantine;
using DevSweep.Core.Platform.Recycling;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Rules;
using DevSweep.Core.Safety;
using DevSweep.Core.Scanning;
using Microsoft.Win32;
using Xunit;

namespace DevSweep.Accuracy.Rules;

/// <summary>
/// What AI coding tools leave behind (Mac 3f47a67 and edc3959) on a fake profile on real NTFS: Antigravity 2 conversations and
/// Claude Code sessions for deleted and idle projects (one part per project covering all its files), Claude Code's memory never
/// offered nor removable, agent worktrees with real git (only clean, unlocked and pushed, checked again before removal), and the
/// Claude app's virtual machine shown with its size only.
/// </summary>
public sealed class AgentDataRuleTests(ITestOutputHelper output) : IDisposable
{
    private const long Mb = 1024 * 1024;
    private const string C1 = "aaaaaaaa-0000-0000-0000-000000000001";
    private const string C2 = "aaaaaaaa-0000-0000-0000-000000000002";
    private const string C3 = "aaaaaaaa-0000-0000-0000-000000000003";
    private const string C4 = "aaaaaaaa-0000-0000-0000-000000000004";
    private const string C5 = "aaaaaaaa-0000-0000-0000-000000000005";
    private const string C6 = "aaaaaaaa-0000-0000-0000-000000000006";
    private readonly MachineFixture _machine = PackPathRuleTests.Windows(new MachineFixture("agent-data"));

    public void Dispose() => _machine.Dispose();

    private string Src => Path.Join(_machine.Profile, "src");

    private string ClaudeProjects => Path.Join(_machine.Profile, ".claude", "projects");

    private string Antigravity => Path.Join(_machine.Profile, ".gemini", "antigravity");

    private string AgentProjects => Path.Join(_machine.Profile, ".gemini", "config", "projects");

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // ---- Claude Code ----

    [Fact]
    public async Task Claude_code_sessions_of_a_deleted_project_are_one_ticked_part_and_memory_is_never_offered()
    {
        string gone = Path.Join(Src, "gone");
        string a = Session(gone, daysAgo: 10, 3 * Mb);
        string b = Session(gone, daysAgo: 30, 3 * Mb, withFolder: true);
        string dir = Path.GetDirectoryName(a)!;
        string memory = MachineFixture.Write(Path.Join(dir, "memory", "MEMORY.md"), "remember this");
        MachineFixture.Write(Path.Join(dir, "memory", "notes.jsonl"), """{"cwd":"x"}""");
        Session(Path.Join(Src, "moved"), daysAgo: 20, 6 * Mb, folder: "C--somewhere-else");
        Session(Path.Join(Src, "open-today"), daysAgo: 40, 6 * Mb);
        Session(Path.Join(Src, "open-today"), daysAgo: 0, Mb);

        ScanResult result = await _machine.ScanAsync([Category.IdeVersions]);
        Log(result);

        Finding missing = Assert.Single(result.Findings, f => f.RuleId == "claude-code-history-missing");
        Assert.Equal("Claude Code chat history for deleted projects", missing.Title);
        FindingPart part = Assert.Single(missing.Parts);
        Assert.Equal("gone", part.Title);
        Assert.True(part.SelectedByDefault);
        Assert.Contains("no longer on this PC · 2 sessions · last used", part.Subtitle, StringComparison.Ordinal);
        string bFolder = b[..^".jsonl".Length];
        Assert.Equal(new[] { a, b, bFolder }.Order(StringComparer.OrdinalIgnoreCase), missing.Paths.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(missing.Paths.Order(StringComparer.OrdinalIgnoreCase), part.AllPaths.Order(StringComparer.OrdinalIgnoreCase));
        Assert.Equal(missing.Size, part.Size);
        Assert.InRange(part.Size, 6 * Mb, 7 * Mb);
        Assert.DoesNotContain(result.Findings.SelectMany(f => f.Paths), p => p.Contains("memory", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(result.Findings.SelectMany(f => f.Paths), p => p.Contains("somewhere-else", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(result.Findings.SelectMany(f => f.Parts), p => p.Title == "open-today");
        Assert.Contains(missing.Checks, c => c.Text.Contains("doesn't match", StringComparison.Ordinal));
        Assert.Contains(missing.Checks, c => c.Text.Contains("used in the last day", StringComparison.Ordinal));

        // Cleaning the ticked project removes every file of it; memory stays.
        ActionOutcome outcome = await Cleaner(ProfileGuard()).PerformAsync(new PlannedAction(missing, missing.Actions[0]), Ct);
        Assert.True(outcome.Succeeded, outcome.Message);
        Assert.False(File.Exists(a));
        Assert.False(File.Exists(b));
        Assert.False(Directory.Exists(bFolder));
        Assert.True(File.Exists(memory));
        Assert.All(outcome.Items, i => Assert.Equal("gone", i.Title));
    }

    [Fact]
    public async Task Claude_codes_memory_is_refused_even_when_a_finding_names_it()
    {
        string session = Session(Path.Join(Src, "gone"), daysAgo: 10, Mb);
        string dir = Path.GetDirectoryName(session)!;
        string memory = Path.GetDirectoryName(MachineFixture.Write(Path.Join(dir, "memory", "MEMORY.md"), "remember this"))!;
        var finding = new Finding { Id = "x:memory", Title = "Claude Code memory", Risk = Risk.Leftover, Paths = [memory], Size = 13 };
        SafetyGuard guard = ProfileGuard();

        ActionOutcome refused = await Cleaner(guard).PerformAsync(new PlannedAction(finding, new CleanAction(CleanActionKind.Trash)), Ct);
        ActionOutcome folder = await Cleaner(guard).PerformAsync(new PlannedAction(finding with { Paths = [dir] }, new CleanAction(CleanActionKind.Trash)), Ct);

        Assert.False(refused.Succeeded);
        Assert.Contains("Claude Code", refused.Message, StringComparison.Ordinal);
        Assert.False(folder.Succeeded);
        Assert.True(Directory.Exists(memory));
        Assert.True(File.Exists(session));
        Assert.True(guard.Check(session).Allowed, guard.Check(session).Reason);
    }

    [Fact]
    public async Task Claude_code_projects_not_used_lately_start_unticked_and_recent_ones_are_left_alone()
    {
        string old = Directory.CreateDirectory(Path.Join(Src, "old")).FullName;
        string fresh = Directory.CreateDirectory(Path.Join(Src, "fresh")).FullName;
        Session(old, daysAgo: 200, 25 * Mb);
        Session(fresh, daysAgo: 5, 25 * Mb);

        ScanResult result = await _machine.ScanAsync([Category.IdeVersions]);
        Log(result);

        Assert.DoesNotContain(result.Findings, f => f.RuleId == "claude-code-history-missing");
        Finding idle = Assert.Single(result.Findings, f => f.RuleId == "claude-code-history-idle");
        Assert.Equal(Risk.HoldsData, idle.Risk);
        FindingPart part = Assert.Single(idle.Parts);
        Assert.Equal("old", part.Title);
        Assert.False(part.SelectedByDefault);
        Assert.Contains("1 session · last used 6 months ago", part.Subtitle, StringComparison.Ordinal);
        Assert.Contains("90 days", idle.Explanation!.What, StringComparison.Ordinal);
    }

    // ---- Antigravity 2 ----

    [Fact]
    public async Task Antigravity_conversations_are_grouped_by_project_and_a_deleted_project_goes_with_its_entry()
    {
        SetUpAntigravity();
        Install("Antigravity");

        ScanResult result = await _machine.ScanAsync([Category.IdeVersions]);
        Log(result);

        Finding missing = Assert.Single(result.Findings, f => f.RuleId == "antigravity-conversations-missing");
        Assert.Equal("Antigravity conversations for deleted projects", missing.Title);
        FindingPart part = Assert.Single(missing.Parts);
        Assert.Equal("remotion", part.Title);
        Assert.True(part.SelectedByDefault);
        Assert.Contains("no longer on this PC · 2 conversations · last used", part.Subtitle, StringComparison.Ordinal);
        Assert.Equal(
            new[] { $"{C1}.db", C1, $"{C1}.pbtxt", $"{C2}.db", C2, $"{C2}.pbtxt", "p-gone.json" }.Order(StringComparer.Ordinal),
            part.AllPaths.Select(Path.GetFileName).Order(StringComparer.Ordinal));
        Assert.Equal(missing.Size, part.Size);
        Assert.InRange(part.Size, 10 * Mb, 11 * Mb);
        Assert.Contains(missing.Checks, c => c.Text.Contains("remote machine", StringComparison.Ordinal));

        Finding idle = Assert.Single(result.Findings, f => f.RuleId == "antigravity-conversations-idle");
        FindingPart oldPart = Assert.Single(idle.Parts);
        Assert.Equal("old", oldPart.Title);
        Assert.False(oldPart.SelectedByDefault);
        Assert.DoesNotContain(oldPart.AllPaths, p => p.EndsWith("p-old.json", StringComparison.OrdinalIgnoreCase));

        // Remote, folderless and recent conversations are never offered.
        foreach (string id in (string[])[C3, C5, C6])
        {
            Assert.DoesNotContain(result.Findings.SelectMany(f => f.Paths), p => p.Contains(id, StringComparison.OrdinalIgnoreCase));
        }

        // Unticked, nothing goes; ticked, every file of the project goes and the others stay.
        Cleaner cleaner = Cleaner(SafetyGuard.ForCurrentUser());
        ActionOutcome none = await cleaner.PerformAsync(new PlannedAction(missing, missing.Actions[0], []), Ct);
        Assert.False(none.Succeeded);
        Assert.All(part.AllPaths, p => Assert.True(Path.Exists(p), p));
        ActionOutcome done = await cleaner.PerformAsync(new PlannedAction(missing, missing.Actions[0], [part.Path]), Ct);
        Assert.True(done.Succeeded, done.Message);
        Assert.All(part.AllPaths, p => Assert.False(Path.Exists(p), p));
        Assert.True(File.Exists(Path.Join(Antigravity, "conversations", $"{C4}.db")));
        Assert.True(File.Exists(Path.Join(AgentProjects, "p-old.json")));
        Assert.True(File.Exists(Path.Join(Antigravity, AgentConversationsDetector.IndexFile)));
    }

    [Fact]
    public async Task Nothing_from_antigravity_without_the_app_or_its_index()
    {
        SetUpAntigravity();

        ScanResult notInstalled = await _machine.ScanAsync([Category.IdeVersions]);
        Install("Antigravity");
        File.Delete(Path.Join(Antigravity, AgentConversationsDetector.IndexFile));
        ScanResult noIndex = await _machine.ScanAsync([Category.IdeVersions]);

        Assert.DoesNotContain(notInstalled.Findings, f => f.RuleId.StartsWith("antigravity-conversations", StringComparison.Ordinal));
        Assert.DoesNotContain(noIndex.Findings, f => f.RuleId.StartsWith("antigravity-conversations", StringComparison.Ordinal));
    }

    // ---- Agent worktrees ----

    [Fact]
    public async Task Only_clean_unlocked_pushed_idle_worktrees_are_offered_and_work_added_later_stops_the_clean()
    {
        Assert.SkipWhen(GitFixture.SkipReason is not null, GitFixture.SkipReason ?? string.Empty);
        string app = Repo("app");
        string brave = Worktree(app, "brave");
        MachineFixture.Allocate(Path.Join(brave, "node_modules", "dep", "big.bin"), 2 * Mb); // Ignored: a warning, not a reason.
        string fresh = Worktree(app, "fresh");
        string untracked = Worktree(app, "untracked");
        File.WriteAllText(Path.Join(untracked, "notes.txt"), "work");
        string unpushed = Worktree(app, "unpushed");
        GitFixture.Commit(unpushed, "feature.txt");
        string locked = Worktree(app, "locked");
        GitFixture.Git(app, "worktree", "lock", locked);
        string plain = Directory.CreateDirectory(Path.Join(app, ".claude", "worktrees", "plain")).FullName;
        File.WriteAllText(Path.Join(plain, "a.txt"), "x");
        foreach (string wt in (string[])[brave, untracked, unpushed, locked, plain])
        {
            MachineFixture.Age(wt, DateTime.UtcNow.AddDays(-60));
        }

        ScanResult result = await _machine.ScanAsync([Category.Projects], projectRoots: [Src], userPack: WorktreePack);
        Log(result);
        foreach (CheckReport check in result.Report.Checks.Where(c => c.Kind == "agentWorktrees"))
        {
            output.WriteLine($"{check.Id}: {check.Outcome}, found {check.Found}, notes [{string.Join(" | ", check.Notes)}], denied [{string.Join(" | ", check.AccessDenied)}]");
        }

        output.WriteLine($"brave: {await AgentWorktree.ProblemAsync(GitCli.Default, brave, Ct) ?? "no problem"}, changed {Directory.GetLastWriteTimeUtc(brave):O}");

        Finding finding = Assert.Single(result.Findings, f => f.RuleId == "test-worktrees");
        Assert.Equal("Agent worktree brave", finding.Title);
        Assert.Equal([brave], finding.Paths);
        Assert.StartsWith("app · last changed", finding.Subtitle, StringComparison.Ordinal);
        Assert.Contains(finding.Checks, c => c.Status == CheckStatus.Warning && c.Text.Contains("files git ignores", StringComparison.Ordinal));
        string notes = string.Join(" | ", result.Report.Checks.Single(c => c.Id == "test-worktrees").Notes);
        output.WriteLine(notes);
        Assert.Contains("has uncommitted or untracked files", notes, StringComparison.Ordinal);
        Assert.Contains("has commits that aren't on a remote", notes, StringComparison.Ordinal);
        Assert.Contains("is locked in git", notes, StringComparison.Ordinal);
        Assert.Contains("isn't a git worktree", notes, StringComparison.Ordinal);
        Assert.DoesNotContain(result.Findings.SelectMany(f => f.Paths), p => p.StartsWith(fresh, StringComparison.OrdinalIgnoreCase));

        // Work added after the scan: the cleaner asks git again and leaves it.
        string late = Path.Join(brave, "late.txt");
        File.WriteAllText(late, "late work");
        Cleaner cleaner = Cleaner(SafetyGuard.ForCurrentUser());
        ActionOutcome refused = await cleaner.PerformAsync(new PlannedAction(finding, finding.Actions[0]), Ct);
        Assert.False(refused.Succeeded);
        Assert.Contains("has uncommitted or untracked files", refused.Message, StringComparison.Ordinal);
        Assert.True(File.Exists(late));

        File.Delete(late);
        ActionOutcome done = await cleaner.PerformAsync(new PlannedAction(finding, finding.Actions[0]), Ct);
        Assert.True(done.Succeeded, done.Message);
        Assert.False(Directory.Exists(brave));
        Assert.True(File.Exists(Path.Join(app, "a.txt")), "the project itself is never touched");
    }

    // ---- The Claude app's virtual machine ----

    [Fact]
    public async Task The_claude_vm_is_shown_with_its_size_and_never_offered_for_removal()
    {
        string vm = Path.Join(_machine.Roaming, "Claude", "vm_bundles");
        MachineFixture.Allocate(Path.Join(vm, "claudevm.bundle", "rootfs.img"), 2050 * Mb);
        Install("Claude");

        ScanResult result = await _machine.ScanAsync([Category.IdeVersions]);

        Finding finding = Assert.Single(result.Findings, f => f.RuleId == "claude-desktop-vm");
        Assert.Equal([vm], finding.Paths);
        Assert.Equal([CleanActionKind.Manual], finding.Actions.Select(a => a.Kind));
        Assert.Equal("Show in File Explorer", finding.Actions[0].DisplayLabel);
        Assert.True(finding.Size >= 2000 * Mb);
        Assert.DoesNotContain(result.Findings, f => f.RuleId != "claude-desktop-vm" && f.Paths.Any(p => p.Contains("vm_bundles", StringComparison.OrdinalIgnoreCase)));
        Assert.False(SafetyGuard.ForCurrentUser().CheckLexically(vm).Allowed);
    }

    private const string WorktreePack = """
        rules:
          - id: test-worktrees
            title: Agent worktree
            category: projects
            risk: leftover
            detector:
              kind: agentWorktrees
              unusedDays: 14
              roots: ['{Profile}\src']
            actions:
              - kind: trash
            explain:
              what: "A copy of {{project}} called {{name}}."
              why: "{{size}}, last changed {{ago}}."
              ifDeleted: "{{project}} isn't touched."
        """;

    /// <summary>A Claude Code session for <paramref name="cwd"/> in the folder Claude Code would use (or <paramref name="folder"/>).</summary>
    private string Session(string cwd, int daysAgo, long bytes, string? folder = null, bool withFolder = false)
    {
        string dir = Path.Join(ClaudeProjects, folder ?? ClaudeSessionsDetector.FolderName(cwd));
        Directory.CreateDirectory(dir);
        string id = Guid.NewGuid().ToString("D");
        string file = Path.Join(dir, id + ".jsonl");
        string escaped = cwd.Replace(@"\", @"\\", StringComparison.Ordinal);
        byte[] head = Encoding.UTF8.GetBytes($$"""
            {"type":"summary","summary":"work"}
            {"type":"user","cwd":"{{escaped}}","sessionId":"{{id}}"}

            """);
        using (var stream = new FileStream(file, FileMode.CreateNew, FileAccess.Write))
        {
            stream.Write(head);
            stream.SetLength(Math.Max(bytes, head.Length));
        }

        MachineFixture.Age(file, DateTime.UtcNow.AddDays(-daysAgo));
        if (withFolder)
        {
            string extra = Path.Join(dir, id);
            MachineFixture.Write(Path.Join(extra, "tool-results", "out.txt"), "output");
            MachineFixture.Age(extra, DateTime.UtcNow.AddDays(-daysAgo));
        }

        return file;
    }

    /// <summary>
    /// Antigravity 2's data: c1, c2 for a deleted project (remotion), c3 for a project still here and used yesterday, c4 for one
    /// still here unused for 200 days, c5 on a remote machine, c6 with no project or folder.
    /// </summary>
    private void SetUpAntigravity()
    {
        string alive = Directory.CreateDirectory(Path.Join(Src, "alive")).FullName;
        string old = Directory.CreateDirectory(Path.Join(Src, "old")).FullName;
        AgentProject("p-gone", "remotion", Path.Join(Src, "remotion"));
        AgentProject("p-alive", "alive", alive);
        AgentProject("p-old", "old", old);
        Conversation(C1, 3 * Mb, daysAgo: 5);
        Conversation(C2, 2 * Mb, daysAgo: 40);
        Conversation(C3, Mb, daysAgo: 1);
        Conversation(C4, 12 * Mb, daysAgo: 200);
        Conversation(C5, Mb, daysAgo: 200);
        Conversation(C6, Mb, daysAgo: 200);
        string db = Path.Join(Antigravity, AgentConversationsDetector.IndexFile);
        Assert.NotNull(WinSqlite.Query(db,
            "CREATE TABLE conversation_summaries (conversation_id text PRIMARY KEY, project_id text NOT NULL DEFAULT '', workspace_uris text NOT NULL, title text)", 0, create: true));
        foreach ((string id, string project, string uris) in new[]
        {
            (C1, "p-gone", "[]"), (C2, "p-gone", "[]"), (C3, "p-alive", "[]"), (C4, "p-old", "[]"),
            (C5, string.Empty, """["vscode-remote://ssh-remote%2Bbox/home/me/app"]"""), (C6, string.Empty, "[]"),
        })
        {
            Assert.NotNull(WinSqlite.Query(db, $"INSERT INTO conversation_summaries (conversation_id, project_id, workspace_uris) VALUES ('{id}', '{project}', '{uris}')", 0, create: false));
        }
    }

    private void AgentProject(string id, string name, string folder)
        => MachineFixture.Write(Path.Join(AgentProjects, id + ".json"),
            $$$"""{"id":"{{{id}}}","name":"{{{name}}}","projectResources":{"resources":[{"gitFolder":{"folderUri":"{{{FileUri(folder)}}}"}}]}}""");

    /// <summary>One conversation's files: a transcript database, a brain folder with a transcript, notes.</summary>
    private void Conversation(string id, long bytes, int daysAgo)
    {
        string db = MachineFixture.Allocate(Path.Join(Antigravity, "conversations", id + ".db"), bytes);
        string brain = Path.Join(Antigravity, "brain", id);
        MachineFixture.Allocate(Path.Join(brain, "transcript.jsonl"), bytes);
        string notes = MachineFixture.Write(Path.Join(Antigravity, "annotations", id + ".pbtxt"), "x");
        foreach (string path in (string[])[db, brain, notes])
        {
            MachineFixture.Age(path, DateTime.UtcNow.AddDays(-daysAgo));
        }
    }

    private string Repo(string name)
    {
        string work = Path.Join(Src, name);
        string bare = Path.Join(_machine.Root, "remote-" + name + ".git");
        GitFixture.Git(null, "init", "-q", "--bare", "-b", "main", bare);
        GitFixture.Git(null, "init", "-q", "-b", "main", work);
        GitFixture.Git(work, "config", "core.autocrlf", "false");
        File.WriteAllText(Path.Join(work, ".gitignore"), ".claude/\nnode_modules/\n");
        GitFixture.Commit(work, "a.txt", "first\n");
        GitFixture.Git(work, "remote", "add", "origin", bare);
        GitFixture.Git(work, "push", "-q", "-u", "origin", "main");
        return work;
    }

    private static string Worktree(string project, string name)
    {
        string wt = Path.Join(project, ".claude", "worktrees", name);
        GitFixture.Git(project, "worktree", "add", "-q", "-b", "claude/" + name, wt);
        return wt;
    }

    /// <summary>A guard whose profile is the fixture's, so the rule for %USERPROFILE%\.claude\projects applies there.</summary>
    private SafetyGuard ProfileGuard()
        => new(SafetyContext.Create(_machine.Profile, SafetyContextFactory.ProtectedDotFolders.Select(n => new ProtectedPath(Path.Join(_machine.Profile, n), $"the {n} folder"))));

    /// <summary>A cleaner that moves everything to a quarantine in the fixture (restorable, no Recycle Bin needed).</summary>
    private Cleaner Cleaner(SafetyGuard guard)
        => new(guard, new HistoryStore(Path.Join(_machine.Root, "history.json")), new QuarantineStore(new FixedQuarantineLocations(Path.Join(_machine.Root, "quarantine"))),
            new RecycleBin(), new CleanerOptions { RecycleFileLimit = 0 });

    private static string FileUri(string path)
        => "file:///" + char.ToLowerInvariant(path[0]) + "%3A" + string.Join('/', path[2..].Split('\\').Select(Uri.EscapeDataString));

    private void Install(string displayName)
        => _machine.Registry.Set(RegistryHive.CurrentUser, RegistryView.Registry64,
            UninstallCollector.KeyPath + @"\" + displayName.Replace(' ', '_'), ("DisplayName", displayName));

    private void Log(ScanResult result)
    {
        foreach (Finding finding in result.Findings)
        {
            output.WriteLine($"{finding.RuleId}: {finding.Title} ({finding.Size:N0}) [{string.Join("; ", finding.Parts.Select(p => $"{p.Title} {p.Size:N0} {p.Subtitle} +{p.Also?.Count ?? 0}"))}]");
        }
    }
}
