import AppKit
import DevSweepCore
import Observation
import SwiftUI
import UserNotifications

/// The places in the app. Settings is inline, not a separate window.
enum SidebarItem: Hashable {
    case home
    case cleanUp
    case projects
    case health
    case history
    case settings
}

/// The four parts of Projects, like RepoShelf's tabs.
enum ProjectsTab: String, CaseIterable, Identifiable {
    case projects, cleanup, accounts, activity
    var id: String { rawValue }
    var title: String {
        switch self {
        case .projects: return "Projects"
        case .cleanup: return "Cleanup"
        case .accounts: return "Accounts"
        case .activity: return "Activity"
        }
    }
}

enum ProjectFilter: String, CaseIterable, Identifiable {
    case onMac, onGitHub, all
    var id: String { rawValue }
    var title: String {
        switch self {
        case .onMac: return "On this Mac"
        case .onGitHub: return "Only on GitHub"
        case .all: return "All"
        }
    }
}

/// One signed-in GitHub account and what it has on this Mac.
struct AccountSummary: Identifiable {
    var id: String { login }
    var login: String
    var isActive: Bool
    var repos: Int
    var onDisk: Int
    var bytes: Int64
}

/// Owners whose clones are here but who aren't a signed-in account.
struct OutsideOwner: Identifiable {
    var id: String { owner }
    var owner: String
    var projects: Int
    var bytes: Int64
}

enum ProjectSheet: Identifiable {
    case clone(String)
    case publish
    case addByURL
    case addAccount
    var id: String {
        switch self {
        case .clone(let id): return "clone:" + id
        case .publish: return "publish"
        case .addByURL: return "add"
        case .addAccount: return "account"
        }
    }
}

enum HealthTab: String, CaseIterable, Identifiable {
    case security, tools, ports
    var id: String { rawValue }
    var title: String {
        switch self {
        case .security: return "Security"
        case .tools: return "Tools and versions"
        case .ports: return "Ports"
        }
    }
}

/// Something worth surfacing on Home and in the menu bar.
struct HealthAlert: Identifiable {
    var id: String { tab.rawValue + ":" + target }
    var tab: HealthTab
    /// Item to open in that tab.
    var target: String
    var critical: Bool
    var text: String
    /// Set for alerts about a project; they open Projects instead.
    var projectID: String? = nil
}

/// Preferences that aren't per-window state.
enum AppSettings {
    static let defaults = UserDefaults.standard

    /// Folders searched for idle projects; nil means DevSweep's defaults.
    static var projectFolders: [String]? {
        get { defaults.stringArray(forKey: "projectFolders") }
        set { defaults.set(newValue, forKey: "projectFolders") }
    }

    private static func load<T: Decodable>(_ key: String) -> T? {
        defaults.data(forKey: key).flatMap { try? JSONDecoder().decode(T.self, from: $0) }
    }

    private static func save<T: Encodable>(_ value: T, _ key: String) {
        defaults.set(try? JSONEncoder().encode(value), forKey: key)
    }

    static var schedule: ScanSchedule {
        get { load("scanSchedule") ?? ScanSchedule() }
        set { save(newValue, "scanSchedule") }
    }

    /// Ask GitHub for new releases at launch and then about once a day.
    static var autoUpdateCheck: Bool {
        get { defaults.object(forKey: "autoUpdateCheck") as? Bool ?? true }
        set { defaults.set(newValue, forKey: "autoUpdateCheck") }
    }
    static var lastUpdateCheck: Date? {
        get { defaults.object(forKey: "lastUpdateCheck") as? Date }
        set { defaults.set(newValue, forKey: "lastUpdateCheck") }
    }
    /// A version the user chose "Later" for; it isn't announced again.
    static var skippedUpdate: String? {
        get { defaults.string(forKey: "skippedUpdate") }
        set { defaults.set(newValue, forKey: "skippedUpdate") }
    }

    static var alerts: AlertSettings {
        get { load("alertSettings") ?? AlertSettings() }
        set { save(newValue, "alertSettings") }
    }

    /// Days without opening a project before Cleanup suggests removing it.
    static var idleDays: Int {
        get { defaults.object(forKey: "idleDays") as? Int ?? 21 }
        set { defaults.set(newValue, forKey: "idleDays") }
    }

    static var welcomeDone: Bool {
        get { defaults.bool(forKey: "welcomeDone") }
        set { defaults.set(newValue, forKey: "welcomeDone") }
    }
}

@MainActor
@Observable
final class AppModel {
    var findings: [Finding] = []
    var lastScan: Date?
    var isScanning = false
    /// Where the current scan is; nil when not scanning.
    var scanProgress: ScanProgress?
    var scanStatus: String { scanProgress?.text ?? "Starting" }
    /// What the last scan did, check by check. Kept on disk for the scan report.
    var lastScanReport: ScanReport? = ScanReportStore.load()
    @ObservationIgnored private var progressSeq = 0
    var disk: DiskInfo? = DiskInfo.current()
    var ruleErrors: [String] = []

    var selection: SidebarItem? = .home
    var checked: Set<String> = []
    var chosenAction: [String: String] = [:]
    var inspectedID: String?

    var showReview = false
    var isCleaning = false
    var cleanStatus = ""
    var outcomes: [ActionOutcome]?

    var versions: VersionsResult?
    var isCheckingVersions = false
    var versionsStatus = ""
    var selectedRuntimeID: String?

    var healthTab: HealthTab = .security
    /// Which kind of cleanup the Clean up list shows; chosen in the sidebar.
    var cleanupKind: CleanupKind?
    /// Clean up shows what's left out of scans instead of what was found.
    var showingIgnored = false

    func showCleanup(_ kind: CleanupKind?) {
        cleanupKind = kind
        showingIgnored = false
    }

    /// Opens Clean up with this item's details showing, clearing a filter that
    /// would hide it. Just Clean up when the last scan no longer has it.
    func showFinding(_ id: String) {
        showingIgnored = false
        if let f = findings.first(where: { $0.id == id }) {
            if let kind = cleanupKind, CleanupKind.of(f) != kind { cleanupKind = nil }
            inspectedID = id
        }
        selection = .cleanUp
    }

    func showIgnored() {
        broughtBack = nil
        inspectedID = nil
        justIgnored = nil
        showingIgnored = true
    }
    var security: [SecurityFinding] = []
    var isCheckingSecurity = false
    var selectedSecurityID: String?
    var ports: [ListeningPort] = []
    var isLoadingPorts = false
    var selectedPortID: String?

    var projects: [Project] = []
    var githubAccounts: [GitHubAccount] = []
    /// nil until the first check finishes.
    var githubStatus: GitHubClient.Status?
    var hasCheckedSecurity = false
    /// FileVault, the firewall, Gatekeeper and SIP.
    var macSecurity: [MacSecurityCheck] = []
    var hasLoadedPorts = false
    var isLoadingProjects = false
    var hasLoadedProjects = false
    var projectsMessage: String?
    /// Folders DevSweep is scanning but macOS won't let it open.
    var blockedProjectFolders: [String] = []
    var projectsTab: ProjectsTab = .projects
    var idleDays = AppSettings.idleDays
    var projectFilter: ProjectFilter = .onMac
    var accountFilter: String?
    var selectedProjectID: String?
    var projectSheet: ProjectSheet?
    var busyProjectID: String?
    /// Projects being moved to the Trash right now; their rows say "Removing…".
    var removingProjectIDs: Set<String> = []
    var projectsState = ProjectsState()

    var schedule = AppSettings.schedule
    var alertSettings = AppSettings.alerts
    var loginState = LoginItem.state
    var notificationsStatus: UNAuthorizationStatus = .notDetermined
    var lastScheduledRun: Date?
    var update: UpdateInfo?
    var isCheckingUpdate = false
    /// Result of the last check, for Settings: "You're up to date", or why it failed.
    var updateStatus: String?
    var autoUpdateCheck = AppSettings.autoUpdateCheck
    @ObservationIgnored private var backgroundTask: Task<Void, Never>?

    var changes: ScanChanges?
    var showWelcome = !AppSettings.welcomeDone && ProcessInfo.processInfo.environment["DEVSWEEP_SHOTS"] == nil

    var historyEntries: [HistoryEntry] = []
    var ignoredIDs: Set<String> = []
    /// The item ignored a moment ago, offered back with Undo in Clean up.
    var justIgnored: Finding?
    /// What happened to the item that just stopped being ignored.
    var broughtBack: String?
    /// Items ignored since the last scan, and where they were in the list, so
    /// bringing one back doesn't need a new scan.
    @ObservationIgnored private var hiddenFindings: [String: (finding: Finding, index: Int)] = [:]
    @ObservationIgnored private var rescanQueued = false
    @ObservationIgnored private lazy var rulesForNames = RuleLoader.loadAll().rules
    var errorMessage: String?
    var hasFullDiskAccess = FullDiskAccess.isGranted

    @ObservationIgnored let history = HistoryStore()
    @ObservationIgnored let ignores = IgnoreStore()
    @ObservationIgnored let snapshots = ScanSnapshotStore()
    @ObservationIgnored let projectStore = ProjectStore()
    @ObservationIgnored let alertStore = AlertStore()

    init() {
        historyEntries = history.entries
        ignoredIDs = ignores.ids
        projectsState = projectStore.state
        lastScheduledRun = alertStore.data.lastScheduledRun
        Notifier.install { [weak self] target in self?.open(target) }
        startBackgroundLoop()
    }

    // MARK: - Derived

    var totalSize: Int64 { findings.reduce(0) { $0 + $1.size } }

    /// A scan has finished at least once, so sizes and counts mean something.
    var hasScanned: Bool { lastScan != nil }

    /// Security, versions and ports have all been looked at.
    var hasCheckedHealth: Bool { versions != nil && hasCheckedSecurity }
    var isCheckingHealth: Bool { isCheckingVersions || isCheckingSecurity }

    /// What was cleaned in the last 7 days, from History.
    var cleanedThisWeek: (count: Int, bytes: Int64) {
        let since = Date().addingTimeInterval(-7 * 86_400)
        let recent = historyEntries.filter { $0.date >= since && $0.restoredAt == nil }
        return (recent.count, recent.reduce(0) { $0 + $1.size })
    }

    func size(of category: DevSweepCore.Category) -> Int64 {
        findings.filter { $0.category == category }.reduce(0) { $0 + $1.size }
    }

    func count(of category: DevSweepCore.Category) -> Int {
        findings.filter { $0.category == category }.count
    }

    var inspected: Finding? { findings.first { $0.id == inspectedID } }

    func action(for f: Finding) -> CleanAction {
        if let id = chosenAction[f.id], let a = f.actions.first(where: { $0.id == id }) { return a }
        return f.defaultAction ?? CleanAction(kind: .trash)
    }

    func setAction(_ a: CleanAction, for f: Finding) { chosenAction[f.id] = a.id }

    /// Opens the explanation for this item, or closes it if it is already open.
    func toggleExplanation(for f: Finding) {
        inspectedID = inspectedID == f.id ? nil : f.id
    }

    func closeExplanation() { inspectedID = nil }

    var checkedFindings: [Finding] { findings.filter { checked.contains($0.id) } }
    /// What actually gets cleaned: checked items, minus any parts (browser
    /// profiles) unticked in Review. An item with every part unticked drops out.
    var plan: [PlannedAction] {
        checkedFindings.compactMap { f in
            f.restricted(excluding: excludedParts[f.id] ?? []).map { PlannedAction(finding: $0, action: action(for: f)) }
        }
    }
    var checkedSize: Int64 { plan.reduce(0) { $0 + $1.finding.size } }

    /// Parts unticked in Review, by finding. Parts start ticked unless their
    /// rule marks them otherwise.
    var excludedParts: [String: Set<String>] = [:]
    /// Parts present after the last scan, so a default is applied only once.
    @ObservationIgnored private var seenParts: Set<String> = []

    func isPartIncluded(_ part: FindingPart, in f: Finding) -> Bool { !(excludedParts[f.id]?.contains(part.path) ?? false) }

    func setPart(_ part: FindingPart, of f: Finding, included: Bool) {
        var set = excludedParts[f.id] ?? []
        if included { set.remove(part.path) } else { set.insert(part.path) }
        excludedParts[f.id] = set.isEmpty ? nil : set
    }

    func setAllParts(of f: Finding, included: Bool) {
        excludedParts[f.id] = included ? nil : Set((f.parts ?? []).map(\.path))
    }

    // MARK: - Scanning

    func scan() {
        guard !isScanning else { return }
        isScanning = true
        scanProgress = nil
        progressSeq = 0
        hasFullDiskAccess = FullDiskAccess.isGranted
        let ignored = ignores.ids
        let roots = AppSettings.projectFolders
        Task {
            let (rules, errors) = RuleLoader.loadAll()
            let context = await Task.detached { ScanContext(projectRoots: roots) }.value
            // Updates arrive from many threads; numbering them keeps a late,
            // older one from overwriting a newer status.
            let seq = SequenceCounter()
            let result = await Scanner(rules: rules, context: context).scan(ignored: ignored) { [self] p in
                let n = seq.next()
                Task { @MainActor in
                    guard self.isScanning, n > self.progressSeq else { return }
                    self.progressSeq = n
                    self.scanProgress = p
                }
            }
            lastScanReport = result.report
            if let r = result.report { ScanReportStore.save(r) }
            scanProgress = nil
            // Anything ignored while the scan ran stays out.
            hiddenFindings = [:]
            for (i, f) in result.findings.enumerated() where ignoredIDs.contains(f.id) { hiddenFindings[f.id] = (f, i) }
            findings = result.findings.filter { !ignoredIDs.contains($0.id) }
            disk = result.disk ?? DiskInfo.current()
            ruleErrors = errors
            lastScan = result.date
            changes = snapshots.changes(for: findings)
            snapshots.record(findings, diskFree: disk?.free)
            let ids = Set(findings.map(\.id))
            checked = checked.intersection(ids)
            // Keep unticked parts only for parts that still exist.
            excludedParts = excludedParts.compactMapValues { set in
                let left = set.filter { p in findings.contains { $0.paths.contains(p) } }
                return left.isEmpty ? nil : left
            }
            // Parts seen for the first time start the way their rule says
            // (projects with AI chat history start unticked).
            for f in findings {
                for part in f.parts ?? [] where !part.selectedByDefault && !seenParts.contains(part.path) {
                    excludedParts[f.id, default: []].insert(part.path)
                }
            }
            seenParts = Set(findings.flatMap { $0.parts?.map(\.path) ?? [] })
            if let i = inspectedID, !ids.contains(i) { inspectedID = nil }
            isScanning = false
            if rescanQueued { rescanQueued = false; scan() }
            #if DEBUG
            if let dir = ProcessInfo.processInfo.environment["DEVSWEEP_SHOTS"] {
                await ScreenshotTour.run(model: self, to: URL(fileURLWithPath: dir))
            }
            #endif
        }
    }

    /// Plain text to paste into an email or an issue: what the last scan did,
    /// the Mac's permission state and folder access. No file or project names.
    func scanReportText() -> String {
        var lines: [String] = []
        let info = Bundle.main.infoDictionary
        lines.append("DevSweep \(info?["CFBundleShortVersionString"] as? String ?? "?") (\(info?["CFBundleVersion"] as? String ?? "?"))")
        lines.append("macOS \(ProcessInfo.processInfo.operatingSystemVersionString)")
        #if arch(arm64)
        lines.append("Apple silicon")
        #else
        lines.append("Intel")
        #endif
        if let d = disk { lines.append("Disk: \(SizeFormat.string(d.free)) free of \(SizeFormat.string(d.total))") }
        lines.append("Full Disk Access: \(FullDiskAccess.isGranted ? "on" : "off")")
        guard let r = lastScanReport else { lines.append("No scan yet."); return lines.joined(separator: "\n") }
        lines.append("Last scan: \(r.date.formatted(date: .abbreviated, time: .shortened))")
        lines.append(r.summary)
        lines.append("Found: \(findings.count) items, \(SizeFormat.string(totalSize))")
        lines.append("")
        lines.append("Folders:")
        for f in r.folders { lines.append("  \(f.path): \(f.state == .ok ? "readable" : f.state == .denied ? "BLOCKED by macOS" : "not on this Mac")") }
        lines.append("")
        lines.append("Checks (slowest first, finding + measuring):")
        for c in r.checks.sorted(by: { $0.seconds + $0.measureSeconds > $1.seconds + $1.measureSeconds }) {
            let result: String
            switch c.outcome {
            case .found: result = "\(c.found) found"
            case .nothingFound: result = "nothing found"
            case .timedOut: result = "SKIPPED, over \(Int(r.checkTimeout)) s"
            }
            lines.append(String(format: "  %5.1f + %5.1f s  ", c.seconds, c.measureSeconds) + "\(c.title): \(result)")
        }
        lines.append(String(format: "Measuring: %.1f s · total: %.1f s", r.measuringSeconds, r.totalSeconds))
        if !ruleErrors.isEmpty { lines.append(""); lines.append("Rule errors:"); lines += ruleErrors.map { "  " + $0 } }
        return lines.joined(separator: "\n")
    }

    // MARK: - Runtimes and versions

    func checkVersions() {
        guard !isCheckingVersions else { return }
        isCheckingVersions = true
        versionsStatus = "Starting"
        let report: @Sendable (String) -> Void = { [self] s in Task { @MainActor in self.versionsStatus = s } }
        let roots = AppSettings.projectFolders
        Task {
            let result = await Task.detached { await RuntimeScanner().scan(projectRoots: roots, progress: report) }.value
            versions = result
            if let id = selectedRuntimeID, !allRuntimeIDs.contains(id) { selectedRuntimeID = nil }
            isCheckingVersions = false
        }
    }

    var allRuntimeIDs: [String] {
        guard let v = versions else { return [] }
        return v.runtimes.map(\.id) + (v.homebrew != nil ? ["homebrew"] : []) + (v.macOS != nil ? ["macos"] : [])
    }

    func toggleRuntime(_ id: String) {
        selectedRuntimeID = selectedRuntimeID == id ? nil : id
    }

    func runInTerminal(_ step: RuntimeStep) {
        do { try TerminalRunner.run(step) } catch { errorMessage = error.localizedDescription }
    }

    // MARK: - Security and ports

    /// Debug screenshots use sample data; real scans must not replace it.
    @ObservationIgnored var useSampleData = false

    func checkSecurity() {
        guard !isCheckingSecurity, !useSampleData else { return }
        isCheckingSecurity = true
        let roots = AppSettings.projectFolders
        Task {
            let (found, mac) = await Task.detached { (SecurityScanner.scan(projectRoots: roots), MacSecurity.scan()) }.value
            security = found
            macSecurity = mac
            if let id = selectedSecurityID, !security.contains(where: { $0.id == id }), !macSecurity.contains(where: { $0.id == id }) {
                selectedSecurityID = nil
            }
            hasCheckedSecurity = true
            isCheckingSecurity = false
        }
    }

    /// Security findings minus the ones you've marked as handled.
    var visibleSecurity: [SecurityFinding] { security.filter { !ignoredIDs.contains($0.id) } }

    /// Mac protections that are off and haven't been set aside.
    var macSecurityProblems: [MacSecurityCheck] { macSecurity.filter { $0.needsAttention && !ignoredIDs.contains($0.id) } }

    /// Everything the Security tab counts as needing action.
    var securityAttentionCount: Int { visibleSecurity.filter { $0.level != .ok }.count + macSecurityProblems.count }

    func markHandled(_ c: MacSecurityCheck) {
        ignores.ignore(c.id)
        ignoredIDs = ignores.ids
    }

    /// Reads the protections again, after a visit to System Settings.
    func recheckMacSecurity() {
        guard hasCheckedSecurity, !useSampleData else { return }
        Task { macSecurity = await Task.detached { MacSecurity.scan() }.value }
    }

    func refreshPorts() {
        guard !isLoadingPorts, !useSampleData else { return }
        isLoadingPorts = true
        let installs = versions?.runtimes.flatMap(\.installs) ?? []
        Task {
            ports = await Task.detached { PortScanner.scan(installs: installs) }.value
            if let id = selectedPortID, !ports.contains(where: { $0.id == id }) { selectedPortID = nil }
            hasLoadedPorts = true
            isLoadingPorts = false
        }
    }

    func stop(_ port: ListeningPort) {
        if !PortScanner.stop(port.pid) { errorMessage = "Couldn't stop \(port.label). It may belong to another user." }
        selectedPortID = nil
        Task {
            try? await Task.sleep(for: .milliseconds(700))
            refreshPorts()
        }
    }

    /// Moves a secret file to the Trash through the cleaner, so it shows in History.
    func trash(_ f: SecurityFinding) {
        let finding = Finding(
            id: f.id, ruleID: "security", title: f.title, subtitle: f.path, category: .leftovers, risk: .holdsData,
            paths: [f.path], size: FS_size(f.path), explanation: Explanation(what: f.why, why: f.why, ifDeleted: f.whatToDo),
            checks: [], actions: [CleanAction(kind: .trash)], blockingApps: [], blockers: [])
        let result = Cleaner(history: history).run([PlannedAction(finding: finding, action: CleanAction(kind: .trash))])
        if let r = result.first, !r.succeeded { errorMessage = r.message }
        historyEntries = history.entries
        selectedSecurityID = nil
        checkSecurity()
    }

    func markHandled(_ f: SecurityFinding) {
        ignores.ignore(f.id)
        ignoredIDs = ignores.ids
        selectedSecurityID = nil
    }

    func runFix(_ f: SecurityFinding) {
        guard let fix = f.fix else { return }
        runInTerminal(RuntimeStep(kind: .remove, title: f.title, detail: f.whatToDo, commands: fix))
    }

    /// Everything that needs attention in Health, most serious first.
    var healthAlerts: [HealthAlert] {
        var out: [HealthAlert] = []
        // Files of the same kind in the same folder become one alert.
        let problems = visibleSecurity.filter { $0.level != .ok }
        let groups = Dictionary(grouping: problems) { f in
            f.title + "|" + URL(fileURLWithPath: f.path).deletingLastPathComponent().path
        }
        for f in problems where groups[f.title + "|" + URL(fileURLWithPath: f.path).deletingLastPathComponent().path]?.first?.id == f.id {
            let same = groups[f.title + "|" + URL(fileURLWithPath: f.path).deletingLastPathComponent().path] ?? [f]
            let folder = URL(fileURLWithPath: f.path).deletingLastPathComponent().lastPathComponent
            let text: String
            if f.kind == .envFile { text = f.title }
            else if same.count > 1 { text = "\(same.count) \(f.title.replacingOccurrences(of: "codes", with: "code")) files in \(folder), stored as plain text" }
            else { text = "\(f.title) in \(folder), stored as plain text" }
            out.append(HealthAlert(tab: .security, target: f.id, critical: f.level == .critical, text: text))
        }
        for c in macSecurityProblems {
            out.append(HealthAlert(tab: .security, target: c.id, critical: false, text: "\(c.title) is off"))
        }
        for a in versionAlerts {
            out.append(HealthAlert(tab: .tools, target: a.id, critical: a.issue.level == .critical, text: a.issue.text))
        }
        for p in projectsNeedingPush {
            let n = p.safety?.unpushedCommits ?? 0
            out.append(HealthAlert(tab: .tools, target: p.id, critical: false,
                                   text: "\(p.name) has \(n) commit\(n == 1 ? "" : "s") that aren't on GitHub", projectID: p.id))
        }
        for p in versions?.projects ?? [] where p.status != .ok {
            out.append(HealthAlert(tab: .tools, target: "projects", critical: false, text: p.message))
        }
        return out.enumerated().sorted { ($0.element.critical ? 0 : 1, $0.offset) < ($1.element.critical ? 0 : 1, $1.offset) }.map(\.element)
    }

    /// Home's short list: the most important alerts, with room kept for a dev
    /// server other devices can reach, then an item waiting for an app to quit.
    var homeAlerts: [HealthAlert] {
        let port = ports.first { $0.isDevelopment && $0.reachableFromNetwork }.map {
            HealthAlert(tab: .ports, target: $0.id, critical: false,
                        text: "\($0.label) on port \($0.port) can be reached by other devices on your network")
        }
        return Array(healthAlerts.prefix(port == nil ? 4 : 3)) + [port].compactMap { $0 }
    }

    var homeBlocked: Finding? { findings.first { !$0.blockingApps.isEmpty } }

    var healthAttentionCount: Int {
        (versions?.attentionCount ?? 0) + securityAttentionCount
    }

    /// Settings opens inside the main window, on the given tab.
    func openSettings() {
        projectSheet = nil
        selection = .settings
    }

    func open(_ alert: HealthAlert) {
        if let id = alert.projectID {
            selection = .projects
            projectsTab = .projects
            projectFilter = .onMac
            selectedProjectID = id
            return
        }
        selection = .health
        healthTab = alert.tab
        switch alert.tab {
        case .security: selectedSecurityID = alert.target
        case .tools: selectedRuntimeID = alert.target
        case .ports: selectedPortID = alert.target
        }
    }

    /// Critical and warning issues across runtimes.
    var versionAlerts: [(id: String, issue: RuntimeIssue)] {
        guard let v = versions else { return [] }
        var out: [(String, RuntimeIssue)] = []
        for r in v.runtimes + [v.macOS].compactMap({ $0 }) {
            out += r.issues.filter { $0.level != .info }.map { (r.id, $0) }
        }
        if let b = v.homebrew { out += b.issues.filter { $0.level != .info }.map { ("homebrew", $0) } }
        return out.sorted { ($0.1.level == .critical ? 0 : 1) < ($1.1.level == .critical ? 0 : 1) }
    }

    // MARK: - Updates

    static var currentVersion: String {
        #if DEBUG
        if let fake = ProcessInfo.processInfo.environment["DEVSWEEP_FAKE_VERSION"] { return fake }
        #endif
        return Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "0"
    }

    /// Installed with `brew install --cask`, so Homebrew can update it.
    var installedViaHomebrew: Bool {
        ["/opt/homebrew/Caskroom/devsweep", "/usr/local/Caskroom/devsweep"].contains { FileManager.default.fileExists(atPath: $0) }
    }

    func setAutoUpdateCheck(_ on: Bool) {
        autoUpdateCheck = on
        AppSettings.autoUpdateCheck = on
        if on { checkForUpdate(manual: false) }
    }

    /// At launch, and then at most once every 20 hours.
    func checkForUpdateIfDue() {
        guard autoUpdateCheck, ProcessInfo.processInfo.environment["DEVSWEEP_SHOTS"] == nil else { return }
        if let last = AppSettings.lastUpdateCheck, Date().timeIntervalSince(last) < 20 * 3600 { return }
        checkForUpdate(manual: false)
    }

    func checkForUpdate(manual: Bool) {
        guard !isCheckingUpdate, !useSampleData else { return }
        isCheckingUpdate = true
        if manual { updateStatus = nil }
        Task {
            let outcome = await UpdateChecker.check(current: Self.currentVersion)
            isCheckingUpdate = false
            switch outcome {
            case .available(let info):
                AppSettings.lastUpdateCheck = Date()
                if manual || AppSettings.skippedUpdate != info.version { update = info }
                updateStatus = "DevSweep \(info.version) is available."
            case .upToDate:
                AppSettings.lastUpdateCheck = Date()
                update = nil
                updateStatus = "You're up to date."
            case .failed(let message):
                // A quiet failure in the background; only a manual check says why.
                if manual { updateStatus = message }
            }
        }
    }

    /// Homebrew installs update in Terminal; everyone else gets the release page.
    func installUpdate() {
        guard let update else { return }
        if installedViaHomebrew {
            runInTerminal(RuntimeStep(kind: .upgrade, title: "Update DevSweep",
                                      detail: "Updates DevSweep with Homebrew. Quit and reopen DevSweep when it's done.",
                                      commands: ["brew update && brew upgrade --cask devsweep"]))
        } else {
            NSWorkspace.shared.open(update.pageURL)
        }
    }

    func skipUpdate() {
        AppSettings.skippedUpdate = update?.version
        update = nil
    }

    // MARK: - Scheduled scans and alerts

    /// "Monday 09:00", or nil when scheduled scans are off.
    var nextScanText: String? {
        guard schedule.enabled, let next = schedule.nextRun(after: lastScheduledRun ?? Date()) else { return nil }
        return next.formatted(.dateTime.weekday(.wide).hour().minute())
    }

    func setSchedule(_ new: ScanSchedule) {
        let wasOff = !schedule.enabled
        schedule = new
        AppSettings.schedule = new
        if new.enabled, wasOff || alertStore.data.lastScheduledRun == nil {
            // The first run is the next scheduled time, not right now.
            alertStore.update { $0.lastScheduledRun = Date() }
            lastScheduledRun = alertStore.data.lastScheduledRun
            Task { await Notifier.requestPermission(); await refreshNotificationStatus() }
        }
    }

    func setAlertSettings(_ new: AlertSettings) {
        alertSettings = new
        AppSettings.alerts = new
    }

    func setLoginItem(_ on: Bool) {
        do { try LoginItem.set(on) } catch { errorMessage = "Couldn't change Open at login: \(error.localizedDescription)" }
        loginState = LoginItem.state
    }

    func refreshNotificationStatus() async {
        notificationsStatus = await Notifier.status()
        loginState = LoginItem.state
    }

    func sendTestNotification() {
        Task {
            if await Notifier.status() == .notDetermined { await Notifier.requestPermission() }
            await refreshNotificationStatus()
            guard Notifier.available else {
                errorMessage = "Notifications only work when DevSweep runs as an app, for example from Applications."; return
            }
            await Notifier.send(title: "DevSweep alerts are working", body: "You'll see messages like this when something needs attention.",
                                target: .cleanUp)
        }
    }

    /// Checks every ten minutes and when the Mac wakes, and scans if a scheduled run has been missed.
    func startBackgroundLoop() {
        #if DEBUG
        if ProcessInfo.processInfo.environment["DEVSWEEP_ALERT_DRYRUN"] == "1" {
            Task { await alertDryRun() }
            return
        }
        #endif
        guard backgroundTask == nil, ProcessInfo.processInfo.environment["DEVSWEEP_SHOTS"] == nil else { return }
        backgroundTask = Task { [weak self] in
            while !Task.isCancelled {
                await self?.runScheduledScanIfDue()
                try? await Task.sleep(for: .seconds(600))
            }
        }
        NSWorkspace.shared.notificationCenter.addObserver(forName: NSWorkspace.didWakeNotification, object: nil, queue: .main) { [self] _ in
            Task { @MainActor in await self.runScheduledScanIfDue() }
        }
    }

    #if DEBUG
    /// DEVSWEEP_ALERT_DRYRUN=1: a real scan, then the real alert rules with throwaway
    /// memory and everything switched on, printed instead of sent.
    private func alertDryRun() async {
        await scanEverythingAndWait()
        var settings = AlertSettings()
        settings.diskPercent = 1
        settings.growthGB = 0
        var ledger = AlertLedger()
        let input = makeAlertInputs(knownSecretIDs: [])
        let events = AlertEvaluator.evaluate(input, settings: settings, ledger: &ledger)
        print("dryrun: disk used \(Int(input.diskUsedPercent ?? 0))%, \(input.grew.count) grew, \(input.endOfLife.count) end-of-life, \(input.secrets.count) secret files")
        for e in events { print("dryrun: [\(e.target.rawValue)] \(e.title) | \(e.body)") }
        print("dryrun: DONE \(events.count) events")
        exit(0)
    }
    #endif

    func runScheduledScanIfDue(now: Date = Date()) async {
        guard schedule.isDue(lastRun: alertStore.data.lastScheduledRun, now: now),
              !isScanning, !isCheckingVersions, !isCheckingSecurity, !isLoadingProjects, !isCleaning else { return }
        await scanEverythingAndWait()
        await evaluateAlerts(now: Date())
        alertStore.update { $0.lastScheduledRun = Date() }
        lastScheduledRun = alertStore.data.lastScheduledRun
    }

    func scanEverythingAndWait() async {
        scanEverything()
        var waited = 0
        while (isScanning || isCheckingVersions || isCheckingSecurity || isLoadingProjects || isLoadingPorts) && waited < 900 {
            try? await Task.sleep(for: .seconds(1))
            waited += 1
        }
    }

    /// What the latest scan means for the alert rules.
    func makeAlertInputs(knownSecretIDs: Set<String>?) -> AlertInputs {
        let used = disk.map { Double($0.total - $0.free) / Double(max($0.total, 1)) * 100 }
        let eol = Dictionary(grouping: versionAlerts.filter { $0.issue.level == .critical }, by: \.id)
            .map { AlertItem(id: $0.key, text: $0.value[0].issue.text) }
        let secrets = visibleSecurity.filter { $0.level != .ok }.map { f in
            AlertItem(id: f.path, text: "\(f.title) in \(URL(fileURLWithPath: f.path).deletingLastPathComponent().lastPathComponent)")
        }
        return AlertInputs(
            diskUsedPercent: used,
            grew: (changes?.grew ?? []).map { AlertGrowth(title: $0.title, bytes: $0.bytes) },
            endOfLife: eol, secrets: secrets, knownSecretIDs: knownSecretIDs)
    }

    /// Turns the latest scan into notifications, once per problem.
    func evaluateAlerts(now: Date) async {
        let input = makeAlertInputs(knownSecretIDs: alertStore.data.knownSecretIDs.map(Set.init))
        var ledger = alertStore.data.ledger
        let events = AlertEvaluator.evaluate(input, settings: alertSettings, ledger: &ledger, now: now)
        alertStore.update { $0.ledger = ledger; $0.knownSecretIDs = input.secrets.map(\.id) }
        for e in events { await Notifier.send(e) }
    }

    /// Opens the screen a notification is about, bringing the window back if it was closed.
    func open(_ target: AlertTarget) {
        switch target {
        case .cleanUp: selection = .cleanUp
        case .healthTools: selection = .health; healthTab = .tools
        case .healthSecurity: selection = .health; healthTab = .security
        }
        NSApp.activate(ignoringOtherApps: true)
        if let w = NSApp.windows.first(where: { $0.identifier?.rawValue.hasPrefix("main") == true }) {
            w.makeKeyAndOrderFront(nil)
        } else {
            NSWorkspace.shared.open(Bundle.main.bundleURL)
        }
    }

    // MARK: - Projects

    /// Folders searched for clones: your project folders plus where downloads land.
    var projectScanRoots: [URL] {
        let home = FileManager.default.homeDirectoryForCurrentUser
        let paths = (AppSettings.projectFolders ?? RuleLoader.defaultProjectRoots) + [projectsState.workspaceRoot]
        return FS_uniqueDirectories(paths, home: home)
    }

    /// A refresh asked for while another is running; it runs right after, so a
    /// change made mid-refresh (a removal) is never overwritten by stale results.
    @ObservationIgnored private var refreshQueued = false

    func refreshProjects() {
        guard !useSampleData else { return }
        guard !isLoadingProjects else { refreshQueued = true; return }
        isLoadingProjects = true
        let roots = projectScanRoots
        let store = projectStore
        Task {
            // Stage 1: what's on this Mac. Shown right away on the first load, so
            // the list isn't empty while GitHub answers.
            let (local, firstPass) = await Task.detached { () -> ([LocalClone], [Project]) in
                let local = ProjectScanner.scanLocal(roots: roots)
                // Remember where each clone lives, so a removed one comes back to the same folder.
                store.update { s in
                    for c in local {
                        guard let slug = c.slug else { continue }
                        let account = s.known.first { $0.nameWithOwner.lowercased() == slug.lowercased() }?.account
                            ?? String(slug.split(separator: "/")[0])
                        let parent = FS_abbreviate(c.path.deletingLastPathComponent().path)
                        if let i = s.known.firstIndex(where: { $0.nameWithOwner.lowercased() == slug.lowercased() }) {
                            s.known[i].lastParent = parent
                        } else {
                            s.known.append(.init(nameWithOwner: slug, account: account, lastParent: parent))
                        }
                    }
                }
                let merged = ProjectScanner.merge(local: local, remote: [], state: store.state,
                                                  home: FileManager.default.homeDirectoryForCurrentUser)
                return (local, merged)
            }.value
            let blocked = ProjectScanner.unreadableRoots(roots).map { FS_abbreviate($0.path) }
            if !useSampleData { blockedProjectFolders = blocked }
            if !useSampleData, !hasLoadedProjects {
                projects = firstPass
                projectsState = projectStore.state
                hasLoadedProjects = true
            }

            // Stage 2: GitHub accounts and their repositories.
            let result = await Task.detached { () -> ([Project], [GitHubAccount], String?, GitHubClient.Status) in
                var message: String?
                var remote: [RemoteRepo] = []
                var accounts: [GitHubAccount] = []
                let status = GitHubClient.status()
                if case .signedIn(let found) = status {
                    accounts = found
                    for a in accounts {
                        do { remote += try GitHubClient.repos(for: a.login, token: try GitHubClient.token(for: a.login)) }
                        catch { message = "Couldn't list \(a.login)'s repositories: \(error.localizedDescription)" }
                    }
                    remote = GitHubClient.mergeAccounts(remote)
                }
                // Clones found earlier may belong to an account only GitHub can name.
                store.update { s in
                    for r in remote {
                        if let i = s.known.firstIndex(where: { $0.nameWithOwner.lowercased() == r.nameWithOwner.lowercased() }) {
                            s.known[i].account = r.account
                        }
                    }
                }
                let merged = ProjectScanner.merge(local: local, remote: remote, state: store.state,
                                                  home: FileManager.default.homeDirectoryForCurrentUser)
                return (merged, accounts, message, status)
            }.value
            // Screenshots use sample data; a real scan finishing late must not replace it.
            guard !useSampleData else { isLoadingProjects = false; return }
            projects = result.0
            githubAccounts = result.1
            githubStatus = result.3
            projectsMessage = result.2
            projectsState = projectStore.state
            hasLoadedProjects = true
            isLoadingProjects = false
            if refreshQueued { refreshQueued = false; refreshProjects(); return }
            if let id = selectedProjectID, !projects.contains(where: { $0.id == id }) { selectedProjectID = nil }
        }
    }

    var selectedProject: Project? { projects.first { $0.id == selectedProjectID } }

    func toggleProject(_ p: Project) { selectedProjectID = selectedProjectID == p.id ? nil : p.id }

    /// Projects with commits that exist only on this Mac.
    var projectsNeedingPush: [Project] {
        projects.filter { $0.onDisk && ($0.safety?.hasRemote ?? false) && ($0.safety?.unpushedCommits ?? 0) > 0 }
    }

    var visibleProjects: [Project] {
        projects.filter { p in
            if let a = accountFilter, (p.account ?? p.owner) != a { return false }
            switch projectFilter {
            case .onMac: return p.onDisk
            case .onGitHub: return !p.onDisk
            case .all: return true
            }
        }
    }

    /// Projects on this Mac that haven't been opened or changed for `idleDays`.
    var idleProjects: [Project] {
        let cutoff = Date().addingTimeInterval(-Double(idleDays) * 86_400)
        return projects.filter { $0.onDisk && ($0.lastUsed ?? .distantPast) < cutoff }
            .sorted { $0.localSize > $1.localSize }
    }

    func setIdleDays(_ days: Int) {
        idleDays = days
        AppSettings.idleDays = days
    }

    var accountSummaries: [AccountSummary] {
        githubAccounts.map { a in
            let mine = projects.filter { $0.account == a.login }
            return AccountSummary(login: a.login, isActive: a.isActive, repos: mine.filter(\.onGitHub).count,
                                  onDisk: mine.filter(\.onDisk).count, bytes: mine.reduce(0) { $0 + $1.localSize })
        }
    }

    /// Clones from organisations or accounts you aren't signed in to.
    var outsideOwners: [OutsideOwner] {
        let signedIn = Set(githubAccounts.map(\.login))
        let outside = projects.filter { $0.onDisk && $0.onGitHub && !signedIn.contains($0.account ?? $0.owner) && $0.account == nil }
        return Dictionary(grouping: outside, by: \.owner).map {
            OutsideOwner(owner: $0.key, projects: $0.value.count, bytes: $0.value.reduce(0) { $0 + $1.localSize })
        }.sorted { $0.bytes > $1.bytes }
    }

    var activity: [ProjectActivity] { projectsState.activity }

    /// Adds a line to the Activity trail.
    func logProject(_ kind: ProjectActivity.Kind, _ subject: String, _ detail: String = "") {
        projectStore.log(kind, subject, detail)
        projectsState = projectStore.state
    }

    func openInEditor(_ p: Project) {
        guard let path = p.localPath else { return }
        projectStore.update { $0.lastOpened[p.nameWithOwner] = Date() }
        projectsState = projectStore.state
        if let i = projects.firstIndex(where: { $0.id == p.id }) { projects[i].lastOpened = Date() }
        if Shell.locate("code") != nil {
            Shell.run(["code", path], timeout: 20)
        } else {
            NSWorkspace.shared.open([URL(fileURLWithPath: path)], withApplicationAt: URL(fileURLWithPath: "/Applications/Visual Studio Code.app"),
                                    configuration: NSWorkspace.OpenConfiguration())
        }
    }

    func openOnGitHub(_ p: Project) {
        if let url = URL(string: "https://github.com/\(p.nameWithOwner)") { NSWorkspace.shared.open(url) }
    }

    /// Pushing uses your normal git setup, so it runs where you can see it.
    func push(_ p: Project) {
        guard let path = p.localPath else { return }
        let n = p.safety?.unpushedCommits ?? 0
        logProject(.push, p.nameWithOwner, "Started pushing \(n) commit\(n == 1 ? "" : "s")")
        runInTerminal(RuntimeStep(kind: .upgrade, title: "Push \(p.name)",
                                  detail: "Pushes the current branch to GitHub. Other branches aren't pushed.",
                                  commands: ["cd \(shellQuote(path))", "git push || git push -u origin HEAD"]))
    }

    /// Moves the folder to the Trash (restorable from History). Only when nothing would be lost.
    /// A project with work that exists nowhere else. Removing it asks first, every time.
    var pendingRiskyRemoval: Project?

    /// Takes projects off this Mac in the list right away, without waiting for
    /// the slow full refresh. They stay listed as downloadable from GitHub.
    private func markRemoved(_ ids: [String]) {
        for i in projects.indices where ids.contains(projects[i].id) {
            projects[i].localPath = nil
            projects[i].localSize = 0
            projects[i].safety = nil
        }
        // A clone that only existed locally has nothing to download again.
        projects.removeAll { ids.contains($0.id) && !$0.onGitHub }
    }

    func removeFromMac(_ p: Project) {
        guard let path = p.localPath else { return }
        let finding = Finding(id: "project:" + p.id, ruleID: "projects", title: p.nameWithOwner, subtitle: path, category: .projects,
                              risk: .holdsData, paths: [path], size: p.localSize,
                              explanation: Explanation(what: "A project folder.", why: "", ifDeleted: "Download it again from GitHub.",
                                                       undo: "Download it again from Projects, or restore it from History."),
                              checks: [], actions: [CleanAction(kind: .trash)], blockingApps: [], blockers: [])
        busyProjectID = p.id
        removingProjectIDs.insert(p.id)
        selectedProjectID = nil
        let history = self.history
        Task {
            let results = await Task.detached { Cleaner(history: history).run([PlannedAction(finding: finding, action: CleanAction(kind: .trash))]) }.value
            if let r = results.first, !r.succeeded { errorMessage = r.message }
            else {
                markRemoved([p.id])
                logProject(.remove, p.nameWithOwner, "Freed \(SizeFormat.string(p.localSize)). In the Trash; restore from History.")
            }
            removingProjectIDs.remove(p.id)
            historyEntries = history.entries
            disk = DiskInfo.current()
            busyProjectID = nil
            refreshProjects()
        }
    }

    /// Removes every project that's fully backed up and idle.
    var safeIdleProjects: [Project] { idleProjects.filter { $0.safety?.isSafeToRemove == true } }

    func removeAllSafeIdle() {
        let list = safeIdleProjects
        guard !list.isEmpty else { return }
        let findings = list.map { p in
            Finding(id: "project:" + p.id, ruleID: "projects", title: p.nameWithOwner, subtitle: p.localPath ?? "", category: .projects,
                    risk: .holdsData, paths: [p.localPath ?? ""], size: p.localSize,
                    explanation: Explanation(what: "A project folder.", why: "", ifDeleted: "Download it again from GitHub."),
                    checks: [], actions: [CleanAction(kind: .trash)], blockingApps: [], blockers: [])
        }
        let history = self.history
        busyProjectID = "all"
        let ids = list.map(\.id)
        removingProjectIDs.formUnion(ids)
        Task {
            let results = await Task.detached {
                Cleaner(history: history).run(findings.map { PlannedAction(finding: $0, action: CleanAction(kind: .trash)) })
            }.value
            if let bad = results.first(where: { !$0.succeeded }) { errorMessage = bad.message }
            let done = results.filter(\.succeeded).map { $0.finding.id.replacingOccurrences(of: "project:", with: "") }
            markRemoved(done)
            for r in results where r.succeeded {
                logProject(.remove, r.finding.title, "Freed \(SizeFormat.string(r.freed)). In the Trash; restore from History.")
            }
            removingProjectIDs.subtract(ids)
            historyEntries = history.entries
            disk = DiskInfo.current()
            busyProjectID = nil
            refreshProjects()
        }
    }

    func identity(for account: String) -> GitIdentity? { projectsState.identities[account] }

    func setIdentity(_ identity: GitIdentity, for account: String) {
        projectStore.update { $0.identities[account] = identity }
        projectsState = projectStore.state
    }

    /// Saves from an account's Save button, and records it.
    func saveIdentity(_ identity: GitIdentity, for account: String) {
        setIdentity(identity, for: account)
        logProject(.identity, account, identity.isBlank ? "Cleared the commit identity"
                   : "Commits are now made as \(identity.name) <\(identity.email)>")
    }

    /// Opens GitHub's sign-in in Terminal. The identity can be saved before the account exists.
    func startSignIn(username: String, identity: GitIdentity) {
        let login = username.trimmingCharacters(in: .whitespaces)
        if !login.isEmpty, !identity.isBlank { setIdentity(identity, for: login) }
        logProject(.addAccount, login.isEmpty ? "GitHub" : login, "Started signing in")
        runInTerminal(RuntimeStep(kind: .upgrade, title: "Sign in to GitHub",
                                  detail: "Choose GitHub.com and HTTPS, then sign in through the browser. When you're done, come back and press Refresh.",
                                  commands: ["gh auth login"]))
    }

    func setWorkspaceRoot(_ path: String) {
        projectStore.update { $0.workspaceRoot = path }
        projectsState = projectStore.state
    }

    /// The signed-in account whose token and commit identity a project uses. A
    /// repo owned by an organization (or an account you're not signed in to)
    /// uses the active signed-in account, since that's the login with access.
    func credentialAccount(for p: Project) -> String? {
        if let a = p.account, githubAccounts.contains(where: { $0.login == a }) { return a }
        return githubAccounts.first(where: { $0.isActive })?.login ?? githubAccounts.first?.login
    }

    func download(_ p: Project, strategy: CloneStrategy, to destination: URL, completion: @escaping (String?) -> Void) {
        guard let account = credentialAccount(for: p) else {
            completion("Sign in to GitHub first: run gh auth login in Terminal."); return
        }
        // Never clone into a folder that already has something in it.
        if let existing = try? FileManager.default.contentsOfDirectory(atPath: destination.path), !existing.isEmpty {
            completion("A folder with files already exists at \(FS_abbreviate(destination.path)). If this project is already there, DevSweep may not be allowed to read that folder; check Settings, Permissions. Otherwise choose another place.")
            return
        }
        let identity = projectsState.identities[account]
        busyProjectID = p.id
        Task {
            let error: String? = await Task.detached {
                do {
                    let token = try GitHubClient.token(for: account)
                    try GitHubClient.clone(slug: p.nameWithOwner, into: destination, strategy: strategy, token: token, identity: identity)
                    return nil
                } catch { return error.localizedDescription }
            }.value
            busyProjectID = nil
            if error == nil {
                projectStore.update { s in
                    s.strategies[p.nameWithOwner] = strategy
                    s.lastOpened[p.nameWithOwner] = Date()
                }
                projectsState = projectStore.state
                logProject(.download, p.nameWithOwner, "\(strategy.title) clone · \(SizeFormat.string(FS_size(destination.path))) · \(FS_abbreviate(destination.path))")
                refreshProjects()
            }
            completion(error)
        }
    }

    func publish(folder: URL, name: String, account: String, description: String, isPrivate: Bool, completion: @escaping (String?) -> Void) {
        let identity = projectsState.identities[account]
        busyProjectID = "publish"
        Task {
            let error: String? = await Task.detached {
                do {
                    let token = try GitHubClient.token(for: account)
                    try GitHubClient.publish(folder: folder, owner: account, name: name, description: description,
                                             isPrivate: isPrivate, token: token, identity: identity)
                    return nil
                } catch { return error.localizedDescription }
            }.value
            busyProjectID = nil
            if error == nil {
                logProject(.publish, "\(account)/\(name)", isPrivate ? "Private repository" : "Public repository")
                refreshProjects()
            }
            completion(error)
        }
    }

    /// Adds a repo by URL, for ones outside your own lists (forks, other orgs).
    func addByURL(_ text: String, completion: @escaping (String?) -> Void) {
        guard let slug = GitHubClient.parseSlug(text) else {
            completion("That doesn't look like a GitHub repo. Use owner/name or a github.com URL."); return
        }
        let accounts = githubAccounts
        Task {
            let found: (RemoteRepo?, String?) = await Task.detached {
                var lastError = "Sign in to GitHub first."
                for a in accounts {
                    do {
                        let r = try GitHubClient.repoView(slug: slug, account: a.login, token: try GitHubClient.token(for: a.login))
                        return (r, nil)
                    } catch { lastError = error.localizedDescription }
                }
                return (nil, lastError)
            }.value
            guard let repo = found.0 else { completion("Couldn't find \(slug) with your signed-in accounts. \(found.1 ?? "")"); return }
            projectStore.update { s in
                if !s.known.contains(where: { $0.nameWithOwner.lowercased() == repo.nameWithOwner.lowercased() }) {
                    s.known.append(.init(nameWithOwner: repo.nameWithOwner, account: repo.account, isPrivate: repo.isPrivate, remoteKB: repo.diskUsageKB))
                }
            }
            projectsState = projectStore.state
            logProject(.addRepo, repo.nameWithOwner, "Added by URL")
            projectFilter = .onGitHub
            refreshProjects()
            completion(nil)
        }
    }

    /// Dismisses the first-launch screen and starts the first scan.
    func finishWelcome() {
        AppSettings.welcomeDone = true
        showWelcome = false
        if lastScan == nil { scan() }
        if versions == nil { checkVersions() }
        checkSecurity()
        refreshProjects()
    }

    /// The toolbar's Scan again: everything, read-only.
    func scanEverything() {
        refreshProjects()
        scan()
        checkVersions()
        checkSecurity()
        refreshPorts()
    }

    /// Manual actions: opening an app happens directly; anything else runs
    /// in Terminal, where the user sees it and sudo can ask for a password.
    func runManualAction(for f: Finding) {
        guard let a = f.defaultAction, let commands = a.command else { return }
        if commands.allSatisfy({ $0.hasPrefix("open ") }) {
            for c in commands { Shell.run(["/bin/sh", "-c", c]) }
        } else {
            runInTerminal(RuntimeStep(kind: .remove, title: f.title, detail: a.displayDetail, commands: commands))
        }
    }

    // MARK: - Cleaning

    func clean() {
        let plan = self.plan
        guard !plan.isEmpty, !isCleaning else { return }
        isCleaning = true
        outcomes = nil
        let history = self.history
        let report: @Sendable (String) -> Void = { [self] title in
            Task { @MainActor in self.cleanStatus = title }
        }
        Task {
            let results = await Task.detached {
                Cleaner(history: history).run(plan, progress: report)
            }.value
            outcomes = results
            let done = Set(results.filter(\.succeeded).map(\.finding.id))
            findings.removeAll { done.contains($0.id) }
            checked.subtract(done)
            if let i = inspectedID, done.contains(i) { inspectedID = nil }
            historyEntries = history.entries
            disk = DiskInfo.current()
            isCleaning = false
        }
    }

    func restore(_ entry: HistoryEntry) {
        do {
            try history.restore(entry.id)
        } catch {
            errorMessage = error.localizedDescription
        }
        historyEntries = history.entries
        disk = DiskInfo.current()
    }

    // MARK: - Ignoring

    func ignore(_ f: Finding) {
        ignores.ignore(f.id)
        ignoredIDs = ignores.ids
        if let i = findings.firstIndex(where: { $0.id == f.id }) {
            hiddenFindings[f.id] = (f, i)
            findings.remove(at: i)
        }
        justIgnored = f
        broughtBack = nil
        checked.remove(f.id)
        if inspectedID == f.id { inspectedID = nil }
    }

    func unignore(_ id: String) {
        ignores.unignore(id)
        ignoredIDs = ignores.ids
        if justIgnored?.id == id { justIgnored = nil }
        let title = IgnoredItem(id: id, rules: rulesForNames).title
        broughtBack = nil
        if let hidden = hiddenFindings.removeValue(forKey: id) {
            broughtBack = "\(hidden.finding.title) is back in Clean up."
            findings.insert(hidden.finding, at: min(hidden.index, findings.count))
        } else if hasScanned, !id.hasPrefix("security:"), !id.hasPrefix(MacSecurityCheck.idPrefix), !useSampleData {
            // Ignored before this scan, so its size isn't known: look again.
            broughtBack = "Scanning again. \(title) will be in Clean up if it's still there."
            if isScanning { rescanQueued = true } else { scan() }
        }
    }

    var ignoredItems: [IgnoredItem] {
        ignoredIDs.map { IgnoredItem(id: $0, rules: rulesForNames) }
            .sorted { $0.title.localizedStandardCompare($1.title) == .orderedAscending }
    }

    // MARK: - Apps that block cleaning

    /// Asks an app to quit, matching its display name or its bundle name
    /// (VS Code is shown as "Code" but lives in "Visual Studio Code.app").
    /// Names that aren't apps, like a Gradle daemon, are stopped as processes.
    /// Then it re-checks, so the warning goes away once the app has quit.
    func quit(_ name: String) {
        let apps = NSWorkspace.shared.runningApplications.filter {
            $0.localizedName == name || $0.bundleURL?.deletingPathExtension().lastPathComponent == name
        }
        if apps.isEmpty {
            Shell.run(["pkill", "-f", name], timeout: 10)
        } else {
            apps.forEach { $0.terminate() }
        }
        Task {
            try? await Task.sleep(for: .seconds(2))
            if ScanContext(home: FileManager.default.homeDirectoryForCurrentUser).running([name]).isEmpty {
                scan()
            } else {
                errorMessage = "\(name) didn't quit. It may be asking you to save something. Quit it yourself, then scan again."
            }
        }
    }

    func reveal(_ path: String) {
        NSWorkspace.shared.activateFileViewerSelecting([URL(fileURLWithPath: path)])
    }
}

func shellQuote(_ s: String) -> String { "'" + s.replacingOccurrences(of: "'", with: "'\\''") + "'" }

func FS_uniqueDirectories(_ paths: [String], home: URL) -> [URL] {
    var seen = Set<String>()
    var out: [URL] = []
    for p in paths {
        let url = p.hasPrefix("~/") ? home.appendingPathComponent(String(p.dropFirst(2))) : URL(fileURLWithPath: p)
        var isDir: ObjCBool = false
        guard FileManager.default.fileExists(atPath: url.path, isDirectory: &isDir), isDir.boolValue else { continue }
        let key = (try? url.resourceValues(forKeys: [.canonicalPathKey]))?.canonicalPath ?? url.path
        if seen.insert(key.lowercased()).inserted { out.append(url) }
    }
    return out
}

func FS_size(_ path: String) -> Int64 {
    let values = try? URL(fileURLWithPath: path).resourceValues(forKeys: [.totalFileAllocatedSizeKey])
    return Int64(values?.totalFileAllocatedSize ?? 0)
}

enum FullDiskAccess {
    /// The TCC database can only be opened with Full Disk Access.
    static var isGranted: Bool {
        let path = NSHomeDirectory() + "/Library/Application Support/com.apple.TCC/TCC.db"
        guard let handle = FileHandle(forReadingAtPath: path) else { return false }
        try? handle.close()
        return true
    }

    static func openSettings() {
        if let url = URL(string: "x-apple.systempreferences:com.apple.preference.security?Privacy_AllFiles") {
            NSWorkspace.shared.open(url)
        }
    }
}
