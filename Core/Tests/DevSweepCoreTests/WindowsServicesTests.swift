import XCTest
@testable import DevSweepCore

/// The Windows-specific pieces that are plain Swift, so they can be tested on
/// any system: Recycle Bin records, the rename-before-removal check, process
/// lists, and the detectors' Windows layouts.
final class WindowsServicesTests: XCTestCase {
    private var home: URL!
    private let fm = FileManager.default

    override func setUpWithError() throws {
        home = fm.temporaryDirectory.appendingPathComponent("devsweep-winsvc-\(UUID().uuidString)")
        try fm.createDirectory(at: home, withIntermediateDirectories: true)
        addTeardownBlock { [home] in try? FileManager.default.removeItem(at: home!) }
    }

    @discardableResult
    private func file(_ rel: String, bytes: Int = 1_200_000, text: String? = nil) throws -> URL {
        let url = home.appendingPathComponent(rel)
        try fm.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try (text.map { Data($0.utf8) } ?? Data(count: bytes)).write(to: url)
        return url
    }

    private func age(_ url: URL, _ daysAgo: Double) throws {
        let date = Date().addingTimeInterval(-daysAgo * 86_400)
        if let e = fm.enumerator(at: url, includingPropertiesForKeys: nil) {
            for case let child as URL in e { try fm.setAttributes([.modificationDate: date], ofItemAtPath: child.path) }
        }
        try fm.setAttributes([.modificationDate: date], ofItemAtPath: url.path)
    }

    private func rule(_ id: String) throws -> Rule {
        try XCTUnwrap(RuleLoader.loadAll(platform: .windows).rules.first { $0.id == id }, "no rule \(id)")
    }

    private var ctx: ScanContext { ScanContext(home: home, excludedFolders: [], platform: .windows) }

    // MARK: - Recycle Bin records

    /// A `$I` file as Windows writes it.
    private func indexData(version: Int64, path: String, size: Int64 = 1234, deleted: Date) -> Data {
        var d = Data()
        func append<T: FixedWidthInteger>(_ v: T) { withUnsafeBytes(of: v.littleEndian) { d.append(contentsOf: $0) } }
        append(version)
        append(size)
        append(Int64((deleted.timeIntervalSince1970 + 11_644_473_600) * 10_000_000))
        var units = Array(path.utf16) + [0]
        if version == 2 {
            append(UInt32(units.count))
        } else {
            units += Array(repeating: 0, count: 260 - units.count)
        }
        for u in units { append(u) }
        return d
    }

    func testParsesBothRecycleBinRecordVersions() throws {
        let when = Date(timeIntervalSince1970: 1_800_000_000)
        let v2 = try XCTUnwrap(RecycleBin.parseIndex(indexData(version: 2, path: "C:\\Users\\Me\\AppData\\Local\\pip\\Cache", deleted: when)))
        XCTAssertEqual(v2.path, "C:\\Users\\Me\\AppData\\Local\\pip\\Cache")
        XCTAssertEqual(v2.deleted.timeIntervalSince1970, when.timeIntervalSince1970, accuracy: 0.001)
        let v1 = try XCTUnwrap(RecycleBin.parseIndex(indexData(version: 1, path: "C:\\Users\\Me\\Café", deleted: when)))
        XCTAssertEqual(v1.path, "C:\\Users\\Me\\Café")
        XCTAssertNil(RecycleBin.parseIndex(Data(count: 10)))
        XCTAssertNil(RecycleBin.parseIndex(indexData(version: 9, path: "x", deleted: when)))
    }

    func testFindsWhereAnItemLandedInTheRecycleBin() throws {
        let bin = home.appendingPathComponent("$Recycle.Bin/S-1-5-21-1")
        let now = Date()
        let original = "C:\\Users\\Me\\.cache\\.puppeteer.devsweep-1a2b"
        try fm.createDirectory(at: bin, withIntermediateDirectories: true)
        try indexData(version: 2, path: "C:\\Users\\Me\\Old", deleted: now).write(to: bin.appendingPathComponent("$IAAA111"))
        try indexData(version: 2, path: "c:/users/me/.cache/.PUPPETEER.devsweep-1a2b", deleted: now.addingTimeInterval(-3600))
            .write(to: bin.appendingPathComponent("$IOLD222"))
        try indexData(version: 2, path: original, deleted: now).write(to: bin.appendingPathComponent("$IBBB333"))
        let found = RecycleBin.find(original: original, since: now.addingTimeInterval(-1), in: [bin])
        XCTAssertEqual(found?.lastPathComponent, "$RBBB333", "the newest match, not one removed earlier")
        XCTAssertNil(RecycleBin.find(original: "C:\\Users\\Me\\Nope", since: now, in: [bin]))
        XCTAssertEqual(RecycleBin.indexPath(forItem: bin.appendingPathComponent("$RBBB333"))?.lastPathComponent, "$IBBB333")
        XCTAssertNil(RecycleBin.indexPath(forItem: bin.appendingPathComponent("cache")))
    }

    func testRestoreRemovesTheRecycleBinRecord() throws {
        let bin = home.appendingPathComponent("$Recycle.Bin/S-1-5-21-1")
        let item = try file("$Recycle.Bin/S-1-5-21-1/$RCCC444/data")
        let index = try file("$Recycle.Bin/S-1-5-21-1/$ICCC444", bytes: 40)
        let original = home.appendingPathComponent("AppData/Local/pip/Cache")
        let history = HistoryStore(url: home.appendingPathComponent("history.json"))
        history.append(HistoryEntry(id: UUID(), date: Date(), title: "pip", findingID: "f", ruleID: "win-pip-cache",
                                    actionKind: .trash, actionLabel: "Move to Recycle Bin", size: 1,
                                    items: [MovedItem(original: original.path, trashed: bin.appendingPathComponent("$RCCC444").path)],
                                    command: nil, note: nil, restoredAt: nil))
        XCTAssertEqual(try history.restore(history.entries[0].id), 1)
        XCTAssertTrue(fm.fileExists(atPath: original.appendingPathComponent("data").path))
        XCTAssertFalse(fm.fileExists(atPath: item.path))
        XCTAssertFalse(fm.fileExists(atPath: index.path), "no ghost entry left in the Recycle Bin")
    }

    // MARK: - Rename before removal

    func testStagingRenamesAndRefusesWhenItCant() throws {
        let cache = try file("AppData/Local/zig/o/x").deletingLastPathComponent().deletingLastPathComponent()
        let staged = try RecycleBin.stageForRemoval(cache)
        XCTAssertFalse(fm.fileExists(atPath: cache.path))
        XCTAssertTrue(fm.fileExists(atPath: staged.appendingPathComponent("o/x").path))
        XCTAssertTrue(staged.lastPathComponent.hasPrefix(".zig.devsweep-"))
        XCTAssertThrowsError(try RecycleBin.stageForRemoval(cache)) {
            guard case .inUse? = $0 as? SafetyError else { return XCTFail("\($0)") }
        }
    }

    // MARK: - Processes

    func testParsesWindowsProcessList() {
        let text = "System Idle Process\t\r\nCode.exe\t\"C:\\Users\\Me\\AppData\\Local\\Programs\\Microsoft VS Code\\Code.exe\" --type=renderer\r\n"
            + "qemu-system-x86_64.exe\tC:\\Android\\emulator\\qemu\\qemu-system-x86_64.exe -avd Pixel_6\r\nollama app.exe\t\r\n"
        let p = Processes.parseWindows(text)
        XCTAssertEqual(p.names, ["system idle process", "code", "qemu-system-x86_64", "ollama app"])
        XCTAssertTrue(ScanContext.isRunning("Code", appNames: p.names, bundleNames: [], processArgs: p.commandLines))
        XCTAssertTrue(ScanContext.isRunning("qemu-system-x86_64", appNames: p.names, bundleNames: [], processArgs: p.commandLines))
        XCTAssertTrue(ScanContext.isRunning("ollama app", appNames: p.names, bundleNames: [], processArgs: p.commandLines))
        XCTAssertFalse(ScanContext.isRunning("Cursor", appNames: p.names, bundleNames: [], processArgs: p.commandLines))
    }

    func testProjectFoldersFileForTheCommandLineAndWindows() {
        let store = ProjectFolders(home: home)
        XCTAssertNil(store.folders, "nil means DevSweep's defaults")
        store.set(["~/source/repos", "~/Code"])
        XCTAssertEqual(ProjectFolders(home: home).folders, ["~/source/repos", "~/Code"])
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

    // MARK: - Detectors with a Windows layout

    func testBrowserCachesInsideEachProfile() throws {
        let root = "AppData/Local/Google/Chrome/User Data"
        try file("\(root)/Local State", text: """
        {"profile":{"last_used":"Default","info_cache":{"Default":{"name":"Me"},"Profile 2":{"name":"Work","user_name":"me@work.example"}}}}
        """)
        try file("\(root)/Default/Cache/Cache_Data/f_0001")
        try file("\(root)/Default/Bookmarks", bytes: 100)
        try file("\(root)/Profile 2/Cache/Cache_Data/f_0001")
        try file("\(root)/GrShaderCache/data_0")
        try file("\(root)/Crashpad/Cache/x")
        let found = Detectors.run(try rule("win-chrome-cache"), ctx)
        let c = try XCTUnwrap(found.first)
        // Compared from the profile folder down: macOS may report the temp folder as /private/var.
        XCTAssertEqual(c.paths.map { $0.pathComponents.suffix(2).joined(separator: "/") },
                       ["Default/Cache", "Profile 2/Cache"], "only profiles' Cache folders")
        XCTAssertEqual(c.parts?.map(\.title), ["Me", "Work"])
    }

    func testWorkspaceDataForDeletedProjectsSaysPC() throws {
        try file("AppData/Local/Programs/cursor/Cursor.exe")
        let dir = "AppData/Roaming/Cursor/User/workspaceStorage/abc123"
        let gone = home.appendingPathComponent("source/repos/Gone")
        try file("\(dir)/workspace.json", text: "{\"folder\":\"\(gone.absoluteString)\"}")
        try file("\(dir)/state.vscdb", bytes: 2_000_000)
        let found = Detectors.run(try rule("win-cursor-workspaces-missing"), ctx)
        XCTAssertEqual(found.first?.paths.map(\.lastPathComponent), ["abc123"])
        XCTAssertTrue(found.first?.parts?.first?.subtitle.contains("no longer on this PC") ?? false)
    }

    func testAndroidSystemImagesUseTheWindowsSDK() throws {
        let sdk = "AppData/Local/Android/Sdk/system-images"
        try file("\(sdk)/android-30/google_apis/x86_64/system.img")
        try file("\(sdk)/android-34/google_apis/x86_64/system.img")
        try file(".android/avd/Pixel.avd/config.ini", text: "image.sysdir.1=system-images\\android-34\\google_apis\\x86_64\\\n")
        let found = Detectors.run(try rule("win-android-system-images"), ctx)
        XCTAssertTrue(found.contains { $0.facts["level"] == "API 30" })
    }

    func testOldJDKsInDotJdks() throws {
        try file(".jdks/corretto-1.8.0_402/release", text: "JAVA_VERSION=\"1.8.0_402\"\n")
        try file(".jdks/temurin-21.0.2/release", text: "JAVA_VERSION=\"21.0.2\"\n")
        let found = Detectors.run(try rule("win-old-jdks"), ctx)
        XCTAssertEqual(found.map(\.facts["major"]), ["8"])
    }
}

/// Phase 5: things DevSweep only explains on Windows, never removes itself.
final class WindowsExtrasTests: XCTestCase {
    private var home: URL!

    override func setUpWithError() throws {
        home = FileManager.default.temporaryDirectory.appendingPathComponent("devsweep-winx-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: home, withIntermediateDirectories: true)
        addTeardownBlock { [home] in try? FileManager.default.removeItem(at: home!) }
    }

    private func file(_ rel: String) throws {
        let url = home.appendingPathComponent(rel)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(count: 10).write(to: url)
    }

    private func rule(_ id: String) throws -> Rule {
        try XCTUnwrap(RuleLoader.loadAll(platform: .windows).rules.first { $0.id == id }, "no rule \(id)")
    }

    func testSystemFilesAndLinuxDisksOnlyGetInstructions() throws {
        for id in ["win-wsl-disks", "win-hibernation-file", "win-update-downloads"] {
            let r = try rule(id)
            XCTAssertEqual(r.actions.map(\.kind), [.manual], "\(id) must never be removed by DevSweep")
            XCTAssertFalse(r.actions[0].command?.isEmpty ?? true, "\(id) shows the commands to run")
        }
        XCTAssertEqual(try rule("win-hibernation-file").risk, .needsAdmin)
        XCTAssertEqual(try rule("win-wsl-disks").risk, .holdsData)
    }

    func testFindsEachLinuxDisk() throws {
        try file("AppData/Local/Packages/CanonicalGroupLimited.Ubuntu22.04LTS_79rhkp1fndgsc/LocalState/ext4.vhdx")
        try file("AppData/Local/Docker/wsl/disk/docker_data.vhdx")
        try file("AppData/Local/Packages/Other.App_123/LocalState/settings.dat")
        let found = Detectors.run(try rule("win-wsl-disks"), ScanContext(home: home, excludedFolders: [], platform: .windows))
        XCTAssertEqual(found.count, 2, "one item per disk")
        XCTAssertEqual(Set(found.flatMap(\.paths).map(\.lastPathComponent)), ["ext4.vhdx", "docker_data.vhdx"])
    }

    func testVisualStudioCachesAndOldVersions() throws {
        try file("AppData/Local/Microsoft/VisualStudio/16.0_1a2b3c4d/ComponentModelCache/Microsoft.VisualStudio.Default.cache")
        try file("AppData/Local/Microsoft/VisualStudio/17.0_5e6f7a8b/ComponentModelCache/Microsoft.VisualStudio.Default.cache")
        try file("AppData/Local/Microsoft/VisualStudio/17.0_5e6f7a8b/privateregistry.bin")
        let ctx = ScanContext(home: home, excludedFolders: [], platform: .windows)
        XCTAssertEqual(Detectors.run(try rule("win-visual-studio-component-cache"), ctx).flatMap(\.paths).count, 2)
        let old = Detectors.run(try rule("win-visual-studio-old"), ctx)
        XCTAssertEqual(old.flatMap(\.paths).map(\.lastPathComponent), ["16.0_1a2b3c4d"])
        XCTAssertEqual(old.first?.facts["newest"], "17.0")
    }
}
