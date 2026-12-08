import XCTest
@testable import DevSweepCore

/// The checks made before anything is listed or removed: git-tracked build
/// folders, CACHEDIR.TAG, files a program has open, links and size changes,
/// and folders the user excluded.
final class SafetyCheckTests: XCTestCase {
    private var home: URL!
    private let fm = FileManager.default

    override func setUpWithError() throws {
        home = fm.temporaryDirectory.appendingPathComponent("devsweep-safety-\(UUID().uuidString)")
        try fm.createDirectory(at: home, withIntermediateDirectories: true)
        addTeardownBlock { [home] in try? FileManager.default.removeItem(at: home!) }
    }

    @discardableResult
    private func file(_ rel: String, bytes: Int = 10, text: String? = nil) throws -> URL {
        let url = home.appendingPathComponent(rel)
        try fm.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try (text.map { Data($0.utf8) } ?? Data(count: bytes)).write(to: url)
        return url
    }

    private func ageTree(_ url: URL, _ daysAgo: Double) throws {
        let date = Date().addingTimeInterval(-daysAgo * 86_400)
        if let e = fm.enumerator(at: url, includingPropertiesForKeys: nil) {
            for case let child as URL in e { try fm.setAttributes([.modificationDate: date], ofItemAtPath: child.path) }
        }
        try fm.setAttributes([.modificationDate: date], ofItemAtPath: url.path)
    }

    private func gitInit(_ dir: URL, add paths: [String]) throws {
        try XCTSkipIf(Shell.locate("git") == nil, "git isn't installed")
        XCTAssertTrue(Shell.run(["git", "-C", dir.path, "init", "-q"]).ok)
        if !paths.isEmpty { XCTAssertTrue(Shell.run(["git", "-C", dir.path, "add", "-f", "--"] + paths).ok) }
    }

    private static let tag = "Signature: 8a477f597d28d172789f06886806bc55\n# This file is a cache directory tag.\n"

    private func finding(_ paths: [URL], size: Int64, parts: [FindingPart]? = nil) -> Finding {
        Finding(id: "t:1", ruleID: "t", title: "Test", subtitle: "", category: .packageCaches, risk: .rebuilds,
                paths: paths.map(\.path), size: size, explanation: Explanation(what: "", why: "", ifDeleted: ""),
                checks: [], actions: [CleanAction(kind: .delete)], blockingApps: [], blockers: [], parts: parts)
    }

    private func cleaner(openUsers: [String]? = nil) -> Cleaner {
        let c = Cleaner(history: HistoryStore(url: home.appendingPathComponent("history.json")), home: home)
        c.openFileUsers = { _ in openUsers }
        return c
    }

    private func clean(_ f: Finding, with c: Cleaner, context: ScanContext? = nil) -> ActionOutcome {
        c.run([PlannedAction(finding: f, action: CleanAction(kind: .delete))], context: context ?? ScanContext(home: home, excludedFolders: [], platform: .macOS))[0]
    }

    // MARK: - CACHEDIR.TAG and git

    func testCacheDirTag() throws {
        try file("a/build/CACHEDIR.TAG", text: Self.tag)
        try file("b/build/CACHEDIR.TAG", text: "not a real tag")
        XCTAssertTrue(Safety.hasCacheDirTag(home.appendingPathComponent("a/build")))
        XCTAssertFalse(Safety.hasCacheDirTag(home.appendingPathComponent("b/build")))
        XCTAssertFalse(Safety.hasCacheDirTag(home.appendingPathComponent("c/build")))
    }

    func testTrackedFilesAreCountedFromTheRepository() throws {
        let project = home.appendingPathComponent("Code/app")
        try file("Code/app/build/generated.swift")
        try file("Code/app/dist/bundle.js")
        try gitInit(project, add: ["build/generated.swift"])
        XCTAssertEqual(Safety.trackedFileCount(in: project.appendingPathComponent("build")), 1)
        XCTAssertEqual(Safety.trackedFileCount(in: project.appendingPathComponent("dist")), 0)
        XCTAssertEqual(Safety.trackedFileCount(in: home.appendingPathComponent("not-a-repo/build")), 0)
    }

    func testCleanerRefusesBuildFolderWithTrackedFiles() throws {
        let project = home.appendingPathComponent("Code/app")
        let build = try file("Code/app/build/keep.txt").deletingLastPathComponent()
        try gitInit(project, add: ["build/keep.txt"])
        let outcome = clean(finding([build], size: 10), with: cleaner())
        XCTAssertFalse(outcome.succeeded)
        XCTAssertTrue(outcome.message.contains("tracked by git"), outcome.message)
        XCTAssertTrue(fm.fileExists(atPath: build.path))
    }

    // MARK: - Idle project build output

    private func buildRule() throws -> Rule {
        try XCTUnwrap(RuleLoader.loadAll(platform: .macOS).rules.first { $0.id == "stale-build-output" })
    }

    func testBuildOutputNeedsAManifestOrCacheDirTagAndNoTrackedFiles() throws {
        // Rust project: target next to Cargo.toml.
        try file("Code/rusty/Cargo.toml")
        try file("Code/rusty/target/debug/app", bytes: 100)
        // A dist folder tagged by its tool.
        try file("Code/web/dist/CACHEDIR.TAG", text: Self.tag)
        try file("Code/web/dist/app.js")
        // A build folder with no tag: could be anything, so it stays.
        try file("Code/docs/build/index.html")
        // A tagged build folder whose files are in git.
        try file("Code/tracked/build/CACHEDIR.TAG", text: Self.tag)
        try file("Code/tracked/build/schema.json")
        try gitInit(home.appendingPathComponent("Code/tracked"), add: ["build/schema.json"])
        for p in ["Code/rusty", "Code/web", "Code/docs", "Code/tracked"] { try ageTree(home.appendingPathComponent(p), 60) }

        let found = Detectors.run(try buildRule(), ScanContext(home: home, projectRoots: ["~/Code"], excludedFolders: [], platform: .macOS))
        XCTAssertEqual(Set(found.flatMap(\.paths).map { $0.deletingLastPathComponent().lastPathComponent }), ["rusty", "web"])
        let web = try XCTUnwrap(found.first { $0.facts["project"] == "web" })
        XCTAssertTrue(web.checks.contains { $0.text.contains("CACHEDIR.TAG") })
        if Shell.locate("git") != nil { XCTAssertTrue(web.checks.contains { $0.text.contains("tracked by git") }) }
    }

    func testIdleProjectsSkipExcludedFolders() throws {
        try file("Code/client/app/package.json")
        try file("Code/client/app/node_modules/x/index.js")
        try file("Code/mine/app/package.json")
        try file("Code/mine/app/node_modules/x/index.js")
        try ageTree(home.appendingPathComponent("Code"), 60)
        let r = try XCTUnwrap(RuleLoader.loadAll(platform: .macOS).rules.first { $0.id == "stale-project-artifacts" })
        let found = Detectors.run(r, ScanContext(home: home, projectRoots: ["~/Code"], excludedFolders: ["~/Code/client"], platform: .macOS))
        XCTAssertEqual(found.flatMap(\.paths).map { $0.path.contains("/mine/") }, [true])
    }

    // MARK: - Excluded folders

    func testExcludedFoldersStoreRoundTrips() {
        let store = ExcludedFolders(home: home)
        XCTAssertEqual(store.folders, [])
        store.add("~/Work/client")
        store.add("~/Work/client")
        store.add("/Volumes/Big")
        let again = ExcludedFolders(home: home)
        XCTAssertEqual(again.folders, ["~/Work/client", "/Volumes/Big"])
        XCTAssertEqual(again.paths, [home.appendingPathComponent("Work/client").path, "/Volumes/Big"])
        XCTAssertTrue(ExcludedFolders.contains(home.appendingPathComponent("Work/client/x/node_modules").path, in: again.paths))
        XCTAssertFalse(ExcludedFolders.contains(home.appendingPathComponent("Work/client-2").path, in: again.paths), "a prefix of a name isn't inside")
        again.remove("~/Work/client")
        XCTAssertEqual(ExcludedFolders(home: home).folders, ["/Volumes/Big"])
        // ScanContext reads the saved list for its home folder.
        XCTAssertEqual(ScanContext(home: home, platform: .macOS).excludedFolders, ["/Volumes/Big"])
    }

    func testScannerLeavesOutExcludedFolders() async throws {
        try file(".cache/uv/wheels/a", bytes: 2_000_000)
        try file("Library/Caches/pip/http/b", bytes: 2_000_000)
        let rules = RuleLoader.loadAll(platform: .macOS).rules.filter { ["uv-cache", "pip-cache"].contains($0.id) }.map { r -> Rule in
            var r = r; r.minSizeMB = 0; return r
        }
        let scanner = Scanner(rules: rules, context: ScanContext(home: home, excludedFolders: ["~/.cache"], platform: .macOS))
        scanner.openFiles = { OpenFiles() }
        let result = await scanner.scan()
        XCTAssertEqual(result.findings.map(\.ruleID), ["pip-cache"])
    }

    func testProjectsListSkipsExcludedFolders() throws {
        try gitInit(try file("Code/a/README").deletingLastPathComponent(), add: [])
        try gitInit(try file("Code/secret/b/README").deletingLastPathComponent(), add: [])
        let clones = ProjectScanner.scanLocal(roots: [home.appendingPathComponent("Code")],
                                              excluded: [home.appendingPathComponent("Code/secret").path])
        XCTAssertEqual(clones.map(\.path.lastPathComponent), ["a"])
    }

    func testCleanerRefusesExcludedFolder() throws {
        let cache = try file(".cache/zig/o/x").deletingLastPathComponent().deletingLastPathComponent()
        let ctx = ScanContext(home: home, excludedFolders: ["~/.cache"], platform: .macOS)
        let outcome = clean(finding([cache], size: 10), with: cleaner(), context: ctx)
        XCTAssertFalse(outcome.succeeded)
        XCTAssertTrue(fm.fileExists(atPath: cache.path))
    }

    // MARK: - Open files

    func testLsofOutputParsing() {
        let text = """
        p101
        cnode
        f12
        n/Users/me/.cache/uv/lock
        f13
        n/Users/me/Code/app/node_modules/.bin/vite
        p102
        cmdworker_shared
        f4
        n/Users/me/.cache/zig/x
        p103
        cPython
        f3
        n/Users/me/.cache/uv/wheels/a.whl
        f4
        nlocalhost:5000
        """
        let open = OpenFiles.parse(text)
        XCTAssertEqual(open.users(of: "/Users/me/.cache/uv"), ["Python", "node"])
        XCTAssertEqual(open.users(of: "/Users/me/.cache/zig"), [], "Spotlight indexing doesn't count")
        XCTAssertEqual(open.users(of: "/Users/me/.cache/u"), [], "a name prefix isn't inside")
        XCTAssertEqual(open.users(of: "/Users/me/Code/app/node_modules"), ["node"])
    }

    func testScannerLeavesOutWhatIsOpen() async throws {
        let busy = try file("Library/Caches/ms-playwright-mcp/mcp-chrome-1/Default/Cache/data", bytes: 2_000_000)
            .deletingLastPathComponent()
        let idle = try file("Library/Caches/ms-playwright-mcp/mcp-chrome-2/Default/Cache/data", bytes: 2_000_000)
            .deletingLastPathComponent()
        var r = try XCTUnwrap(RuleLoader.loadAll(platform: .macOS).rules.first { $0.id == "playwright-mcp-caches" })
        r.minSizeMB = 0
        r.blockers = []
        let scanner = Scanner(rules: [r], context: ScanContext(home: home, excludedFolders: [], platform: .macOS))
        scanner.openFiles = { OpenFiles(holders: [busy.path + "/data_1": ["Google Chrome for Testing"]]) }
        let first = await scanner.scan().findings.first
        let f = try XCTUnwrap(first)
        XCTAssertEqual(f.paths, [idle.path], "the busy profile's cache is left out")
        XCTAssertTrue(f.checks.contains { $0.status == .warning && $0.text.contains("Google Chrome for Testing has files open") })

        // When everything is open, the item stays so the reason shows.
        scanner.openFiles = { OpenFiles(holders: [busy.path: ["Chrome"], idle.path + "/x": ["Chrome"]]) }
        let again = await scanner.scan().findings.first
        let all = try XCTUnwrap(again)
        XCTAssertEqual(Set(all.paths), [busy.path, idle.path])
        XCTAssertTrue(all.checks.contains { $0.text.contains("skips it until") })
        XCTAssertEqual(all.blockingApps, [], "process names aren't offered as Quit buttons")
    }

    func testCleanerRefusesWhatIsOpen() throws {
        let cache = try file(".cache/uv/wheels/a").deletingLastPathComponent().deletingLastPathComponent()
        let outcome = clean(finding([cache], size: 10), with: cleaner(openUsers: ["uv"]))
        XCTAssertFalse(outcome.succeeded)
        XCTAssertTrue(outcome.message.contains("uv has files open"), outcome.message)
        XCTAssertTrue(fm.fileExists(atPath: cache.path))

        // lsof couldn't tell in time: the other checks still apply, and it goes ahead.
        XCTAssertTrue(clean(finding([cache], size: 10), with: cleaner(openUsers: nil)).succeeded)
        XCTAssertFalse(fm.fileExists(atPath: cache.path))
    }

    // MARK: - Re-checks before removal

    func testSizeClasses() {
        XCTAssertEqual(Safety.sizeClass(0), 0)
        XCTAssertEqual(Safety.sizeClass(900_000), 0)
        XCTAssertEqual(Safety.sizeClass(3_000_000), 2)
        XCTAssertTrue(Safety.sameSizeClass(100_000_000, 150_000_000), "a cache that kept filling")
        XCTAssertTrue(Safety.sameSizeClass(100_000_000, 10_000_000), "smaller is fine")
        XCTAssertFalse(Safety.sameSizeClass(100_000_000, 1_000_000_000))
    }

    func testCleanerRefusesWhatGrewFarPastTheScan() throws {
        let dir = try file(".cache/zig/big", bytes: 8_000_000).deletingLastPathComponent()
        let outcome = clean(finding([dir], size: 100_000), with: cleaner())
        XCTAssertFalse(outcome.succeeded)
        XCTAssertTrue(outcome.message.contains("much bigger"), outcome.message)
        XCTAssertTrue(fm.fileExists(atPath: dir.path))

        // A size that was only "at least" can't be compared.
        var f = finding([dir], size: 100_000)
        f.sizeIsLowerBound = true
        XCTAssertTrue(clean(f, with: cleaner()).succeeded)
    }

    func testCleanerRefusesLinksLeadingOutOfHome() throws {
        let outside = fm.temporaryDirectory.appendingPathComponent("devsweep-outside-\(UUID().uuidString)")
        try fm.createDirectory(at: outside.appendingPathComponent("zig"), withIntermediateDirectories: true)
        try Data(count: 10).write(to: outside.appendingPathComponent("zig/x"))
        addTeardownBlock { try? FileManager.default.removeItem(at: outside) }
        // ~/.cache is a link to another disk; ~/.cache/zig resolves outside home.
        try fm.createSymbolicLink(at: home.appendingPathComponent(".cache"), withDestinationURL: outside)
        let target = home.appendingPathComponent(".cache/zig")
        XCTAssertThrowsError(try Safety.recheck(target, home: home, scannedBytes: nil, currentBytes: nil)) {
            // macOS catches it in the link check; Linux's path tidying already follows the link.
            switch $0 as? SafetyError {
            case .linksOutsideHome, .outsideHome: break
            default: XCTFail("unexpected \($0)")
            }
        }
        XCTAssertFalse(clean(finding([target], size: 10), with: cleaner()).succeeded)
        XCTAssertTrue(fm.fileExists(atPath: outside.appendingPathComponent("zig/x").path))
    }

    func testRecheckSkipsWhatIsAlreadyGone() throws {
        XCTAssertFalse(try Safety.recheck(home.appendingPathComponent(".cache/gone"), home: home, scannedBytes: nil, currentBytes: nil))
    }
}
