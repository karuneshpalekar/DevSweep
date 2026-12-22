import Foundation

/// Files that ship with DevSweep: rule packs and the agent skill.
enum Resources {
    static func url(_ name: String) -> URL? {
        // The command-line tool inside DevSweep.app (Contents/Helpers) shares the
        // app's copy. `Bundle.module` doesn't look there, and stops the program
        // when it finds nothing, so this comes first.
        if let exe = Bundle.main.executableURL?.resolvingSymlinksInPath() {
            let app = exe.deletingLastPathComponent().deletingLastPathComponent()
                .appendingPathComponent("Resources/DevSweepCore_DevSweepCore.bundle")
            if let url = Bundle(url: app)?.url(forResource: name, withExtension: nil) { return url }
        }
        return Bundle.module.url(forResource: name, withExtension: nil)
    }
}

/// The skill that teaches coding agents to run DevSweep's read-only checks.
public enum AgentSkill {
    public enum Agent: String, CaseIterable, Sendable, Identifiable {
        case claudeCode, codex
        public var id: String { rawValue }
        public var title: String { self == .claudeCode ? "Claude Code" : "Codex" }
        /// Where each one looks for a user's own skills.
        var skillsFolder: String { self == .claudeCode ? ".claude/skills" : ".agents/skills" }
    }

    public enum State: Sendable, Equatable {
        case notInstalled, installed
        /// DevSweep's skill, but from another version (or edited).
        case outdated
        /// A skill called devsweep that DevSweep didn't write.
        case notOurs
    }

    public struct Failure: LocalizedError {
        public var errorDescription: String?
    }

    static let marker = "# DevSweep\n"

    public static var text: String? {
        Resources.url("Skill").flatMap { try? String(contentsOf: $0.appendingPathComponent("SKILL.md"), encoding: .utf8) }
    }

    public static func file(_ agent: Agent, home: URL = FileManager.default.homeDirectoryForCurrentUser) -> URL {
        home.appendingPathComponent(agent.skillsFolder).appendingPathComponent("devsweep/SKILL.md")
    }

    public static func state(_ agent: Agent, home: URL = FileManager.default.homeDirectoryForCurrentUser) -> State {
        let url = file(agent, home: home)
        guard FileManager.default.fileExists(atPath: url.path) else { return .notInstalled }
        guard let found = try? String(contentsOf: url, encoding: .utf8) else { return .notOurs }
        if found == text { return .installed }
        return found.contains("name: devsweep\n") && found.contains(marker) ? .outdated : .notOurs
    }

    @discardableResult
    public static func install(_ agent: Agent, home: URL = FileManager.default.homeDirectoryForCurrentUser) throws -> URL {
        guard let text else { throw Failure(errorDescription: "The skill is missing from this copy of DevSweep.") }
        let url = file(agent, home: home)
        guard state(agent, home: home) != .notOurs else {
            throw Failure(errorDescription: "\(url.path) is a different skill, so DevSweep left it alone.")
        }
        try FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try text.write(to: url, atomically: true, encoding: .utf8)
        return url
    }

    /// Removes only the file DevSweep wrote, and its folder if nothing else is in it.
    public static func remove(_ agent: Agent, home: URL = FileManager.default.homeDirectoryForCurrentUser) throws {
        let url = file(agent, home: home)
        switch state(agent, home: home) {
        case .notInstalled: return
        case .notOurs: throw Failure(errorDescription: "\(url.path) is a different skill, so DevSweep left it alone.")
        case .installed, .outdated: break
        }
        try FileManager.default.removeItem(at: url)
        let folder = url.deletingLastPathComponent()
        if (try? FileManager.default.contentsOfDirectory(atPath: folder.path))?.isEmpty == true {
            try FileManager.default.removeItem(at: folder)
        }
    }
}
