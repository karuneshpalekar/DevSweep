#if canImport(SQLite3)
import XCTest
import SQLite3
@testable import DevSweepCore

final class AgentConversationTests: XCTestCase {
    private var home: URL!
    private var data: URL { home.appendingPathComponent(".gemini/antigravity") }
    private var projectsDir: URL { home.appendingPathComponent(".gemini/config/projects") }

    override func setUpWithError() throws {
        home = FileManager.default.temporaryDirectory.appendingPathComponent("devsweep-agy-\(UUID().uuidString)").resolvingSymlinksInPath()
        for d in ["Applications/Antigravity.app", ".gemini/antigravity/conversations", ".gemini/antigravity/brain",
                  ".gemini/antigravity/annotations", ".gemini/config/projects", "Code/alive", "Code/old"] {
            try FileManager.default.createDirectory(at: home.appendingPathComponent(d), withIntermediateDirectories: true)
        }
        addTeardownBlock { [home] in try? FileManager.default.removeItem(at: home!) }
    }

    private func project(_ id: String, name: String, folder: String) throws {
        let json = #"{"id":"\#(id)","name":"\#(name)","projectResources":{"resources":[{"gitFolder":{"folderUri":"\#(folder)"}}]}}"#
        try Data(json.utf8).write(to: projectsDir.appendingPathComponent("\(id).json"))
    }

    /// One conversation's files: a transcript database, a brain folder, notes.
    @discardableResult
    private func conversation(_ id: String, bytes: Int, daysAgo: Double) throws -> [URL] {
        let db = data.appendingPathComponent("conversations/\(id).db")
        try Data(repeating: 1, count: bytes).write(to: db)
        let brain = data.appendingPathComponent("brain/\(id)")
        try FileManager.default.createDirectory(at: brain, withIntermediateDirectories: true)
        try Data(repeating: 2, count: bytes).write(to: brain.appendingPathComponent("transcript.jsonl"))
        let notes = data.appendingPathComponent("annotations/\(id).pbtxt")
        try Data("x".utf8).write(to: notes)
        let date = Date().addingTimeInterval(-daysAgo * 86_400)
        for f in [db, brain, notes] { try FileManager.default.setAttributes([.modificationDate: date], ofItemAtPath: f.path) }
        return [db, brain, notes]
    }

    private func index(_ rows: [(id: String, project: String, uris: [String])]) throws {
        var db: OpaquePointer?
        XCTAssertEqual(sqlite3_open(data.appendingPathComponent("conversation_summaries.db").path, &db), SQLITE_OK)
        defer { sqlite3_close(db) }
        sqlite3_exec(db, "CREATE TABLE conversation_summaries (conversation_id text PRIMARY KEY, project_id text NOT NULL DEFAULT '', workspace_uris text NOT NULL)", nil, nil, nil)
        for r in rows {
            let uris = String(data: try JSONSerialization.data(withJSONObject: r.uris), encoding: .utf8)!
            sqlite3_exec(db, "INSERT INTO conversation_summaries VALUES ('\(r.id)', '\(r.project)', '\(uris.replacingOccurrences(of: "'", with: "''"))')", nil, nil, nil)
        }
    }

    private func rule(staleDays: Int? = nil) -> Rule {
        var spec = DetectorSpec(kind: .agentConversations)
        spec.paths = ["~/.gemini/antigravity"]
        spec.roots = ["~/.gemini/config/projects"]
        spec.staleDays = staleDays
        spec.requireApps = ["Antigravity.app"]
        spec.browser = "Antigravity"
        return Rule(id: staleDays == nil ? "antigravity-conversations-missing" : "antigravity-conversations-idle", title: "t",
             category: .ideVersions, risk: staleDays == nil ? .leftover : .holdsData, detector: spec,
             explain: Explanation(what: "", why: "", ifDeleted: ""), actions: [CleanAction(kind: .trash)])
    }

    private let gone = "11111111-1111-1111-1111-111111111111"
    private let alive = "22222222-2222-2222-2222-222222222222"
    private let old = "33333333-3333-3333-3333-333333333333"
    private let c1 = "aaaaaaaa-0000-0000-0000-000000000001", c2 = "aaaaaaaa-0000-0000-0000-000000000002"
    private let c3 = "aaaaaaaa-0000-0000-0000-000000000003", c4 = "aaaaaaaa-0000-0000-0000-000000000004"
    private let c5 = "aaaaaaaa-0000-0000-0000-000000000005", c6 = "aaaaaaaa-0000-0000-0000-000000000006"

    private func makeFixture() throws {
        try project(gone, name: "remotion", folder: home.appendingPathComponent("Code/remotion").absoluteString)
        try project(alive, name: "alive", folder: home.appendingPathComponent("Code/alive").absoluteString)
        try project(old, name: "old", folder: home.appendingPathComponent("Code/old").absoluteString)
        try conversation(c1, bytes: 300_000, daysAgo: 5)    // deleted project
        try conversation(c2, bytes: 200_000, daysAgo: 40)   // deleted project
        try conversation(c3, bytes: 100_000, daysAgo: 1)    // project still here, recent
        try conversation(c4, bytes: 100_000, daysAgo: 200)  // project still here, idle
        try conversation(c5, bytes: 100_000, daysAgo: 200)  // remote: never touched
        try conversation(c6, bytes: 100_000, daysAgo: 200)  // no project, no folder: never touched
        try index([(c1, gone, []), (c2, gone, []), (c3, alive, []), (c4, old, []),
                   (c5, "", ["vscode-remote://ssh-remote+box/home/me/app"]), (c6, "", [])])
    }

    func testDeletedProjectIsOnePieceWithAllItsConversations() throws {
        try makeFixture()
        let c = try XCTUnwrap(Detectors.agentConversations(rule(), ScanContext(home: home)).first)
        XCTAssertEqual(c.title, "Antigravity conversations for deleted projects")
        XCTAssertEqual(c.paths.count, 1, "one piece: the remotion project")
        XCTAssertEqual(c.parts?.first?.title, "remotion")
        XCTAssertTrue(c.parts?.first?.subtitle.contains("2 conversations") ?? false)
        XCTAssertTrue(c.partsSelected)
        let all = Set(([c.paths[0]] + (c.partExtras?[0] ?? [])).map(\.lastPathComponent))
        XCTAssertEqual(all, ["\(c1).db", c1, "\(c1).pbtxt", "\(c2).db", c2, "\(c2).pbtxt", "\(gone).json"],
                       "every conversation file, and the project entry so Antigravity stops listing it")
    }

    func testIdleProjectsStartUnticked() throws {
        try makeFixture()
        let c = try XCTUnwrap(Detectors.agentConversations(rule(staleDays: 90), ScanContext(home: home)).first)
        XCTAssertEqual(c.parts?.map(\.title), ["old"], "recent projects, remote and folderless conversations are left alone")
        XCTAssertFalse(c.partsSelected)
        let all = ([c.paths[0]] + (c.partExtras?[0] ?? [])).map(\.lastPathComponent)
        XCTAssertFalse(all.contains("\(old).json"), "a project that still exists stays in Antigravity")
    }

    func testScannerSizesAndCleansEveryFileOfAPiece() async throws {
        try makeFixture()
        var r = rule(); r.minSizeMB = 0
        let result = await Scanner(rules: [r], context: ScanContext(home: home)).scan()
        let f = try XCTUnwrap(result.findings.first)
        let part = try XCTUnwrap(f.parts?.first)
        XCTAssertGreaterThanOrEqual(part.size, 1_000_000, "both conversations' transcripts and brains are counted")
        XCTAssertEqual(f.paths.count, 7, "cleaning covers every file of the piece")
        XCTAssertNil(f.restricted(excluding: [part.path]), "unticking the project leaves nothing of it to clean")
    }

    func testNothingWithoutTheAppOrTheIndex() throws {
        try makeFixture()
        var r = rule()
        r.detector.requireApps = ["DevSweep Test Agent \(UUID().uuidString).app"]
        XCTAssertTrue(Detectors.agentConversations(r, ScanContext(home: home)).isEmpty, "app not installed")
        try FileManager.default.removeItem(at: data.appendingPathComponent("conversation_summaries.db"))
        XCTAssertTrue(Detectors.agentConversations(rule(), ScanContext(home: home)).isEmpty, "no conversation index")
    }

    func testRulesLoad() throws {
        let (rules, errors) = RuleLoader.loadAll()
        XCTAssertTrue(errors.isEmpty, "\(errors)")
        let idle = try XCTUnwrap(rules.first { $0.id == "antigravity-conversations-idle" })
        XCTAssertEqual(idle.detector.kind, .agentConversations)
        XCTAssertEqual(idle.detector.staleDays, 90)
        XCTAssertEqual(idle.risk, .holdsData)
        XCTAssertNotNil(rules.first { $0.id == "antigravity-conversations-missing" })
    }
}
#endif
