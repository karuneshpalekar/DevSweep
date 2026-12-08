import XCTest
@testable import DevSweepCore

final class WorkspaceTests: XCTestCase {
    private var home: URL!
    private let storage = "Library/Application Support/Cursor/User/workspaceStorage"

    override func setUpWithError() throws {
        home = FileManager.default.temporaryDirectory.appendingPathComponent("devsweep-ws-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: home.appendingPathComponent("Applications/Cursor.app"), withIntermediateDirectories: true)
        addTeardownBlock { [home] in try? FileManager.default.removeItem(at: home!) }
    }

    /// A workspace-storage entry for `project`, last written `daysAgo`.
    private func entry(_ hash: String, project: String, daysAgo: Double, key: String = "folder") throws {
        let dir = home.appendingPathComponent(storage).appendingPathComponent(hash)
        try FileManager.default.createDirectory(at: dir.appendingPathComponent("chatSessions"), withIntermediateDirectories: true)
        let uri = project.hasPrefix("vscode-remote:") ? project : URL(fileURLWithPath: project).absoluteString
        try Data("{\"\(key)\":\"\(uri)\"}".utf8).write(to: dir.appendingPathComponent("workspace.json"))
        try Data(repeating: 1, count: 1_500_000).write(to: dir.appendingPathComponent("state.vscdb"))
        let date = Date().addingTimeInterval(-daysAgo * 86_400)
        for f in ["workspace.json", "state.vscdb", ""] {
            try FileManager.default.setAttributes([.modificationDate: date], ofItemAtPath: dir.appendingPathComponent(f).path)
        }
    }

    private func rule(staleDays: Int?) -> Rule {
        var spec = DetectorSpec(kind: .workspaceStorage)
        spec.browser = "Cursor"
        spec.paths = ["~/\(storage)"]
        spec.requireApps = ["Cursor.app"]
        spec.staleDays = staleDays
        return Rule(id: staleDays == nil ? "cursor-workspaces-missing" : "cursor-workspaces-idle", title: "t",
                    category: .ideVersions, risk: staleDays == nil ? .leftover : .holdsData, detector: spec,
                    explain: Explanation(what: "", why: "", ifDeleted: ""), actions: [CleanAction(kind: .trash)])
    }

    private func setUpProjects() throws {
        let alive = home.appendingPathComponent("Code/alive")
        let old = home.appendingPathComponent("Code/old-but-here")
        try FileManager.default.createDirectory(at: alive, withIntermediateDirectories: true)
        try FileManager.default.createDirectory(at: old, withIntermediateDirectories: true)
        try entry("a1", project: alive.path, daysAgo: 2)
        try entry("b2", project: old.path, daysAgo: 200)
        try entry("c3", project: home.appendingPathComponent("Code/deleted").path, daysAgo: 5)
        try entry("d4", project: home.appendingPathComponent("Code/team.code-workspace").path, daysAgo: 400, key: "workspace")
        try entry("e5", project: "vscode-remote://ssh-remote+box/home/me/app", daysAgo: 300)
    }

    func testDeletedProjectsAreOneItemWithTickedParts() throws {
        try setUpProjects()
        let found = Detectors.workspaceStorage(rule(staleDays: nil), ScanContext(home: home, platform: .macOS))
        let c = try XCTUnwrap(found.first)
        XCTAssertEqual(found.count, 1)
        XCTAssertEqual(c.title, "Cursor data for deleted projects")
        XCTAssertEqual(Set(c.paths.map(\.lastPathComponent)), ["c3", "d4"], "only projects whose folder is gone; remote ones are skipped")
        XCTAssertEqual(Set(c.parts?.map(\.title) ?? []), ["deleted", "team"])
        XCTAssertTrue(c.partsSelected)
    }

    func testIdleProjectsStartUnticked() async throws {
        try setUpProjects()
        let found = Detectors.workspaceStorage(rule(staleDays: 90), ScanContext(home: home, platform: .macOS))
        let c = try XCTUnwrap(found.first)
        XCTAssertEqual(c.paths.map(\.lastPathComponent), ["b2"], "exists, not opened for 200 days; the recent one stays out")
        XCTAssertFalse(c.partsSelected)
        XCTAssertTrue(c.checks.contains { $0.text.contains("AI chat history") })

        var r = rule(staleDays: 90); r.minSizeMB = 1
        let result = await Scanner(rules: [r], context: ScanContext(home: home, platform: .macOS)).scan()
        let part = try XCTUnwrap(result.findings.first?.parts?.first)
        XCTAssertFalse(part.selectedByDefault)
        XCTAssertGreaterThan(part.size, 1_400_000)
    }

    func testNothingWhenTheEditorIsntInstalled() throws {
        try setUpProjects()
        try FileManager.default.removeItem(at: home.appendingPathComponent("Applications/Cursor.app"))
        var r = rule(staleDays: nil)
        r.detector.requireApps = ["Cursor-\(UUID().uuidString).app"]
        // The paths detector checks requireApps; the workspace detector is guarded by the same rule field.
        XCTAssertTrue(Detectors.run(r, ScanContext(home: home, platform: .macOS)).isEmpty)
    }

    func testRulesLoad() {
        let (rules, errors) = RuleLoader.loadAll(platform: .macOS)
        XCTAssertTrue(errors.isEmpty, "\(errors)")
        let ids = Set(rules.map(\.id))
        for id in ["vscode-workspaces-missing", "vscode-workspaces-idle", "cursor-workspaces-missing", "cursor-workspaces-idle",
                   "antigravity-workspaces-missing", "antigravity-workspaces-idle", "cursor-global-state", "antigravity-global-state"] {
            XCTAssertTrue(ids.contains(id), id)
        }
        let cursorIdle = rules.first { $0.id == "cursor-workspaces-idle" }
        XCTAssertEqual(cursorIdle?.detector.staleDays, 90)
        XCTAssertEqual(cursorIdle?.risk, .holdsData)
        XCTAssertEqual(rules.first { $0.id == "cursor-global-state" }?.actions.first?.kind, .manual, "never deleted, only explained")
    }

    func testProjectNames() {
        XCTAssertEqual(Detectors.projectName(URL(fileURLWithPath: "/a/Workspaces/17/workspace.json")), "Untitled workspace")
        XCTAssertEqual(Detectors.projectName(URL(fileURLWithPath: "/a/team.code-workspace")), "team")
        XCTAssertEqual(Detectors.projectName(URL(fileURLWithPath: "/a/my-app")), "my-app")
    }
}
