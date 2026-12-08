import XCTest
@testable import DevSweepCore

/// Windows support that doesn't need Windows: the rule packs, platform
/// filtering, wildcards, install checks and the protected list, run against a
/// fake user folder laid out like C:\Users\me.
final class WindowsTests: XCTestCase {
    private var home: URL!
    private let fm = FileManager.default

    override func setUpWithError() throws {
        home = fm.temporaryDirectory.appendingPathComponent("devsweep-win-\(UUID().uuidString)")
        try fm.createDirectory(at: home, withIntermediateDirectories: true)
        addTeardownBlock { [home] in try? FileManager.default.removeItem(at: home!) }
    }

    @discardableResult
    private func file(_ rel: String, bytes: Int = 1_200_000, daysAgo: Double? = nil) throws -> URL {
        let url = home.appendingPathComponent(rel)
        try fm.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(count: bytes).write(to: url)
        if let daysAgo { try age(url, daysAgo) }
        return url
    }

    private func age(_ url: URL, _ daysAgo: Double) throws {
        let date = Date().addingTimeInterval(-daysAgo * 86_400)
        if let e = fm.enumerator(at: url, includingPropertiesForKeys: nil) {
            for case let child as URL in e { try setModificationDate(date, child.path) }
        }
        try setModificationDate(date, url.path)
    }

    private var windowsRules: [Rule] { RuleLoader.loadAll(platform: .windows).rules }

    private func scan(_ ids: Set<String>? = nil) async -> [Finding] {
        let rules = windowsRules.filter { ids?.contains($0.id) ?? true }.map { r -> Rule in var r = r; r.minSizeMB = 0; return r }
        let scanner = Scanner(rules: rules, context: ScanContext(home: home, projectRoots: ["~/source/repos"],
                                                                  excludedFolders: [], platform: .windows))
        scanner.openFiles = { OpenFiles() }
        return await scanner.scan().findings
    }

    // MARK: - Rule packs and platforms

    func testWindowsPacksLoadOnlyOnWindows() {
        let (win, errors) = RuleLoader.loadAll(platform: .windows)
        XCTAssertEqual(errors, [])
        XCTAssertGreaterThan(win.count, 40)
        XCTAssertEqual(Set(win.map(\.id)).count, win.count, "rule ids must be unique")
        for r in win {
            XCTAssertEqual(r.platforms, [.windows], "\(r.id) is in a Windows pack but not marked for Windows")
            XCTAssertTrue(r.id.hasPrefix("win-"), "\(r.id): Windows rule ids start with win- so they never replace a macOS rule")
            XCTAssertFalse(r.actions.isEmpty, "\(r.id) has no actions")
            if r.risk == .holdsData {
                XCTAssertTrue([[.trash], [.manual]].contains(r.actions.map(\.kind)),
                              "\(r.id) holds data, so only the Recycle Bin, or instructions")
            }
            for p in (r.detector.paths ?? []) + (r.detector.parents ?? []) {
                XCTAssertFalse(p.contains("Library/"), "\(r.id) uses a macOS path: \(p)")
            }
        }
        let mac = RuleLoader.loadAll(platform: .macOS).rules
        XCTAssertFalse(mac.contains { $0.id.hasPrefix("win-") }, "Windows rules stay off the Mac")
        XCTAssertFalse(win.contains { $0.platforms == nil }, "macOS rules stay off Windows")
        XCTAssertEqual(RuleLoader.defaultProjectRoots(for: .windows).first, "~/source/repos")
    }

    func testNoWindowsRuleReachesCredentialsOrToolchains() {
        let forbidden = ["~/.ssh", "~/.aws", "~/.azure", "~/.m2/repository", "~/.claude", "~/.codex", "~/.gemini", "~/.docker",
                         "~/.kube/config", "~/.rustup", "~/.cargo/bin", "~/.android/avd", "~/.android/debug.keystore",
                         "~/AppData/Roaming/Code/User", "~/AppData/Roaming/Cursor/User", "~/AppData/Roaming/Microsoft",
                         "~/AppData/Local/Microsoft/Credentials", "~/AppData/Local/Microsoft/Vault",
                         "~/AppData/Local/Microsoft/Windows", "~/AppData/Local/Microsoft/Outlook",
                         "~/AppData/Local/Microsoft/Protect", "~/AppData/Roaming/Microsoft/Credentials", "~/AppData/Roaming/npm", "~/AppData/Local/Pub/Cache/bin",
                         "~/AppData/Local/Pub/Cache/global_packages", "~/AppData/Local/pypoetry/Cache/virtualenvs",
                         "~/AppData/Roaming/terraform.d/credentials.tfrc.json", "~/scoop/apps", "~/scoop/persist",
                         "~/AppData/Local/uv/python", "~/AppData/Roaming/uv", "~/AppData/Local/Programs"]
        for r in windowsRules {
            for p in (r.detector.paths ?? []) + (r.detector.parents ?? []) {
                // Editors' per-project data is the one thing taken from inside User.
                if r.detector.kind == .workspaceStorage && p.hasSuffix("/User/workspaceStorage") { continue }
                for f in forbidden {
                    XCTAssertFalse(p.lowercased() == f.lowercased() || p.lowercased().hasPrefix(f.lowercased() + "/"),
                                   "\(r.id) reaches \(p), which holds credentials, settings or tools")
                }
            }
        }
    }

    func testScannerOnlyRunsRulesForItsPlatform() async throws {
        try file("Library/Caches/pip/http/a")
        try file("AppData/Local/pip/Cache/http/a")
        let both = (RuleLoader.loadAll(platform: .macOS).rules + windowsRules)
            .filter { ["pip-cache", "win-pip-cache"].contains($0.id) }
            .map { r -> Rule in var r = r; r.minSizeMB = 0; return r }
        XCTAssertEqual(both.count, 2)
        let scanner = Scanner(rules: both, context: ScanContext(home: home, excludedFolders: [], platform: .windows))
        scanner.openFiles = { OpenFiles() }
        let found = await scanner.scan().findings
        XCTAssertEqual(found.map(\.ruleID), ["win-pip-cache"])
    }

    // MARK: - What the Windows packs find

    func testCachesSkipWhatHoldsYourData() async throws {
        try file("AppData/Local/npm-cache/_cacache/content-v2/a")
        try file("AppData/Local/npm-cache/_logs/debug.log")
        try file("AppData/Local/pypoetry/Cache/cache/x")
        try file("AppData/Local/pypoetry/Cache/virtualenvs/app-py3.12/Scripts/python.exe")
        try file("AppData/Local/Pub/Cache/hosted/pub.dev/http-1.0/lib")
        try file("AppData/Local/Pub/Cache/bin/tool.bat")
        try file("scoop/cache/git.7z")
        try file("scoop/apps/git/current/git.exe")
        let found = await scan()
        // Only the fake user folder: rules for system files (C:/Windows/...) see the real machine.
        let paths = Set(found.flatMap(\.paths).map { FS.abbreviate($0, home: home) }.filter { $0.hasPrefix("~") })
        XCTAssertEqual(paths, ["~/AppData/Local/npm-cache/_cacache", "~/AppData/Local/pypoetry/Cache/cache",
                               "~/AppData/Local/Pub/Cache/hosted", "~/scoop/cache"])
    }

    func testAppCachesNeedTheAppInstalled() async throws {
        try file("AppData/Roaming/Code/Cache/data_1")
        try file("AppData/Roaming/Code/User/settings.json")
        try file("AppData/Roaming/Postman/Cache/data_1")
        try file("AppData/Roaming/Postman/Partitions/abc/IndexedDB/collections.ldb")
        let before = await scan(["win-vscode-caches", "win-postman-caches"])
        XCTAssertTrue(before.isEmpty, "neither app is installed")

        try file("AppData/Local/Programs/Microsoft VS Code/Code.exe")
        try file("AppData/Local/Postman/Update.exe")
        try file("AppData/Roaming/Postman/Partitions/abc/Cache/data_1")
        let found = await scan(["win-vscode-caches", "win-postman-caches"])
        XCTAssertEqual(Set(found.map(\.ruleID)), ["win-vscode-caches", "win-postman-caches"])
        let paths = found.flatMap(\.paths).map { FS.abbreviate($0, home: home) }
        XCTAssertFalse(paths.contains { $0.contains("/User") || $0.contains("IndexedDB") })
        XCTAssertTrue(paths.contains("~/AppData/Roaming/Postman/Partitions/abc/Cache"))
    }

    func testOldJetBrainsVersionsAndNoDoubleCounting() async throws {
        try file("AppData/Local/JetBrains/IdeaIC2023.2/log/idea.log", daysAgo: 200)
        try file("AppData/Local/JetBrains/IdeaIC2023.2/caches/x", daysAgo: 200)
        try file("AppData/Roaming/JetBrains/IdeaIC2023.2/options/ui.xml", daysAgo: 200)
        try file("AppData/Local/JetBrains/IdeaIC2024.3/caches/x")
        try file("AppData/Roaming/JetBrains/IdeaIC2024.3/options/ui.xml")
        let found = await scan(["win-jetbrains-old", "win-dev-tool-logs"])
        let old = try XCTUnwrap(found.first { $0.ruleID == "win-jetbrains-old" })
        XCTAssertEqual(old.title, "IdeaIC 2023.2 settings and caches")
        XCTAssertEqual(old.paths.count, 2, "Local and Roaming folders of the old version")
        XCTAssertFalse(found.contains { $0.ruleID == "win-dev-tool-logs" }, "the old version's log folder is already in that item")
    }

    func testOldTempFilesAndCrashDumps() async throws {
        try file("AppData/Local/Temp/old-installer/setup.exe")
        try age(home.appendingPathComponent("AppData/Local/Temp/old-installer"), 40)
        try file("AppData/Local/Temp/fresh.tmp", daysAgo: 1)
        try file("AppData/Local/CrashDumps/Code.exe.1234.dmp", daysAgo: 60)
        try file("AppData/Local/CrashDumps/Code.exe.5678.dmp", daysAgo: 2)
        let found = await scan(["win-old-temp-files", "win-crash-dumps"])
        let names = Set(found.flatMap(\.paths).map { URL(fileURLWithPath: $0).lastPathComponent })
        XCTAssertEqual(names, ["old-installer", "Code.exe.1234.dmp"])
    }

    func testIdleProjectsUnderSourceRepos() async throws {
        try file("source/repos/WebApp/package.json")
        try file("source/repos/WebApp/node_modules/x/index.js")
        try file("source/repos/Tool/Cargo.toml")
        try file("source/repos/Tool/target/debug/tool.exe")
        try age(home.appendingPathComponent("source/repos"), 45)
        let found = await scan(["win-stale-project-artifacts", "win-stale-build-output"])
        XCTAssertEqual(Set(found.map(\.title)), ["node_modules in WebApp", "target in Tool"])
    }

    func testEmulatorsUseTheSameFolderOnWindows() throws {
        let avd = home.appendingPathComponent(".android/avd/Pixel_6.avd")
        try file(".android/avd/Pixel_6.avd/userdata-qemu.img")
        try age(avd, 90)
        let r = try XCTUnwrap(windowsRules.first { $0.id == "win-android-emulators" })
        let found = Detectors.run(r, ScanContext(home: home, excludedFolders: [], platform: .windows))
        XCTAssertEqual(found.first?.paths.first?.lastPathComponent, "Pixel_6.avd")
    }

    // MARK: - Wildcards, install checks, protected folders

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
        XCTAssertTrue(Wildcard.matches("Cache*", "cache_data", ignoreCase: true))
    }

    func testGlobIgnoresCaseOnWindows() throws {
        try file("AppData/Local/JetBrains/ideaIC2024.1/caches/x")
        XCTAssertEqual(FS.glob("~/AppData/Local/JetBrains/IDEA*", home: home, ignoreCase: true).count, 1)
        XCTAssertEqual(FS.glob("~/AppData/Local/JetBrains/IDEA*", home: home, ignoreCase: false).count, 0)
    }

    func testRequireAppsTakesInstallLocationsOnWindows() throws {
        let ctx = ScanContext(home: home, excludedFolders: [], platform: .windows)
        XCTAssertFalse(ctx.anyInstalled(["~/AppData/Local/Programs/cursor"]))
        try file("AppData/Local/Programs/cursor/Cursor.exe")
        XCTAssertTrue(ctx.anyInstalled(["~/AppData/Local/Programs/cursor"]))
        XCTAssertTrue(ctx.anyInstalled(["~/AppData/Local/Programs/CUR*"]), "globs ignore case on Windows")
        XCTAssertFalse(ScanContext(home: home, excludedFolders: [], platform: .macOS).anyInstalled(["~/AppData/Local/Programs/cursor"]),
                       "on macOS the same entry would have to be an app bundle")
    }

    func testWindowsProtectedFoldersIgnoreCaseAndSlashes() {
        for p in ["AppData", "AppData/Local", "appdata/LOCAL", "AppData/Roaming/Code/User", "source/repos", "OneDrive",
                  "Documents", ".ssh", ".nuget", ".android/avd", "AppData/Local/Temp"] {
            XCTAssertThrowsError(try Safety.check(home.appendingPathComponent(p), home: home, platform: .windows), p)
        }
        for p in ["AppData/Local/npm-cache/_cacache", "AppData/Local/Temp/old-installer", ".nuget/packages", "scoop/cache"] {
            XCTAssertNoThrow(try Safety.check(home.appendingPathComponent(p), home: home, platform: .windows), p)
        }
        XCTAssertThrowsError(try Safety.check(home.appendingPathComponent("Projects"), home: home, platform: .windows), "too shallow")
        XCTAssertEqual(Safety.comparable("C:\\Users\\Me\\AppData\\", .windows), "c:/users/me/appdata")
        XCTAssertEqual(Safety.comparable("/Users/Me/X", .macOS), "/Users/Me/X")
    }

    func testClaimsCoverNestedPaths() {
        let claimed: Set<String> = ["/h/AppData/Local/JetBrains/IdeaIC2023.2"]
        XCTAssertTrue(Scanner.isClaimed(URL(fileURLWithPath: "/h/AppData/Local/JetBrains/IdeaIC2023.2/log"), claimed))
        XCTAssertTrue(Scanner.isClaimed(URL(fileURLWithPath: "/h/AppData/Local/JetBrains/IdeaIC2023.2"), claimed))
        XCTAssertFalse(Scanner.isClaimed(URL(fileURLWithPath: "/h/AppData/Local/JetBrains/IdeaIC2023.20"), claimed))
    }
}
