import Foundation

/// Which running programs have files open, from lsof. Used to leave alone
/// anything that is in use right now, even when no rule names the program.
public struct OpenFiles: Sendable {
    /// Open path -> names of the programs holding it.
    public private(set) var holders: [String: Set<String>] = [:]

    /// Programs that open files only to read or index them. They don't make
    /// a folder "in use" for our purposes.
    static let ignoredCommands: Set<String> = [
        "mds", "mds_stores", "mdworker", "mdworker_shared", "mdsync", "fseventsd", "lsof", "DevSweep", "devsweep",
    ]

    public init(holders: [String: Set<String>] = [:]) { self.holders = holders }

    /// Every file open on this Mac, from one `lsof` call. Nil when lsof is
    /// missing or took longer than `timeout`, so the caller knows it can't tell.
    public static func snapshot(timeout: TimeInterval = 15) -> OpenFiles? {
        let res = Shell.run(["lsof", "-w", "-n", "-P", "-Fpcn"], timeout: timeout)
        guard !res.stdout.isEmpty else { return nil }
        return parse(res.stdout)
    }

    /// Programs with files open inside `url`, via `lsof +D`. Nil when that
    /// can't be told in time (a huge folder) or lsof is missing.
    public static func users(of url: URL, timeout: TimeInterval = 10) -> [String]? {
        guard Shell.locate("lsof") != nil else { return nil }
        let start = Date()
        let res = Shell.run(["lsof", "-w", "-n", "-P", "-Fpcn", "+D", url.path], timeout: timeout)
        // lsof exits 1 when nothing is open; a killed run lands at the time limit.
        if Date().timeIntervalSince(start) >= timeout { return nil }
        return parse(res.stdout).users(of: url.path)
    }

    /// Parses `lsof -F pcn` output: p<pid>, c<command>, then f<fd> / n<name> per file.
    public static func parse(_ text: String) -> OpenFiles {
        var out = OpenFiles()
        let ownPID = ProcessInfo.processInfo.processIdentifier
        var pid: Int32 = 0
        var command = ""
        for line in text.split(separator: "\n") {
            guard let tag = line.first else { continue }
            let value = String(line.dropFirst())
            switch tag {
            case "p": pid = Int32(value) ?? 0; command = ""
            case "c": command = value
            case "n":
                guard pid != ownPID, !command.isEmpty, !ignoredCommands.contains(command), value.hasPrefix("/") else { continue }
                out.holders[value, default: []].insert(command)
            default: continue
            }
        }
        return out
    }

    /// Programs with something open at `path` or inside it, sorted.
    public func users(of path: String) -> [String] {
        var names = Set<String>()
        let prefix = path.hasSuffix("/") ? path : path + "/"
        for (open, who) in holders where open == path || open.hasPrefix(prefix) { names.formUnion(who) }
        return names.sorted()
    }
}
