import XCTest
@testable import DevSweepCore

/// Small shared pieces: wildcards, claimed paths, saved folders and dates.
final class BasicsTests: XCTestCase {
    private var home: URL!

    override func setUpWithError() throws {
        home = FileManager.default.temporaryDirectory.appendingPathComponent("devsweep-basics-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: home, withIntermediateDirectories: true)
        addTeardownBlock { [home] in try? FileManager.default.removeItem(at: home!) }
    }

    func testWildcardsMatchLikeFnmatch() {
        XCTAssertTrue(Wildcard.matches("*", ".hidden"))
        XCTAssertTrue(Wildcard.matches("mcp-*", "mcp-chrome-1a2b"))
        XCTAssertFalse(Wildcard.matches("mcp-*", "xmcp-chrome"))
        XCTAssertTrue(Wildcard.matches("kotlin-*-x86_64-*", "kotlin-native-prebuilt-macos-x86_64-1.9.20"))
        XCTAssertTrue(Wildcard.matches("Adobe*", "Adobe"))
        XCTAssertTrue(Wildcard.matches("a?c", "abc"))
        XCTAssertFalse(Wildcard.matches("a?c", "ac"))
        XCTAssertTrue(Wildcard.matches("v[0-9].*", "v3.2"))
        XCTAssertFalse(Wildcard.matches("v[0-9].*", "vx.2"))
        XCTAssertTrue(Wildcard.matches("[!.]*", "abc"))
        XCTAssertFalse(Wildcard.matches("[!.]*", ".abc"))
        XCTAssertTrue(Wildcard.matches("a[b", "a[b"), "an unclosed [ matches itself")
        XCTAssertTrue(Wildcard.matches("*.log", "idea.log"))
        XCTAssertFalse(Wildcard.matches("*.log", "idea.log.1"))
        XCTAssertFalse(Wildcard.matches("Cache", "cache"))
    }

    func testClaimsCoverNestedPaths() {
        let claimed: Set<String> = ["/h/Library/Caches/JetBrains/IdeaIC2023.2"]
        XCTAssertTrue(Scanner.isClaimed(URL(fileURLWithPath: "/h/Library/Caches/JetBrains/IdeaIC2023.2/log"), claimed))
        XCTAssertTrue(Scanner.isClaimed(URL(fileURLWithPath: "/h/Library/Caches/JetBrains/IdeaIC2023.2"), claimed))
        XCTAssertFalse(Scanner.isClaimed(URL(fileURLWithPath: "/h/Library/Caches/JetBrains/IdeaIC2023.20"), claimed))
    }

    func testProjectFoldersFileForTheCommandLine() {
        let store = ProjectFolders(home: home)
        XCTAssertNil(store.folders, "nil means DevSweep's defaults")
        store.set(["~/Work", "~/Code"])
        XCTAssertEqual(ProjectFolders(home: home).folders, ["~/Work", "~/Code"])
        store.set(nil)
        XCTAssertNil(ProjectFolders(home: home).folders)
    }

    func testRelativeDatesReadNaturally() {
        let now = Date()
        XCTAssertTrue(Fmt.relative(now.addingTimeInterval(-3 * 86_400), to: now).contains("3 days"))
        XCTAssertTrue(Fmt.relative(now.addingTimeInterval(-70 * 86_400), to: now).contains("month"))
        XCTAssertEqual(Fmt.count(1234).filter(\.isNumber), "1234")
        XCTAssertFalse(Fmt.day(now).isEmpty)
    }
}
