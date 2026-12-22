using DevSweep.Core.Cleaning;
using DevSweep.Core.Packs.Detectors;
using DevSweep.Core.Platform;
using DevSweep.Core.Projects.Git;
using DevSweep.Core.Rules;
using DevSweep.Core.Safety;
using DevSweep.Core.Scanning;
using DevSweep.Core.Tests.Rules;
using DevSweep.Core.Tests.Safety;
using Xunit;

namespace DevSweep.Core.Tests.Packs;

/// <summary>
/// P15 (Mac 3f47a67, edc3959): parts that cover several files, Claude Code's folder names and session files, the safety rule
/// for %USERPROFILE%\.claude\projects, Antigravity's projects and conversation index (a fixture database made here with the
/// schema the Mac reads), and the agent worktree check.
/// </summary>
public sealed class AgentDataTests
{
    private const string Session = "2837ec9c-0e98-421f-86ea-59099d3a8cc1";

    // ---- Parts covering several files ----

    [Fact]
    public void A_part_is_measured_with_all_its_files_and_loses_only_the_ones_claimed_elsewhere()
    {
        IReadOnlyList<FindingPart> parts =
        [
            new(@"C:\d\conversations\a.db", "app", "", 0, "projects", Also: [@"C:\d\brain\a", @"C:\d\annotations\a.pbtxt"]),
            new(@"C:\d\conversations\b.db", "old", "", 0, "projects", SelectedByDefault: false, Also: [@"C:\d\brain\b"]),
        ];

        IReadOnlyList<FindingPart> measured = FindingParts.Measured(parts,
            [@"C:\d\conversations\a.db", @"C:\d\brain\a", @"C:\d\conversations\b.db", @"C:\d\brain\b"], [100, 50, 7, 3]);

        Assert.Equal([150L, 10L], measured.Select(p => p.Size));
        Assert.Equal([@"C:\d\brain\a"], measured[0].Also);
        Assert.Equal([@"C:\d\conversations\a.db", @"C:\d\brain\a"], measured[0].AllPaths);
        Assert.False(measured[1].SelectedByDefault);
    }

    [Fact]
    public void Ticking_a_part_cleans_every_file_it_covers_and_a_file_of_a_part_cannot_be_picked_alone()
    {
        Finding finding = new()
        {
            Id = "antigravity-conversations-missing:missing",
            Title = "Antigravity conversations for deleted projects",
            Risk = Risk.Leftover,
            Paths = [@"C:\d\c\a.db", @"C:\d\b\a", @"C:\d\p\a.json", @"C:\d\c\b.db", @"C:\d\b\b"],
            Size = 160,
            FreeableBytes = 160,
            Parts =
            [
                new(@"C:\d\c\a.db", "gone", "", 150, "projects", Also: [@"C:\d\b\a", @"C:\d\p\a.json"]),
                new(@"C:\d\c\b.db", "moved", "", 10, "projects", Also: [@"C:\d\b\b"]),
            ],
        };
        var all = new PlannedAction(finding, new CleanAction(CleanActionKind.Trash));
        var first = all with { SelectedParts = [@"C:\d\c\a.db"] };
        var lone = all with { SelectedParts = [@"C:\d\b\b"] };

        Assert.Equal(finding.Paths, all.ChosenPaths);
        Assert.Equal([@"C:\d\c\a.db", @"C:\d\b\a", @"C:\d\p\a.json"], first.ChosenPaths);
        Assert.Equal(150, first.ChosenSize);
        Assert.Null(first.ForeignPart);
        Assert.Equal(@"C:\d\b\b", lone.ForeignPart);
        Assert.True(finding.Parts[1].Covers(@"c:\D\B\B"));
    }

    // ---- Claude Code ----

    [Theory]
    [InlineData(@"C:\Users\me\Code\my_app.v2\.claude", "C--Users-me-Code-my-app-v2--claude")]
    [InlineData(@"D:\src\payments api", "D--src-payments-api")]
    [InlineData(@"C:\Users\Zoë\app", "C--Users-Zo--app")]
    public void Claude_code_folder_names_turn_everything_but_ascii_letters_and_digits_into_dashes(string path, string name)
        => Assert.Equal(name, ClaudeSessionsDetector.FolderName(path));

    [Fact]
    public void A_sessions_working_directory_is_the_first_cwd_it_records()
    {
        byte[] lines = """
            {"type":"summary","summary":"x"}
            not json "cwd"
            {"type":"user","cwd":"C:\\Users\\me\\Code\\gone","message":{}}
            {"type":"user","cwd":"C:\\elsewhere"}
            """u8.ToArray();

        Assert.Equal(@"C:\Users\me\Code\gone", ClaudeSessionsDetector.WorkingDirectory(lines));
        Assert.Null(ClaudeSessionsDetector.WorkingDirectory("""{"type":"summary"}"""u8));
        Assert.Null(ClaudeSessionsDetector.WorkingDirectory("""{"type":"user","cwd":"""u8));
    }

    [Theory]
    [InlineData(@"C:\Users\Dev\.claude\projects\C--Users-Dev-app\" + Session + ".jsonl")]
    [InlineData(@"C:\Users\Dev\.claude\projects\C--Users-Dev-app\" + Session)]
    [InlineData(@"C:\Users\Dev\.CLAUDE\Projects\C--Users-Dev-app\2837EC9C-0E98-421F-86EA-59099D3A8CC1.JSONL")]
    public void Only_a_saved_session_may_go_from_claude_codes_projects_folder(string path)
    {
        Assert.False(SafetyPolicy.IsProtectedClaudeData(TestProfile, path));
        Assert.True(Evaluate(path).Allowed, Evaluate(path).Reason);
    }

    [Theory]
    [InlineData(@"C:\Users\Dev\.claude\projects")]
    [InlineData(@"C:\Users\Dev\.claude\projects\C--Users-Dev-app")]
    [InlineData(@"C:\Users\Dev\.claude\projects\C--Users-Dev-app\memory")]
    [InlineData(@"C:\Users\Dev\.claude\projects\C--Users-Dev-app\memory\MEMORY.md")]
    [InlineData(@"C:\Users\Dev\.claude\projects\C--Users-Dev-app\notes.jsonl")]
    [InlineData(@"C:\Users\Dev\.claude\projects\C--Users-Dev-app\" + Session + @"\tool-results")]
    [InlineData(@"C:\Users\Dev\.claude\projects\C--Users-Dev-app\" + Session + ".jsonl.bak")]
    [InlineData(@"C:\Users\Dev\.claude\projects\C--Users-Dev-app\memory\" + Session + ".jsonl")]
    public void Claude_codes_memory_and_everything_else_there_is_refused_whatever_a_rule_says(string path)
    {
        Assert.True(SafetyPolicy.IsProtectedClaudeData(TestProfile, path));
        SafetyVerdict verdict = Evaluate(path);
        Assert.False(verdict.Allowed);
        Assert.Equal(SafetyRefusal.Protected, verdict.Refusal);
        Assert.Contains("Claude Code", verdict.Reason, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"C:\Users\Dev\.claude\settings.json")]
    [InlineData(@"E:\src\app\.claude\worktrees\brave-curie")]
    [InlineData(@"C:\Users\Other\.claude\projects\x\memory")]
    public void Other_claude_folders_are_not_this_rule(string path)
        => Assert.False(SafetyPolicy.IsProtectedClaudeData(TestProfile, path));

    // ---- Antigravity ----

    [Fact]
    public void An_antigravity_project_names_its_local_folders_and_says_when_one_is_remote()
    {
        AgentConversationsDetector.AgentProject? local = AgentConversationsDetector.Project(
            """{"id":"p1","name":"remotion","projectResources":{"resources":[{"gitFolder":{"folderUri":"file:///c%3A/Users/me/Code/remotion"}}]}}""", @"C:\p\p1.json");
        AgentConversationsDetector.AgentProject? remote = AgentConversationsDetector.Project(
            """{"id":"p2","projectResources":{"resources":[{"folder":{"folderUri":"vscode-remote://ssh-remote%2Bbox/srv"}}]}}""", @"C:\p\p2.json");

        Assert.NotNull(local);
        Assert.Equal("remotion", local.Name);
        Assert.Equal([@"C:\Users\me\Code\remotion"], local.Folders);
        Assert.False(local.Remote);
        Assert.NotNull(remote);
        Assert.Equal("p2", remote.Name);
        Assert.True(remote.Remote);
        Assert.Null(AgentConversationsDetector.Project("""{"name":"no id"}""", "x"));
        Assert.Null(AgentConversationsDetector.Project("not json", "x"));
    }

    [Fact]
    public void The_conversation_index_is_read_from_a_copy_and_the_database_is_left_as_it_was()
    {
        string folder = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), "devsweep-agy-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string db = Path.Join(folder, AgentConversationsDetector.IndexFile);
            CreateIndex(db,
            [
                ("aaaaaaaa-0000-0000-0000-000000000001", "p1", """[]"""),
                ("aaaaaaaa-0000-0000-0000-000000000002", "", """["file:///c%3A/src/app","vscode-remote://ssh-remote%2Bbox/x"]"""),
                ("../escape", "p1", "[]"),
            ]);
            byte[] before = File.ReadAllBytes(db);

            IReadOnlyList<string?[]>? raw;
            using (new FileStream(db, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
            {
                raw = WinSqlite.QueryCopy(db, AgentConversationsDetector.IndexQuery, 3); // The app has it open.
            }

            Assert.NotNull(raw);
            IReadOnlyList<AgentConversationsDetector.ConversationRow> rows = AgentConversationsDetector.Rows(raw);
            Assert.Equal(2, rows.Count);
            Assert.Equal("p1", rows[0].ProjectId);
            Assert.Equal(["file:///c%3A/src/app", "vscode-remote://ssh-remote%2Bbox/x"], rows[1].WorkspaceUris);
            Assert.Equal(before, File.ReadAllBytes(db));
            Assert.Equal(AgentConversationsDetector.IndexFile, Path.GetFileName(Assert.Single(Directory.GetFiles(folder))));
            Assert.Null(WinSqlite.QueryCopy(Path.Join(folder, "missing.db"), AgentConversationsDetector.IndexQuery, 3));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    // ---- Agent worktrees ----

    [Fact]
    public async Task A_worktree_is_left_alone_unless_git_says_nothing_would_be_lost()
    {
        string root = Directory.CreateDirectory(Path.Join(Path.GetTempPath(), "devsweep-wt-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            string admin = Directory.CreateDirectory(Path.Join(root, "app", ".git", "worktrees", "brave")).FullName;
            string wt = Directory.CreateDirectory(Path.Join(root, "app", ".claude", "worktrees", "brave")).FullName;
            string plain = Directory.CreateDirectory(Path.Join(root, "app", ".claude", "worktrees", "plain")).FullName;
            File.WriteAllText(Path.Join(wt, ".git"), "gitdir: ../../../.git/worktrees/brave\n");
            CancellationToken ct = TestContext.Current.CancellationToken;

            Assert.True(AgentWorktree.IsAgentWorktree(wt));
            Assert.False(AgentWorktree.IsAgentWorktree(Path.Join(root, "app")));
            Assert.Null(await Problem(new FakeGit(status: "", remote: "  origin/claude/brave\n"), wt, ct));
            Assert.Equal("has uncommitted or untracked files", await Problem(new FakeGit(status: "?? notes.txt\n", remote: "origin/x"), wt, ct));
            Assert.Equal("has commits that aren't on a remote", await Problem(new FakeGit(status: "", remote: ""), wt, ct));
            Assert.Equal("couldn't be checked with git", await Problem(new FakeGit(status: null, remote: "origin/x"), wt, ct));
            Assert.Equal("couldn't be checked because git isn't installed", await Problem(new FakeGit(status: "", remote: "origin/x", installed: false), wt, ct));
            Assert.Equal("isn't a git worktree", await Problem(new FakeGit(status: "", remote: "origin/x"), plain, ct));
            File.WriteAllText(Path.Join(admin, "locked"), "agent");
            Assert.Equal("is locked in git", await Problem(new FakeGit(status: "", remote: "origin/x"), wt, ct));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    // ---- Rules ----

    [Fact]
    public void The_rules_load_with_the_claude_vm_shown_only_and_claude_history_read_only_from_its_projects_folder()
    {
        RuleSet set = TestSchema.Engine().LoadRules(userDirectory: string.Empty);
        Assert.Empty(set.Errors);
        Rule Get(string id) => Assert.Single(set.Rules, r => r.Id == id);

        Rule vm = Get("claude-desktop-vm");
        Assert.Equal([CleanActionKind.Manual], vm.Actions.Select(a => a.Kind));
        Assert.Equal(Risk.HoldsData, vm.Risk);
        foreach (string id in (string[])["claude-code-history-missing", "claude-code-history-idle"])
        {
            Rule rule = Get(id);
            var options = Assert.IsType<ClaudeSessionsDetector.Options>(rule.Detector.Options);
            Assert.Equal([@"{Profile}\.claude\projects"], options.Paths.Select(p => p.Text));
            Assert.Equal([CleanActionKind.Trash], rule.Actions.Select(a => a.Kind));
        }

        Assert.Equal(90, Assert.IsType<ClaudeSessionsDetector.Options>(Get("claude-code-history-idle").Detector.Options).StaleDays);
        Assert.Equal(Risk.HoldsData, Get("antigravity-conversations-idle").Risk);
        Assert.Equal(90, Assert.IsType<AgentConversationsDetector.Options>(Get("antigravity-conversations-idle").Detector.Options).StaleDays);
        Assert.Null(Assert.IsType<AgentConversationsDetector.Options>(Get("antigravity-conversations-missing").Detector.Options).StaleDays);
        Assert.Equal(14, Assert.IsType<AgentWorktreesDetector.Options>(Get("agent-worktrees").Detector.Options).UnusedDays);
        Assert.Equal(Category.Projects, Get("agent-worktrees").Category);
    }

    private const string TestProfile = TestContexts.Profile;

    private static SafetyVerdict Evaluate(string path)
    {
        Assert.True(SafePath.TryCanonicalize(path, out string? canonical, out string rejection), rejection);
        return SafetyPolicy.Evaluate(TestContexts.Create(), canonical);
    }

    private static Task<string?> Problem(IGit git, string worktree, CancellationToken ct) => AgentWorktree.ProblemAsync(git, worktree, ct);

    /// <summary>A conversation index with the table and columns Antigravity 2 has (the ones the Mac reads).</summary>
    internal static void CreateIndex(string db, IReadOnlyList<(string Id, string Project, string Uris)> rows)
    {
        Assert.NotNull(WinSqlite.Query(db,
            "CREATE TABLE conversation_summaries (conversation_id text PRIMARY KEY, project_id text NOT NULL DEFAULT '', workspace_uris text NOT NULL, title text)",
            0, create: true));
        foreach ((string id, string project, string uris) in rows)
        {
            Assert.NotNull(WinSqlite.Query(db,
                $"INSERT INTO conversation_summaries (conversation_id, project_id, workspace_uris) VALUES ('{Quote(id)}', '{Quote(project)}', '{Quote(uris)}')",
                0, create: false));
        }
    }

    private static string Quote(string text) => text.Replace("'", "''", StringComparison.Ordinal);

    /// <summary>git answering <c>status</c> and <c>branch -r --contains HEAD</c> with fixed output (null: the command fails).</summary>
    private sealed class FakeGit(string? status, string? remote, bool installed = true) : IGit
    {
        public string? Program => installed ? "git.exe" : null;

        public Task<GitResult> RunAsync(string? directory, IReadOnlyList<string> arguments, GitCall? settings = null, CancellationToken cancellationToken = default)
        {
            string? output = arguments[0] == "status" ? status : remote;
            var result = new CommandResult(output is null ? 128 : 0, output ?? string.Empty, output is null ? "fatal: not a git repository" : string.Empty, false, TimeSpan.Zero);
            return Task.FromResult(new GitResult(result));
        }
    }
}
