import Foundation
import XCTest
#if os(Windows)
import WinSDK
#endif
@testable import DevSweepCore

/// Backdates a file or folder. Foundation on Windows can't change a folder's
/// date (it opens folders without the flag Windows requires), so there the
/// date is set directly.
func setModificationDate(_ date: Date, _ path: String) throws {
    #if os(Windows)
    let native = FS.nativePath(URL(fileURLWithPath: path))
    let handle = native.withCString(encodedAs: UTF16.self) {
        CreateFileW($0, DWORD(FILE_WRITE_ATTRIBUTES), DWORD(FILE_SHARE_READ | FILE_SHARE_WRITE | FILE_SHARE_DELETE),
                    nil, DWORD(OPEN_EXISTING), DWORD(FILE_FLAG_BACKUP_SEMANTICS), nil)
    }
    guard let handle, handle != INVALID_HANDLE_VALUE else {
        throw CocoaError(.fileWriteNoPermission, userInfo: [NSFilePathErrorKey: path])
    }
    defer { CloseHandle(handle) }
    // FILETIME counts 100 ns steps from 1601-01-01.
    let ticks = UInt64((date.timeIntervalSince1970 + 11_644_473_600) * 10_000_000)
    var ft = FILETIME(dwLowDateTime: DWORD(ticks & 0xFFFF_FFFF), dwHighDateTime: DWORD(ticks >> 32))
    guard SetFileTime(handle, nil, nil, &ft) else {
        throw CocoaError(.fileWriteUnknown, userInfo: [NSFilePathErrorKey: path])
    }
    #else
    try FileManager.default.setAttributes([.modificationDate: date], ofItemAtPath: path)
    #endif
}

/// Shell finds and runs tools the way the cleaner and git checks need, on
/// every system. If this fails, the git-based safety tests can't mean much.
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
