import DevSweepCore
import Foundation

let usage = """
devsweep: find what's safe to clean on a developer computer

USAGE
  devsweep scan [--json | --json-full] [--explain] [--report]
                                       Scan (read-only) and list findings;
                                       --report adds every check's timing and result;
                                       --json-full adds disk space and the scan report
  devsweep runtimes [--json]           Tool versions, support status, project requirements
  devsweep security [--json]           Secrets stored where they shouldn't be, and whether
                                       FileVault, the firewall, Gatekeeper and SIP are on
  devsweep ports [--json]              What's listening on which port (macOS)
  devsweep projects [--local]          Your projects here and on GitHub, and what's safe to remove
  devsweep rules                       List loaded rules
  devsweep history [--json]            Show what DevSweep has changed
  devsweep restore <history-id>        Move an entry's items back from the Trash or Recycle Bin
  devsweep ignored [--json]            Items left out of every scan
  devsweep ignore <finding-id>         Leave an item out of every scan
  devsweep unignore <finding-id>       Bring it back
  devsweep excluded [--json]           Folders DevSweep never scans
  devsweep exclude <folder>            Never scan a folder
  devsweep include <folder>            Scan it again
  devsweep project-folders [--json] [--set <folder>... | --reset]
                                       Folders searched for idle projects
  devsweep skill [install | remove]    The skill that lets Claude Code and Codex run these
                                       read-only checks; no argument prints it
  devsweep apply-plan --confirm        Carry out a plan the user reviewed, read as JSON
                                       from standard input (used by the DevSweep app)

Scanning never changes anything. Cleaning happens in the DevSweep app,
where every item is explained before you confirm.
"""

let args = Array(CommandLine.arguments.dropFirst())

func printJSON<T: Encodable>(_ value: T) {
    let e = JSONEncoder()
    e.outputFormatting = [.prettyPrinted, .sortedKeys, .withoutEscapingSlashes]
    e.dateEncodingStrategy = .iso8601
    print(String(decoding: try! e.encode(value), as: UTF8.self))
}

/// What `scan --json-full` prints: everything a front end needs for one screen.
struct FullScan: Encodable {
    var findings: [Finding]
    var totalSize: Int64
    var diskFree: Int64?
    var diskTotal: Int64?
    var summary: String?
    var blockedFolders: [String]
    var ruleErrors: [String]
    var platform: String
}

func scan(json: Bool, full: Bool, explain: Bool, report: Bool) async {
    let (rules, errors) = RuleLoader.loadAll()
    if !full { errors.forEach { FileHandle.standardError.write(Data("rule error: \($0)\n".utf8)) } }
    let result = await Scanner(rules: rules, context: ScanContext(projectRoots: projectFolders())).scan(ignored: IgnoreStore().ids)

    if full {
        printJSON(FullScan(findings: result.findings, totalSize: result.totalSize, diskFree: result.disk?.free,
                           diskTotal: result.disk?.total, summary: result.report?.summary,
                           blockedFolders: result.report?.blockedFolders.map(\.path) ?? [], ruleErrors: errors,
                           platform: Platform.current.rawValue))
        return
    }
    if json {
        let e = JSONEncoder()
        e.outputFormatting = [.prettyPrinted, .sortedKeys]
        print(String(decoding: try! e.encode(result.findings), as: UTF8.self))
        return
    }

    for risk in Risk.allCases {
        let group = result.findings.filter { $0.risk == risk }
        guard !group.isEmpty else { continue }
        let total = group.reduce(0) { $0 + $1.size }
        print("\n\(risk.title.uppercased()) · \(group.count) items · \(SizeFormat.string(total))")
        for f in group {
            let size = SizeFormat.string(f.size).padding(toLength: 10, withPad: " ", startingAt: 0)
            print("  \(size) \(f.title)")
            print("             \(f.subtitle)  [\(f.defaultAction?.displayLabel ?? "-")]")
            if explain {
                print("             why: \(f.explanation.why)")
                print("             if deleted: \(f.explanation.ifDeleted)")
                for c in f.checks { print("             \(c.status == .passed ? "✓" : "!") \(c.text)") }
            }
        }
    }
    print("\n\(result.findings.count) items · \(SizeFormat.string(result.totalSize)) can be cleaned")
    if let disk = result.disk {
        print("Disk: \(SizeFormat.string(disk.free)) free of \(SizeFormat.string(disk.total))")
    }
    guard let r = result.report else { return }
    print(r.summary)
    for f in r.blockedFolders { print("  macOS blocked: \(f.path)") }
    if report {
        print("\nCHECKS (slowest first: finding + measuring)")
        for c in r.checks.sorted(by: { $0.seconds + $0.measureSeconds > $1.seconds + $1.measureSeconds }) {
            let result: String
            switch c.outcome {
            case .found: result = "\(c.found) found"
            case .nothingFound: result = "none found"
            case .timedOut: result = "skipped, over \(Int(r.checkTimeout)) s"
            }
            print("  \(String(format: "%5.1f + %5.1f s", c.seconds, c.measureSeconds))  \(c.title.padding(toLength: 40, withPad: " ", startingAt: 0)) \(result)")
        }
        print(String(format: "  %6.1f s  measuring sizes", r.measuringSeconds))
    }
}

switch args.first {
case "scan":
    await scan(json: args.contains("--json"), full: args.contains("--json-full"),
               explain: args.contains("--explain"), report: args.contains("--report"))
case "runtimes" where Platform.current == .windows:
    print("Tool versions aren't available on Windows yet.")
case "runtimes":
    let result = await RuntimeScanner().scan()
    if args.contains("--json") {
        let e = JSONEncoder()
        e.outputFormatting = [.prettyPrinted, .sortedKeys]
        e.dateEncodingStrategy = .iso8601
        print(String(decoding: try! e.encode(result.runtimes), as: UTF8.self))
        break
    }
    let marks: [SupportStatus: String] = [.endOfLife: "✗", .endingSoon: "!", .supported: "✓", .unknown: "?"]
    for r in result.runtimes + [result.macOS].compactMap({ $0 }) {
        print("\n\(r.name.uppercased())\(r.recommended.map { "   recommended: \($0)" } ?? "")")
        for i in r.installs {
            var line = "  \(marks[i.support]!) \(i.version.padding(toLength: 12, withPad: " ", startingAt: 0)) \(i.source.title)"
            if let d = i.sourceDetail { line += " (\(d))" }
            if i.isDefault { line += "  ← your shell uses this" }
            if let running = i.isRunning { line += running ? "  [running]" : "  [not running]" }
            if let ends = i.supportEnds { line += "  support ends \(Fmt.day(ends))" }
            print(line)
        }
        for issue in r.issues { print("    \(issue.level == .info ? "·" : "▲") \(issue.text)") }
        for s in r.steps { print("    → \(s.title)"); s.commands.prefix(3).forEach { print("        $ \($0)") } }
    }
    if let b = result.homebrew {
        print("\nHOMEBREW  \(b.outdated.count) outdated, \(b.deprecated.count) deprecated")
        for issue in b.issues { print("    \(issue.level == .info ? "·" : "▲") \(issue.text)") }
    }
    if !result.projects.isEmpty {
        print("\nYOUR PROJECTS")
        for p in result.projects {
            let mark = p.status == .ok ? "✓" : "▲"
            print("  \(mark) \(p.message)")
            if let fix = p.fix { print("        $ \(fix.joined(separator: " && "))") }
        }
    }
    if result.eolOffline { print("\n(Support dates may be out of date: couldn't reach endoflife.date.)") }
case "security":
    let found = SecurityScanner.scan(projectRoots: projectFolders())
    let mac = MacSecurity.scan()
    if args.contains("--json") {
        struct Report: Encodable { var mac: [MacSecurityCheck]; var secrets: [SecurityFinding] }
        printJSON(Report(mac: mac, secrets: found))
        break
    }
    for c in mac {
        print("\(c.state == .on ? "✓" : (c.state == .off ? "!" : "?")) \(c.title)  [\(c.status)]")
        if c.state != .on { print("    \(c.whatToDo)") }
    }
    if !mac.isEmpty { print("") }
    if found.isEmpty { print("No secrets found in loose folders or project .env files.") }
    for f in found {
        let mark = f.level == .ok ? "✓" : (f.level == .critical ? "✗" : "!")
        print("\(mark) \(f.title)  [\(f.status)]")
        print("    \(f.path.replacingOccurrences(of: NSHomeDirectory(), with: "~"))")
    }
case "ports":
    let ports = PortScanner.scan()
    if args.contains("--json") {
        // Full command lines can hold passwords and tokens, so they're left out.
        printJSON(ports.map { p in var p = p; p.arguments = ""; return p })
        break
    }
    for p in ports {
        let net = p.reachableFromNetwork ? "network" : "local"
        print("\(String(p.port).padding(toLength: 6, withPad: " ", startingAt: 0)) \(p.label.padding(toLength: 44, withPad: " ", startingAt: 0)) pid \(p.pid)  \(net)\(p.isDevelopment ? "  [dev]" : "")")
    }
case "projects":
    let store = ProjectStore()
    let home = FileManager.default.homeDirectoryForCurrentUser
    let roots = (projectFolders() ?? RuleLoader.defaultProjectRoots).map { FS_expand($0, home) }
    var remote: [RemoteRepo] = []
    if !args.contains("--local") {
        do {
            for a in try GitHubClient.accounts() {
                remote += try GitHubClient.repos(for: a.login, token: try GitHubClient.token(for: a.login))
                print("account \(a.login)\(a.isActive ? " (active)" : ""): \(remote.filter { $0.account == a.login }.count) repos")
            }
            remote = GitHubClient.mergeAccounts(remote)
        } catch { print("GitHub: \(error.localizedDescription)") }
    }
    let local = ProjectScanner.scanLocal(roots: roots)
    let projects = ProjectScanner.merge(local: local, remote: remote, state: store.state, home: home)
    for p in projects where p.onDisk || args.contains("--all") {
        let status = p.status
        let mark = status.level == .ok ? "✓" : (status.level == .attention ? "▲" : "·")
        print("\(mark) \(p.nameWithOwner.padding(toLength: 44, withPad: " ", startingAt: 0)) \(status.text.padding(toLength: 34, withPad: " ", startingAt: 0)) \(SizeFormat.string(p.localSize))")
        if let path = p.localPath { print("    \(path.replacingOccurrences(of: NSHomeDirectory(), with: "~"))") }
    }
    print("\(projects.filter(\.onDisk).count) on this computer, \(projects.filter { !$0.onDisk }.count) only on GitHub")
case "rules":
    let (rules, errors) = RuleLoader.loadAll()
    for r in rules { print("\(r.id.padding(toLength: 28, withPad: " ", startingAt: 0)) \(r.category.title) · \(r.risk.title)") }
    errors.forEach { print("error: \($0)") }
case "history" where args.contains("--json"):
    printJSON(HistoryStore().entries)
case "history":
    let df = DateFormatter()
    df.dateStyle = .medium; df.timeStyle = .short
    for e in HistoryStore().entries {
        let state = e.restoredAt != nil ? "restored" : (e.canRestore ? "restorable" : "")
        print("\(df.string(from: e.date))  \(SizeFormat.string(e.size).padding(toLength: 9, withPad: " ", startingAt: 0)) \(e.actionLabel): \(e.title)  \(state)  [\(e.id.uuidString)]")
    }
case "restore":
    guard args.count > 1, let id = UUID(uuidString: args[1]) else { print(usage); exit(1) }
    do {
        let n = try HistoryStore().restore(id)
        print("Restored \(n) item\(n == 1 ? "" : "s").")
    } catch {
        print(error.localizedDescription); exit(1)
    }
case "ignored":
    let ids = IgnoreStore().ids.sorted()
    if args.contains("--json") { printJSON(ids) } else { ids.forEach { print($0) } }
case "ignore", "unignore":
    guard args.count > 1 else { print(usage); exit(1) }
    let store = IgnoreStore()
    args[0] == "ignore" ? store.ignore(args[1]) : store.unignore(args[1])
case "excluded":
    let folders = ExcludedFolders().folders
    if args.contains("--json") { printJSON(folders) } else { folders.forEach { print($0) } }
case "exclude", "include":
    guard args.count > 1 else { print(usage); exit(1) }
    let store = ExcludedFolders()
    args[0] == "exclude" ? store.add(tilde(args[1])) : store.remove(tilde(args[1]))
case "project-folders":
    if args.contains("--reset") { ProjectFolders().set(nil) }
    if let i = args.firstIndex(of: "--set") { ProjectFolders().set(args[(i + 1)...].filter { !$0.hasPrefix("--") }.map(tilde)) }
    let shown = projectFolders() ?? RuleLoader.defaultProjectRoots
    if args.contains("--json") { printJSON(shown) } else { shown.forEach { print($0) } }
case "apply-plan":
    // The plan comes from the app, after the user reviewed every item. The
    // cleaner checks each path again before touching it, whatever the plan says.
    guard args.contains("--confirm") else {
        print("apply-plan changes files. Run it from the DevSweep app, or add --confirm."); exit(1)
    }
    struct PlanItem: Decodable { var finding: Finding; var action: CleanAction; var excludedParts: [String]? }
    struct Outcome: Encodable { var id: String; var succeeded: Bool; var message: String; var freed: Int64 }
    let input = FileHandle.standardInput.readDataToEndOfFile()
    let d = JSONDecoder()
    d.dateDecodingStrategy = .iso8601
    guard let items = try? d.decode([PlanItem].self, from: input) else {
        FileHandle.standardError.write(Data("apply-plan: standard input isn't a plan\n".utf8)); exit(1)
    }
    let plan = items.compactMap { item in
        item.finding.restricted(excluding: Set(item.excludedParts ?? [])).map { PlannedAction(finding: $0, action: item.action) }
    }
    let outcomes = Cleaner(history: HistoryStore()).run(plan) { FileHandle.standardError.write(Data("cleaning: \($0)\n".utf8)) }
    printJSON(outcomes.map { Outcome(id: $0.finding.id, succeeded: $0.succeeded, message: $0.message, freed: $0.freed) })
case "skill":
    switch args.dropFirst().first {
    case nil:
        print(AgentSkill.text ?? "The skill is missing from this copy of DevSweep.")
    case "install", "remove":
        var failed = false
        for agent in AgentSkill.Agent.allCases {
            do {
                if args[1] == "install" { print("\(agent.title): \(try AgentSkill.install(agent).path)") }
                else { try AgentSkill.remove(agent); print("\(agent.title): removed") }
            } catch { print("\(agent.title): \(error.localizedDescription)"); failed = true }
        }
        if failed { exit(1) }
    default:
        print(usage); exit(1)
    }
case "version", "--version":
    print("devsweep (\(Platform.current.rawValue))")
default:
    print(usage)
}

/// Project folders chosen in Settings: the Mac app's preferences on macOS,
/// DevSweep's own file elsewhere. Nil means the defaults.
func projectFolders() -> [String]? {
    #if os(macOS)
    if let mac = UserDefaults(suiteName: "io.github.karuneshpalekar.devsweep")?.stringArray(forKey: "projectFolders") { return mac }
    #endif
    return ProjectFolders().folders
}

/// "C:\\Users\\me\\Code" -> "~/Code", so settings move with the home folder.
func tilde(_ path: String) -> String {
    let home = FileManager.default.homeDirectoryForCurrentUser.standardizedFileURL.path
    let p = URL(fileURLWithPath: path).standardizedFileURL.path
    return p.hasPrefix(home + "/") ? "~" + p.dropFirst(home.count) : (p == home ? "~" : p)
}

func FS_expand(_ path: String, _ home: URL) -> URL {
    path.hasPrefix("~/") ? home.appendingPathComponent(String(path.dropFirst(2))) : URL(fileURLWithPath: path)
}
