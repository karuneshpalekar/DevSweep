import Foundation
import XCTest
@testable import DevSweepCore

/// Backdates a file or folder.
func setModificationDate(_ date: Date, _ path: String) throws {
    try FileManager.default.setAttributes([.modificationDate: date], ofItemAtPath: path)
}

/// Shell finds and runs tools the way the cleaner and git checks need. If this fails, the git-based safety tests can't mean much.
final class ShellTests: XCTestCase {
    func testFindsAndRunsGit() throws {
        let git = Shell.locate("git")
        XCTAssertNotNil(git, "git not found on: \(Shell.searchPaths.prefix(8).joined(separator: " | "))")
        let res = Shell.run(["git", "--version"])
        XCTAssertTrue(res.ok, "status \(res.status), stderr: \(res.stderr), located at \(git ?? "nowhere")")
        XCTAssertTrue(res.stdout.hasPrefix("git version"), res.stdout)
    }

    func testGitWorksInATempRepository() throws {
        let dir = FileManager.default.temporaryDirectory.appendingPathComponent("devsweep-git-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
        addTeardownBlock { try? FileManager.default.removeItem(at: dir) }
        let res = Shell.run(["git", "-C", dir.path, "init", "-q"])
        XCTAssertTrue(res.ok, "git -C \(dir.path) init: status \(res.status), \(res.stderr)")
    }
}
