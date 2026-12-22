import XCTest
@testable import DevSweepCore

final class MacSecurityTests: XCTestCase {
    func testReadsWhatMacOSAnswers() {
        XCTAssertEqual(MacSecurity.state(.fileVault, "FileVault is On.\n"), .on)
        XCTAssertEqual(MacSecurity.state(.fileVault, "FileVault is Off.\n"), .off)
        XCTAssertEqual(MacSecurity.state(.firewall, "Firewall is enabled. (State = 1)"), .on)
        XCTAssertEqual(MacSecurity.state(.firewall, "Firewall is blocking all non-essential incoming connections. (State = 2)"), .on)
        XCTAssertEqual(MacSecurity.state(.firewall, "Firewall is disabled. (State = 0)"), .off)
        XCTAssertEqual(MacSecurity.state(.gatekeeper, "assessments enabled"), .on)
        XCTAssertEqual(MacSecurity.state(.gatekeeper, "assessments disabled"), .off)
        XCTAssertEqual(MacSecurity.state(.systemIntegrity, "System Integrity Protection status: enabled."), .on)
        XCTAssertEqual(MacSecurity.state(.systemIntegrity, "System Integrity Protection status: disabled."), .off)
    }

    func testUnclearAnswersAreUnknownNotOff() {
        for kind in MacSecurityCheck.Kind.allCases {
            XCTAssertEqual(MacSecurity.state(kind, ""), .unknown)
            XCTAssertEqual(MacSecurity.state(kind, "zsh: command not found"), .unknown)
        }
        let custom = """
        System Integrity Protection status: unknown (Custom Configuration).
        Apple Internal: disabled
        Kext Signing: enabled
        """
        XCTAssertEqual(MacSecurity.state(.systemIntegrity, custom), .unknown)
    }

    func testOnlyRealProblemsNeedAttention() {
        XCTAssertTrue(MacSecurityCheck(.fileVault, .off).needsAttention)
        XCTAssertFalse(MacSecurityCheck(.firewall, .off).needsAttention, "macOS ships with the firewall off")
        XCTAssertFalse(MacSecurityCheck(.gatekeeper, .unknown).needsAttention)
        XCTAssertFalse(MacSecurityCheck(.systemIntegrity, .on).needsAttention)
    }
}

final class IgnoredItemTests: XCTestCase {
    func testIgnoredIDsAreShownInWords() {
        let rules = RuleLoader.loadAll().rules
        let home = URL(fileURLWithPath: "/Users/me")
        let chrome = IgnoredItem(id: "chrome-cache:profiles", rules: rules, home: home)
        XCTAssertEqual(chrome.title, rules.first { $0.id == "chrome-cache" }?.displayTitle)
        XCTAssertFalse(chrome.title.contains(":"))
        let secret = IgnoredItem(id: "security:/Users/me/Downloads/codes.txt", rules: rules, home: home)
        XCTAssertEqual(secret.title, "codes.txt")
        XCTAssertEqual(secret.detail, "~/Downloads/codes.txt")
        XCTAssertEqual(IgnoredItem(id: "mac-security:fileVault", rules: rules, home: home).title, "FileVault")
        XCTAssertEqual(IgnoredItem(id: "gone:x", rules: rules, home: home).title, "gone:x")
    }
}

final class AgentSkillTests: XCTestCase {
    var home: URL!

    override func setUpWithError() throws {
        home = FileManager.default.temporaryDirectory.appendingPathComponent("devsweep-skill-\(UUID().uuidString)")
        try FileManager.default.createDirectory(at: home, withIntermediateDirectories: true)
    }

    override func tearDownWithError() throws { try? FileManager.default.removeItem(at: home) }

    func testInstallUpdateAndRemove() throws {
        for agent in AgentSkill.Agent.allCases {
            XCTAssertEqual(AgentSkill.state(agent, home: home), .notInstalled)
            let url = try AgentSkill.install(agent, home: home)
            XCTAssertEqual(AgentSkill.state(agent, home: home), .installed)
            try (AgentSkill.text! + "\nolder").write(to: url, atomically: true, encoding: .utf8)
            XCTAssertEqual(AgentSkill.state(agent, home: home), .outdated)
            try AgentSkill.install(agent, home: home)
            XCTAssertEqual(AgentSkill.state(agent, home: home), .installed)
            try AgentSkill.remove(agent, home: home)
            XCTAssertFalse(FileManager.default.fileExists(atPath: url.deletingLastPathComponent().path))
        }
    }

    func testLeavesSomeoneElsesSkillAlone() throws {
        let url = AgentSkill.file(.claudeCode, home: home)
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try "my own notes".write(to: url, atomically: true, encoding: .utf8)
        XCTAssertThrowsError(try AgentSkill.install(.claudeCode, home: home))
        XCTAssertThrowsError(try AgentSkill.remove(.claudeCode, home: home))
        XCTAssertEqual(try String(contentsOf: url, encoding: .utf8), "my own notes")
    }

    /// Commands the skill lets an agent run without asking must only read.
    func testSkillOnlyPreapprovesReadOnlyCommands() throws {
        let line = try XCTUnwrap(AgentSkill.text?.split(separator: "\n").first { $0.hasPrefix("allowed-tools:") })
        for word in ["apply-plan", "restore", "ignore", "exclude", "include", "project-folders", "skill", "Bash(devsweep *)"] {
            XCTAssertFalse(line.contains(word), word)
        }
    }
}
