#if !os(Windows)
import XCTest
@testable import DevSweepCore

final class AILeftoverTests: XCTestCase {
    private var home: URL!
    private let fm = FileManager.default

    override func setUpWithError() throws {
        home = fm.temporaryDirectory.appendingPathComponent("devsweep-ai-\(UUID().uuidString)").resolvingSymlinksInPath()
        try fm.createDirectory(at: home.appendingPathComponent(".claude/projects"), withIntermediateDirectories: true)
        addTeardownBlock { [home] in try? FileManager.default.removeItem(at: home!) }
    }

    // MARK: Claude Code history

    @discardableResult
    private func session(cwd: String, daysAgo: Double, folder: String? = nil) throws -> URL {
        let dir = home.appendingPathComponent(".claude/projects/\(folder ?? Detectors.claudeProjectFolderName(cwd))")
        try fm.createDirectory(at: dir, withIntermediateDirectories: true)
        let file = dir.appendingPathComponent("\(UUID().uuidString.lowercased()).jsonl")
        let line = try JSONSerialization.data(withJSONObject: ["type": "user", "cwd": cwd])
        try (Data("{\"type\":\"summary\"}\n".utf8) + line + Data("\n".utf8)).write(to: file)
        try age(file, daysAgo)
        return file
    }

    private func age(_ url: URL, _ days: Double) throws {
        try fm.setAttributes([.modificationDate: Date().addingTimeInterval(-days * 86_400)], ofItemAtPath: url.path)
    }

    private func find(staleDays: Int? = nil) -> [Candidate] {
        var spec = DetectorSpec(kind: .claudeSessions)
        spec.paths = ["~/.claude/projects"]
        spec.staleDays = staleDays
        let rule = Rule(id: "t", title: "t", category: .ideVersions, risk: .leftover, detector: spec,
                        explain: Explanation(what: "", why: "", ifDeleted: ""), actions: [CleanAction(kind: .trash)])
        return Detectors.claudeSessions(rule, ScanContext(home: home, excludedFolders: []))
    }

    private func names(_ c: Candidate) -> Set<String> {
        Set((c.paths + (c.partExtras ?? []).flatMap { $0 }).map(\.lastPathComponent))
    }

    func testFolderNameEncoding() {
        XCTAssertEqual(Detectors.claudeProjectFolderName("/Users/me/Code/my_app.v2/.claude"), "-Users-me-Code-my-app-v2--claude")
    }

    func testSessionsOfADeletedProjectAreOnePiece() throws {
        let gone = home.appendingPathComponent("Code/gone").path
        let a = try session(cwd: gone, daysAgo: 10), b = try session(cwd: gone, daysAgo: 30)
        let c = try XCTUnwrap(find().first)
        XCTAssertEqual(c.title, "Claude Code chat history for deleted projects")
        XCTAssertEqual(c.parts?.map(\.title), ["gone"])
        XCTAssertTrue(c.parts?.first?.subtitle.contains("2 sessions") ?? false)
        XCTAssertTrue(c.partsSelected)
        XCTAssertEqual(names(c), [a.lastPathComponent, b.lastPathComponent])
    }

    func testMemoryIsNeverOffered() throws {
        let gone = home.appendingPathComponent("Code/gone").path
        let file = try session(cwd: gone, daysAgo: 10)
        let dir = file.deletingLastPathComponent()
        let memory = dir.appendingPathComponent("memory")
        try fm.createDirectory(at: memory, withIntermediateDirectories: true)
        try Data("remember".utf8).write(to: memory.appendingPathComponent("MEMORY.md"))
        try Data("{}".utf8).write(to: memory.appendingPathComponent("notes.jsonl"))
        let c = try XCTUnwrap(find().first)
        XCTAssertEqual(names(c), [file.lastPathComponent])
        XCTAssertFalse(c.paths.contains(dir), "nor the folder that holds it")
    }

    func testASessionsOwnFolderGoesWithIt() throws {
        let gone = home.appendingPathComponent("Code/gone").path
        let file = try session(cwd: gone, daysAgo: 10)
        let extra = file.deletingPathExtension()
        try fm.createDirectory(at: extra, withIntermediateDirectories: true)
        try age(extra, 10)
        let c = try XCTUnwrap(find().first)
        XCTAssertEqual(names(c), [file.lastPathComponent, extra.lastPathComponent])
    }

    func testSafetyAllowsOnlySessionsInsideClaudeProjects() {
        let id = "2837ec9c-0e98-421f-86ea-59099d3a8cc1"
        func check(_ p: String) throws { try Safety.check(home.appendingPathComponent(p), home: home, platform: .macOS) }
        XCTAssertNoThrow(try check(".claude/projects/-Users-me-app/\(id).jsonl"))
        XCTAssertNoThrow(try check(".claude/projects/-Users-me-app/\(id)"))
        for p in [".claude/projects", ".claude/projects/-Users-me-app", ".claude/projects/-Users-me-app/memory",
                  ".claude/projects/-Users-me-app/memory/MEMORY.md", ".claude/projects/-Users-me-app/notes.jsonl",
                  ".claude/projects/-Users-me-app/\(id)/nested"] {
            XCTAssertThrowsError(try check(p), p)
        }
    }

    func testSessionWhosePathDoesntMatchItsFolderIsLeftAlone() throws {
        try session(cwd: home.appendingPathComponent("Code/gone").path, daysAgo: 10, folder: "-somewhere-else")
        XCTAssertTrue(find().isEmpty)
    }

    func testUnpluggedDrivesAreLeftAlone() throws {
        try session(cwd: "/Volumes/DevSweepNoSuchDrive/app", daysAgo: 10)
        XCTAssertTrue(find().isEmpty)
    }

    func testAProjectUsedTodayIsLeftAloneWhole() throws {
        let gone = home.appendingPathComponent("Code/gone").path
        try session(cwd: gone, daysAgo: 40)
        try session(cwd: gone, daysAgo: 0)
        XCTAssertTrue(find().isEmpty)
    }

    func testIdleProjectsStartUntickedAndRecentOnesAreLeftOut() throws {
        for name in ["old", "fresh"] {
            try fm.createDirectory(at: home.appendingPathComponent("Code/\(name)"), withIntermediateDirectories: true)
        }
        try session(cwd: home.appendingPathComponent("Code/old").path, daysAgo: 200)
        try session(cwd: home.appendingPathComponent("Code/fresh").path, daysAgo: 5)
        XCTAssertTrue(find().isEmpty)
        let c = try XCTUnwrap(find(staleDays: 90).first)
        XCTAssertEqual(c.parts?.map(\.title), ["old"])
        XCTAssertFalse(c.partsSelected)
    }

    // MARK: Agent worktrees

    @discardableResult
    private func git(_ dir: URL, _ args: String...) throws -> ShellResult {
        let r = Shell.run(["git", "-C", dir.path, "-c", "user.name=t", "-c", "user.email=t@example.invalid",
                           "-c", "commit.gpgsign=false"] + args, timeout: 30)
        XCTAssertTrue(r.ok, "git \(args): \(r.stderr)")
        return r
    }

    /// A project with a remote and one pushed worktree under .claude/worktrees.
    private func makeWorktree() throws -> URL {
        let remote = home.appendingPathComponent("remote.git")
        let project = home.appendingPathComponent("Code/app")
        try fm.createDirectory(at: remote, withIntermediateDirectories: true)
        try fm.createDirectory(at: project, withIntermediateDirectories: true)
        try git(remote, "init", "-q", "--bare")
        try git(project, "init", "-q")
        try Data(".claude/\n".utf8).write(to: project.appendingPathComponent(".gitignore"))
        try git(project, "add", "-A")
        try git(project, "commit", "-qm", "init")
        try git(project, "remote", "add", "origin", remote.path)
        try git(project, "push", "-q", "origin", "HEAD:refs/heads/main")
        try git(project, "fetch", "-q", "origin")
        let wt = project.appendingPathComponent(".claude/worktrees/brave-curie")
        try git(project, "worktree", "add", "-q", "-b", "claude/brave-curie", wt.path)
        return wt
    }

    private func backdate(_ wt: URL) throws {
        for case let f as URL in fm.enumerator(at: wt, includingPropertiesForKeys: nil)! { try age(f, 60) }
        try age(wt, 60)
    }

    private func worktrees() -> [Candidate] {
        var spec = DetectorSpec(kind: .agentWorktrees)
        spec.roots = ["~/Code"]
        spec.unusedDays = 14
        let rule = Rule(id: "t", title: "t", category: .projects, risk: .leftover, detector: spec,
                        explain: Explanation(what: "", why: "", ifDeleted: ""), actions: [CleanAction(kind: .trash)])
        return Detectors.agentWorktrees(rule, ScanContext(home: home, excludedFolders: []))
    }

    func testCleanPushedIdleWorktreeIsOffered() throws {
        let wt = try makeWorktree(); try backdate(wt)
        XCTAssertNil(Safety.worktreeProblem(wt))
        XCTAssertEqual(worktrees().map(\.title), ["Agent worktree brave-curie"])
    }

    func testRecentWorktreeIsLeftAlone() throws {
        _ = try makeWorktree()
        XCTAssertTrue(worktrees().isEmpty)
    }

    func testUntrackedFileBlocksIt() throws {
        let wt = try makeWorktree()
        try Data("work".utf8).write(to: wt.appendingPathComponent("notes.txt"))
        try backdate(wt)
        XCTAssertEqual(Safety.worktreeProblem(wt), "has uncommitted or untracked files")
        XCTAssertTrue(worktrees().isEmpty)
    }

    func testUnpushedCommitBlocksIt() throws {
        let wt = try makeWorktree()
        try Data("work".utf8).write(to: wt.appendingPathComponent("feature.txt"))
        try git(wt, "add", "-A"); try git(wt, "commit", "-qm", "local only")
        try backdate(wt)
        XCTAssertEqual(Safety.worktreeProblem(wt), "has commits that aren't on a remote")
        XCTAssertTrue(worktrees().isEmpty)
    }

    func testLockedWorktreeIsLeftAlone() throws {
        let wt = try makeWorktree()
        try git(wt, "worktree", "lock", wt.path)
        XCTAssertEqual(Safety.worktreeProblem(wt), "is locked in git")
    }

    func testAPlainFolderThereIsLeftAlone() throws {
        let dir = home.appendingPathComponent("Code/app/.claude/worktrees/not-git")
        try fm.createDirectory(at: dir, withIntermediateDirectories: true)
        XCTAssertEqual(Safety.worktreeProblem(dir), "isn't a git worktree")
    }

    func testWorkAddedAfterTheScanStopsTheCleanup() throws {
        let wt = try makeWorktree()
        XCTAssertTrue(try Safety.recheck(wt, home: home, scannedBytes: nil, currentBytes: nil, platform: .macOS))
        try Data("late".utf8).write(to: wt.appendingPathComponent("late.txt"))
        XCTAssertThrowsError(try Safety.recheck(wt, home: home, scannedBytes: nil, currentBytes: nil, platform: .macOS)) {
            XCTAssertEqual($0 as? SafetyError, .worktree(wt.path, "has uncommitted or untracked files"))
        }
    }

    func testRulesLoad() {
        let (rules, errors) = RuleLoader.loadAll(platform: .macOS)
        XCTAssertTrue(errors.isEmpty, "\(errors)")
        let ids = Set(rules.map(\.id))
        XCTAssertTrue(ids.isSuperset(of: ["claude-code-history-missing", "claude-code-history-idle", "agent-worktrees", "claude-desktop-vm"]))
        let vm = rules.first { $0.id == "claude-desktop-vm" }
        XCTAssertEqual(vm?.actions.map(\.kind), [.manual], "the VM is shown, never removed")
    }
}
#endif
