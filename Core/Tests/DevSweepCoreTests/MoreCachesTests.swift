import XCTest
@testable import DevSweepCore

/// The rules and detectors added for CLI caches, AI tool leftovers, developer
/// apps, Android emulators and logs, each against a fake home folder.
final class MoreCachesTests: XCTestCase {
    private var home: URL!
    private let fm = FileManager.default

    override func setUpWithError() throws {
        home = fm.temporaryDirectory.appendingPathComponent("devsweep-more-\(UUID().uuidString)")
        try fm.createDirectory(at: home, withIntermediateDirectories: true)
        addTeardownBlock { [home] in try? FileManager.default.removeItem(at: home!) }
    }

    @discardableResult
    private func file(_ rel: String, bytes: Int = 10, daysAgo: Double? = nil) throws -> URL {
        let url = home.appendingPathComponent(rel)
        try fm.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try Data(count: bytes).write(to: url)
        if let daysAgo { try age(url, daysAgo) }
        return url
    }

    @discardableResult
    private func write(_ rel: String, _ text: String) throws -> URL {
        let url = try file(rel)
        try Data(text.utf8).write(to: url)
        return url
    }

    private func age(_ url: URL, _ daysAgo: Double) throws {
        try setModificationDate(Date().addingTimeInterval(-daysAgo * 86_400), url.path)
    }

    /// Ages a folder and everything in it.
    private func ageTree(_ url: URL, _ daysAgo: Double) throws {
        if let e = fm.enumerator(at: url, includingPropertiesForKeys: nil) {
            for case let child as URL in e { try age(child, daysAgo) }
        }
        try age(url, daysAgo)
    }

    private func rule(_ id: String) throws -> Rule {
        try XCTUnwrap(RuleLoader.loadAll(platform: .macOS).rules.first { $0.id == id }, "no rule \(id)")
    }

    // MARK: - Rule packs

    static let newIDs = [
        "bun-cache", "pnpm-store", "corepack-cache", "yarn-berry-cache", "deno-cache", "js-build-caches", "prisma-engines",
        "uv-cache", "poetry-cache", "pdm-cache", "pipx-cache", "conda-package-cache", "python-tool-caches", "pre-commit-cache",
        "ruby-gem-caches", "composer-cache", "nuget-packages", "dart-pub-cache", "zig-cache", "bazel-cache",
        "terraform-plugin-cache", "kube-cache", "mise-cache", "asdf-downloads",
        "claude-code-old-versions", "cursor-agent-old-versions", "cursor-agent-worker-old-versions", "copilot-cli-old-versions",
        "codex-runtimes", "codex-staging", "codex-crash-reports",
        "playwright-mcp-caches", "chrome-devtools-mcp-caches", "antigravity-browser-caches", "puppeteer-browsers",
        "postman-caches", "insomnia-caches", "tableplus-caches", "dbeaver-caches", "mongodb-compass-caches",
        "charles-caches", "proxyman-caches", "github-desktop-caches",
        "android-emulators", "android-cache", "dev-tool-logs", "old-crash-reports", "stale-build-output",
    ]

    func testAllRulesLoadWithTheNewOnes() {
        let (rules, errors) = RuleLoader.loadAll(platform: .macOS)
        XCTAssertEqual(errors, [])
        let ids = Set(rules.map(\.id))
        XCTAssertEqual(ids.count, rules.count, "rule ids must be unique")
        for id in Self.newIDs { XCTAssertTrue(ids.contains(id), "missing rule \(id)") }
        for r in rules where Self.newIDs.contains(r.id) {
            XCTAssertFalse(r.actions.isEmpty, "\(r.id) has no actions")
            XCTAssertFalse(r.explain.what.isEmpty || r.explain.why.isEmpty || r.explain.ifDeleted.isEmpty, "\(r.id) needs what, why and ifDeleted")
            if r.risk == .holdsData {
                XCTAssertEqual(r.actions.first?.kind, .trash, "\(r.id) holds data, so it must go to the Trash first")
                XCTAssertFalse(r.actions.contains { $0.kind == .delete }, "\(r.id) holds data and must never be deleted outright")
            }
        }
    }

    func testDeveloperAppCachesOnlyShowWhileTheAppIsInstalled() throws {
        let apps = ["postman", "insomnia", "tableplus", "dbeaver", "mongodb-compass", "charles", "proxyman", "github-desktop"]
        for a in apps {
            let r = try rule("\(a)-caches")
            XCTAssertFalse(r.detector.requireApps?.isEmpty ?? true, "\(r.id) must use requireApps")
            XCTAssertFalse(r.blockers?.isEmpty ?? true, "\(r.id) must ask for the app to quit")
        }
        try file("Library/Caches/com.tinyapp.TablePlus/blob")
        let r = try rule("tableplus-caches")
        XCTAssertTrue(Detectors.run(r, ScanContext(home: home, platform: .macOS)).isEmpty, "app not installed")
        try fm.createDirectory(at: home.appendingPathComponent("Applications/TablePlus.app"), withIntermediateDirectories: true)
        XCTAssertEqual(Detectors.run(r, ScanContext(home: home, platform: .macOS)).first?.paths.map(\.lastPathComponent), ["com.tinyapp.TablePlus"])
    }

    func testCachesSkipWhatHoldsYourData() throws {
        // Poetry keeps virtual environments next to its cache; pub-cache keeps global tools.
        try file("Library/Caches/pypoetry/cache/x")
        try file("Library/Caches/pypoetry/virtualenvs/app-py3.12/bin/python")
        try file(".pub-cache/hosted/pub.dev/http-1.0/lib")
        try file(".pub-cache/bin/tool")
        try file(".pub-cache/global_packages/tool/x")
        let ctx = ScanContext(home: home, platform: .macOS)
        let poetry = Detectors.run(try rule("poetry-cache"), ctx).flatMap(\.paths).map(\.lastPathComponent)
        XCTAssertEqual(poetry, ["cache"])
        let pub = Detectors.run(try rule("dart-pub-cache"), ctx).flatMap(\.paths).map(\.lastPathComponent)
        XCTAssertEqual(pub, ["hosted"])
    }

    /// Nothing DevSweep flags may hold logins or installed toolchains (Mole's
    /// protected list): only named caches inside those folders.
    func testNoRuleReachesCredentialsOrToolchains() {
        let forbidden = ["~/.aws", "~/.ssh", "~/.gnupg", "~/.m2/repository", "~/.stack/programs", "~/.claude", "~/.config/gcloud",
                         "~/.kube/config", "~/.docker/config.json", "~/.rustup", "~/.cargo/bin", "~/.netrc", "~/.npmrc",
                         "~/.codex/auth.json", "~/.codex/config.toml", "~/.codex/sessions", "~/.gemini/settings.json",
                         "~/.gemini/oauth_creds.json", "~/.copilot/config", "~/.terraform.d/credentials.tfrc.json",
                         "~/Library/Keychains", "~/.android/avd", "~/.android/debug.keystore", "~/.local/share/uv/python",
                         "~/.local/share/uv/tools", "~/.local/pipx/venvs", "~/.local/share/mise/installs", "~/.asdf/installs"]
        // A whole tool folder is never a target either, only something inside it.
        let wholeFolders = ["~/.codex", "~/.gemini", "~/.copilot", "~/.cursor", "~/.nuget", "~/.pub-cache", "~/.bun", "~/.yarn",
                            "~/.conda", "~/.kube", "~/.android", "~/.local", "~/.local/share", "~/.cache", "~/.terraform.d",
                            "~/.asdf", "~/.bundle", "~/.gem"]
        for r in RuleLoader.loadAll(platform: .macOS).rules {
            let d = r.detector
            // Claude Code's session history is the one thing offered from ~/.claude.
            // Its detector picks single session files, and Safety refuses anything else there.
            if d.kind == .claudeSessions {
                XCTAssertEqual(d.paths, ["~/.claude/projects"], "\(r.id) may only look in ~/.claude/projects")
                continue
            }
            for p in (d.paths ?? []) + (d.parents ?? []) {
                for f in forbidden {
                    XCTAssertFalse(p == f || p.hasPrefix(f + "/"), "\(r.id) reaches \(p), which holds credentials or tools")
                }
                XCTAssertFalse(wholeFolders.contains(p), "\(r.id) takes the whole of \(p)")
            }
        }
        for p in ["~/.codex", "~/.gemini", "~/.copilot", "~/.m2/repository", "~/.stack/programs", "~/.local/share/claude"] {
            XCTAssertThrowsError(try Safety.check(FS.expand(p, home: home), home: home, platform: .macOS), "\(p) should be protected")
        }
    }

    // MARK: - paths with an age limit

    func testOlderThanDaysKeepsRecentItems() throws {
        try file("Library/Logs/DiagnosticReports/old.ips", daysAgo: 45)
        try file("Library/Logs/DiagnosticReports/new.ips", daysAgo: 2)
        let dir = home.appendingPathComponent("Library/Logs/CoreSimulator/ABC")
        try file("Library/Logs/CoreSimulator/ABC/system.log")
        try ageTree(dir, 60)
        try file("Library/Logs/CoreSimulator/DEF/system.log", daysAgo: 1)
        // A folder with one fresh file inside counts as recent.
        try file("Library/Logs/CoreSimulator/GHI/old.log", daysAgo: 90)
        try file("Library/Logs/CoreSimulator/GHI/fresh.log", daysAgo: 1)
        try age(home.appendingPathComponent("Library/Logs/CoreSimulator/GHI"), 90)

        let ctx = ScanContext(home: home, platform: .macOS)
        XCTAssertEqual(Detectors.run(try rule("old-crash-reports"), ctx).flatMap(\.paths).map(\.lastPathComponent), ["old.ips"])
        XCTAssertEqual(Detectors.run(try rule("dev-tool-logs"), ctx).flatMap(\.paths).map(\.lastPathComponent), ["ABC"])
    }

    func testCodexLeftoversNeverTouchSettingsOrSessions() throws {
        try file(".codex/auth.json")
        try file(".codex/config.toml")
        try file(".codex/sessions/2026/a.jsonl")
        let staging = try file(".codex/.tmp/marketplaces/.staging/marketplace-upgrade-abc/x")
        try ageTree(staging.deletingLastPathComponent(), 20)
        try file(".codex/.tmp/marketplaces/.staging/marketplace-add-new/x", daysAgo: 1)
        try file(".codex/.tmp/marketplaces/openai-bundled/plugin.json", daysAgo: 100)
        let found = Detectors.run(try rule("codex-staging"), ScanContext(home: home, platform: .macOS)).flatMap(\.paths)
        XCTAssertEqual(found.map(\.lastPathComponent), ["marketplace-upgrade-abc"])
    }

    // MARK: - Old builds of AI command-line tools

    private func claudeVersions(_ versions: [String], active: String?) throws -> URL {
        for v in versions { try file(".local/share/claude/versions/\(v)", bytes: 100) }
        let link = home.appendingPathComponent(".local/bin/claude")
        try fm.createDirectory(at: link.deletingLastPathComponent(), withIntermediateDirectories: true)
        if let active {
            try fm.createSymbolicLink(at: link, withDestinationURL: home.appendingPathComponent(".local/share/claude/versions/\(active)"))
        }
        return link
    }

    func testAgentVersionsKeepsActiveAndNewestOther() throws {
        _ = try claudeVersions(["1.0.0", "1.1.0", "1.2.0", "2.0.0", "2.0.0.tmp"], active: "1.2.0")
        let found = Detectors.run(try rule("claude-code-old-versions"), ScanContext(home: home, platform: .macOS))
        let c = try XCTUnwrap(found.first)
        XCTAssertEqual(found.count, 1)
        XCTAssertEqual(Set(c.paths.map(\.lastPathComponent)), ["1.0.0", "1.1.0"], "keeps 1.2.0 (in use) and 2.0.0 (newest)")
        XCTAssertEqual(c.facts["active"], "1.2.0")
        XCTAssertEqual(c.facts["kept"], "1.2.0 and 2.0.0")
        XCTAssertTrue(c.checks.contains { $0.text.contains("claude uses 1.2.0") })
    }

    func testAgentVersionsOffersNothingWhenItCantTellWhichIsInUse() throws {
        let link = try claudeVersions(["1.0.0", "1.1.0", "1.2.0"], active: nil)
        let r = try rule("claude-code-old-versions")
        XCTAssertTrue(Detectors.run(r, ScanContext(home: home, platform: .macOS)).isEmpty, "no claude command")

        // A command pointing somewhere else (installed with npm, say).
        try file("elsewhere/claude")
        try fm.createSymbolicLink(at: link, withDestinationURL: home.appendingPathComponent("elsewhere/claude"))
        XCTAssertTrue(Detectors.run(r, ScanContext(home: home, platform: .macOS)).isEmpty)

        // A broken link.
        try fm.removeItem(at: link)
        try fm.createSymbolicLink(at: link, withDestinationURL: home.appendingPathComponent(".local/share/claude/versions/9.9.9"))
        XCTAssertTrue(Detectors.run(r, ScanContext(home: home, platform: .macOS)).isEmpty)
    }

    func testAgentVersionsFollowsLinkChains() throws {
        // cursor-agent: ~/.local/bin/cursor-agent -> versions/<v>/cursor-agent, a file inside a folder.
        for v in ["2025.08.01-aaa", "2025.09.04-bbb", "2025.10.02-ccc"] {
            try file(".local/share/cursor-agent/versions/\(v)/cursor-agent")
        }
        let link = home.appendingPathComponent(".local/bin/cursor-agent")
        try fm.createDirectory(at: link.deletingLastPathComponent(), withIntermediateDirectories: true)
        try fm.createSymbolicLink(at: link, withDestinationURL: home.appendingPathComponent(".local/share/cursor-agent/versions/2025.10.02-ccc/cursor-agent"))
        let found = Detectors.run(try rule("cursor-agent-old-versions"), ScanContext(home: home, platform: .macOS))
        XCTAssertEqual(found.flatMap(\.paths).map(\.lastPathComponent), ["2025.08.01-aaa"])
    }

    // MARK: - Android emulators

    private func avd(_ name: String, daysAgo: Double, lock: Bool = false) throws -> URL {
        let dir = home.appendingPathComponent(".android/avd/\(name).avd")
        try write(".android/avd/\(name).avd/config.ini",
                  "avd.ini.displayname=\(name.replacingOccurrences(of: "_", with: " ")) API 34\nimage.sysdir.1=system-images/android-34/google_apis/arm64-v8a/\n")
        try file(".android/avd/\(name).avd/userdata-qemu.img", bytes: 2000)
        if lock { try file(".android/avd/\(name).avd/hardware-qemu.ini.lock") }
        try write(".android/avd/\(name).ini", "avd.ini.encoding=UTF-8\npath=\(dir.path)\ntarget=android-34\n")
        try ageTree(dir, daysAgo)
        return dir
    }

    func testEmulatorsUnusedFor60DaysAreOneItemEach() throws {
        let old = try avd("Pixel_5", daysAgo: 120)
        _ = try avd("Pixel_8", daysAgo: 5)
        _ = try avd("Running_One", daysAgo: 200, lock: true)
        let r = try rule("android-emulators")
        XCTAssertEqual(r.risk, .holdsData)
        XCTAssertEqual(r.actions.map(\.kind), [.trash])
        XCTAssertFalse(r.blockers?.isEmpty ?? true)

        let found = Detectors.run(r, ScanContext(home: home, platform: .macOS))
        XCTAssertEqual(found.count, 1, "recent and running emulators stay")
        let c = try XCTUnwrap(found.first)
        XCTAssertEqual(c.paths.map(\.lastPathComponent), [old.lastPathComponent, "Pixel_5.ini"], "the folder and its .ini")
        XCTAssertEqual(c.title, "Android emulator Pixel 5 API 34")
        XCTAssertEqual(c.facts["days"].flatMap(Int.init).map { $0 >= 119 }, true)
        XCTAssertTrue(c.subtitle?.hasPrefix("Last used") ?? false)
        XCTAssertTrue(c.checks.contains { $0.text.contains("API 34") })
    }

    func testOneFreshFileMakesAnEmulatorRecent() throws {
        let dir = try avd("Pixel_5", daysAgo: 120)
        try file(".android/avd/Pixel_5.avd/snapshots/default_boot/ram.bin", daysAgo: 3)
        try age(dir, 120)
        XCTAssertTrue(Detectors.run(try rule("android-emulators"), ScanContext(home: home, platform: .macOS)).isEmpty)
    }
}
