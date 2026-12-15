#if canImport(AppKit)
import AppKit
#endif
import Foundation

/// What a detector found, before sizing and templating.
struct Candidate: Sendable {
    var key: String
    var paths: [URL]
    var title: String? = nil
    var subtitle: String? = nil
    var size: Int64? = nil
    var facts: [String: String] = [:]
    var checks: [Check] = []
    var actions: [CleanAction]? = nil
    var risk: Risk? = nil
    /// Choosable pieces, one per path in the same order (title, subtitle).
    var parts: [(title: String, subtitle: String)]? = nil
    /// What the pieces are called, plural ("profiles").
    var partKind: String? = nil
    /// Whether Review starts with every piece ticked.
    var partsSelected: Bool = true
    /// More paths for each piece, cleaned and measured with it (same order as paths).
    var partExtras: [[URL]]? = nil

    /// Keeps only the paths that pass, with their matching parts.
    mutating func keepPaths(_ keep: (URL) -> Bool) {
        let mask = paths.map(keep)
        if let p = parts, p.count == paths.count { parts = zip(p, mask).filter(\.1).map(\.0) }
        if let e = partExtras, e.count == paths.count { partExtras = zip(e, mask).filter(\.1).map(\.0) }
        paths = zip(paths, mask).filter(\.1).map(\.0)
    }
}

/// Facts about the machine that several detectors need, gathered once.
public final class ScanContext: @unchecked Sendable {
    public let home: URL
    let arch: String
    let installedBundleIDs: Set<String>
    let runningAppNames: Set<String>
    /// File names of running apps' bundles, e.g. "visual studio code" for an
    /// app whose display name is just "Code".
    let runningBundleNames: Set<String>
    let processArgs: [String]
    /// Project folders chosen in Settings; nil means the rule's defaults.
    let projectRoots: [String]?
    /// Full paths of folders DevSweep never scans (Settings).
    public let excludedFolders: [String]
    /// The system being scanned. Tests set it to run Windows rules anywhere.
    public let platform: Platform

    /// `excludedFolders` nil reads the list saved in Settings.
    public init(home: URL = FileManager.default.homeDirectoryForCurrentUser, projectRoots: [String]? = nil,
                excludedFolders: [String]? = nil, platform: Platform = .current) {
        self.home = home
        self.projectRoots = projectRoots
        self.platform = platform
        self.excludedFolders = (excludedFolders?.map { FS.expand($0, home: home).standardizedFileURL.path })
            ?? ExcludedFolders(home: home).paths
        #if arch(arm64)
        arch = "arm64"
        #else
        arch = "x86_64"
        #endif
        #if canImport(AppKit)
        let running = NSWorkspace.shared.runningApplications
        runningAppNames = Set(running.compactMap { $0.localizedName?.lowercased() })
        runningBundleNames = Set(running.compactMap { $0.bundleURL?.deletingPathExtension().lastPathComponent.lowercased() })
        installedBundleIDs = Self.findInstalledApps(home: home)
            .union(running.compactMap { $0.bundleIdentifier?.lowercased() })
        processArgs = Shell.run(["ps", "-axo", "args="], timeout: 10).stdout
            .split(separator: "\n").map(String.init)
        #else
        // No app bundles here: a program counts as running by its process name
        // ("Code" for Code.exe), and nothing is looked up by bundle ID.
        let processes = Processes.snapshot()
        runningAppNames = processes.names
        runningBundleNames = []
        installedBundleIDs = []
        processArgs = processes.commandLines
        #endif
    }

    /// Whether any of a rule's `requireApps` is installed. On macOS they are app
    /// bundles ("Cursor.app") looked for in /Applications and ~/Applications.
    /// Windows has no bundles, so there they are install locations, as paths or
    /// globs ("~/AppData/Local/Programs/cursor").
    func anyInstalled(_ apps: [String]) -> Bool {
        switch platform {
        case .windows:
            return apps.contains { !FS.glob($0, home: home, ignoreCase: true).isEmpty }
        case .macOS:
            let dirs = [URL(fileURLWithPath: "/Applications"), home.appendingPathComponent("Applications")]
            return apps.contains { app in dirs.contains { FileManager.default.fileExists(atPath: $0.appendingPathComponent(app).path) } }
        }
    }

    /// Whether `path` is in a folder DevSweep never scans.
    public func isExcluded(_ path: String) -> Bool {
        ExcludedFolders.contains(path, in: excludedFolders)
    }

    /// Running apps or processes matching the given blocker names.
    public func running(_ blockers: [String]) -> [String] {
        blockers.filter {
            Self.isRunning($0, appNames: runningAppNames, bundleNames: runningBundleNames, processArgs: processArgs)
        }
    }

    /// An app counts as running when its display name or bundle name matches.
    /// Command lines are only searched for process-style names with no spaces
    /// ("GradleDaemon"): a short word like "Code" would match any path with
    /// a Code folder in it.
    static func isRunning(_ blocker: String, appNames: Set<String>, bundleNames: Set<String>,
                          processArgs: [String]) -> Bool {
        let b = blocker.lowercased()
        if appNames.contains(b) || bundleNames.contains(b) { return true }
        guard !blocker.contains(" "), blocker.count >= 8 else { return false }
        return processArgs.contains { $0.contains(blocker) }
    }

    func isInstalled(_ bundleID: String) -> Bool {
        let id = bundleID.lowercased()
        if installedBundleIDs.contains(id) { return true }
        for installed in installedBundleIDs {
            if id.hasPrefix(installed + ".") || installed.hasPrefix(id + ".") { return true }
        }
        #if canImport(AppKit)
        return NSWorkspace.shared.urlForApplication(withBundleIdentifier: bundleID) != nil
        #else
        return false
        #endif
    }

    private static func findInstalledApps(home: URL) -> Set<String> {
        let roots = ["/Applications", "/System/Applications", "/System/Library/CoreServices",
                     home.appendingPathComponent("Applications").path]
        var ids = Set<String>()
        func visit(_ dir: URL, depth: Int) {
            for child in FS.children(dir) {
                if child.pathExtension == "app" {
                    if let id = Bundle(url: child)?.bundleIdentifier { ids.insert(id.lowercased()) }
                } else if depth < 3, FS.isDirectory(child) {
                    visit(child, depth: depth + 1)
                }
            }
        }
        for root in roots { visit(URL(fileURLWithPath: root), depth: 0) }
        return ids
    }
}

public final class Scanner {
    public let rules: [Rule]
    public let context: ScanContext
    /// A check that runs longer than this is skipped, so one slow folder
    /// can't hold up the whole scan.
    public var checkTimeout: Double = 90
    /// Same for measuring one item's size.
    public var measureTimeout: Double = 60
    /// The detection step, replaceable in tests.
    var detect: @Sendable (Rule, ScanContext) -> [Candidate] = { Detectors.run($0, $1) }
    /// The measuring step for an item, replaceable in tests.
    var measure: @Sendable ([URL], Date) -> (bytes: Int64, files: Int, complete: Bool) = { FS.measure($0, until: $1) }
    /// What programs have open, replaceable in tests. Nil when it can't be told.
    var openFiles: @Sendable () -> OpenFiles? = { OpenFiles.snapshot(timeout: 15) }

    public init(rules: [Rule], context: ScanContext = ScanContext()) {
        self.rules = rules
        self.context = context
    }

    /// Whether `url` or a folder above it was already claimed by an earlier
    /// rule, so a log folder inside an old IDE version isn't counted twice.
    static func isClaimed(_ url: URL, _ claimed: Set<String>) -> Bool {
        var path = url.path
        while !path.isEmpty && path != "/" {
            if claimed.contains(path) { return true }
            guard let slash = path.lastIndex(of: "/") else { break }
            path = String(path[..<slash])
        }
        return false
    }

    /// Folders the checks look in that macOS protects, plus the project folders.
    static func watchedFolders(_ ctx: ScanContext) -> [String] {
        // Only project folders that exist; the defaults are guesses at common names.
        let projects = (ctx.projectRoots ?? RuleLoader.defaultProjectRoots).filter { FS.folderState(FS.expand($0, home: ctx.home)) != .missing }
        return FolderState.dedupe(["~/Downloads", "~/Desktop", "~/Documents", "~/Movies", "~/Library/Containers"] + projects, home: ctx.home)
    }

    public func scan(ignored: Set<String> = [], progress: (@Sendable (ScanProgress) -> Void)? = nil) async -> ScanResult {
        let ctx = context
        let started = Date()
        let active = rules.filter { ($0.arch == nil || $0.arch == ctx.arch) && $0.applies(to: ctx.platform) }
        let detect = self.detect, checkTimeout = self.checkTimeout, measureTimeout = self.measureTimeout
        let measurePaths = self.measure
        let openFiles = self.openFiles

        // 1. Detect, all rules in parallel, each with a time limit.
        final class Tracker: @unchecked Sendable {
            let lock = NSLock()
            var running: [(Int, String, Date)] = []
            var done = 0
            func start(_ i: Int, _ title: String) { lock.lock(); running.append((i, title, Date())); lock.unlock() }
            func finish(_ i: Int) { lock.lock(); running.removeAll { $0.0 == i }; done += 1; lock.unlock() }
            func snapshot(total: Int) -> ScanProgress {
                lock.lock(); defer { lock.unlock() }
                let r = running.sorted { $0.2 < $1.2 }
                return ScanProgress(phase: .checking, done: done, total: total, running: r.map(\.1), oldestStart: r.first?.2)
            }
        }
        let tracker = Tracker()
        var detected = [[Candidate]](repeating: [], count: active.count)
        var checks = [ScanReport.Check?](repeating: nil, count: active.count)
        progress?(ScanProgress(phase: .checking, done: 0, total: active.count))
        await withTaskGroup(of: (Int, [Candidate]?, Double).self) { group in
            for (i, rule) in active.enumerated() {
                group.addTask {
                    tracker.start(i, rule.displayTitle)
                    progress?(tracker.snapshot(total: active.count))
                    let t0 = Date()
                    let found = await Deadline.run(seconds: checkTimeout) { detect(rule, ctx) }
                    tracker.finish(i)
                    progress?(tracker.snapshot(total: active.count))
                    return (i, found, Date().timeIntervalSince(t0))
                }
            }
            for await (i, found, secs) in group {
                detected[i] = found ?? []
                let r = active[i]
                checks[i] = ScanReport.Check(id: r.id, title: r.displayTitle, category: r.category.title, seconds: secs,
                                             found: 0, outcome: found == nil ? .timedOut : .nothingFound)
            }
        }

        // 2. A path belongs to the first rule that claims it, so an item is
        //    never listed (or counted) twice. Folders the user excluded are
        //    dropped here, whichever rule found them.
        var claimed = Set<String>()
        var work: [(Int, Rule, Candidate)] = []
        for (i, rule) in active.enumerated() {
            for var c in detected[i] {
                let hadPaths = !c.paths.isEmpty
                c.keepPaths { !Self.isClaimed($0, claimed) && !ctx.isExcluded($0.path) }
                if hadPaths && c.paths.isEmpty { continue }
                c.paths.forEach { claimed.insert($0.path) }
                work.append((i, rule, c))
            }
        }

        // 2b. Leave out what a running program has open right now: removing a
        //     file under it can crash it or lose its work. One lsof call covers
        //     every item; when lsof can't answer in time nothing is left out,
        //     and the cleaner asks again, folder by folder, before removing.
        if work.contains(where: { !$0.2.paths.isEmpty }),
           let open = await Deadline.run(seconds: 20, { openFiles() }) ?? nil {
            for k in work.indices where !work[k].2.paths.isEmpty {
                var c = work[k].2
                let busy = c.paths.map { ($0, open.users(of: $0.path)) }.filter { !$0.1.isEmpty }
                guard !busy.isEmpty else { continue }
                if busy.count == c.paths.count {
                    // Nothing left to offer; keep the item so the reason shows. The
                    // cleaner refuses it while the files are still open. These are
                    // process names from lsof ("node"), not apps, so they aren't
                    // offered as Quit buttons.
                    let apps = Array(Set(busy.flatMap(\.1))).sorted()
                    c.checks.append(.warning("\(ListFormat.join(apps)) has files open in it, so DevSweep skips it until \(apps.count == 1 ? "that program quits" : "they quit")."))
                } else {
                    let busyPaths = Set(busy.map { $0.0.path })
                    c.keepPaths { !busyPaths.contains($0.path) }
                    for (url, apps) in busy {
                        c.checks.append(.warning("Left out \(FS.abbreviate(url.path, home: ctx.home)): \(ListFormat.join(apps)) has files open in it."))
                    }
                }
                work[k].2 = c
            }
        }

        // 3. Size everything in parallel. An item that takes longer than the
        //    limit keeps the size counted so far, marked "at least".
        let measureStart = Date()
        final class Measuring: @unchecked Sendable {
            let lock = NSLock(); var done = 0; var running: [(Int, String, Date)] = []
            func start(_ i: Int, _ t: String) { lock.lock(); running.append((i, t, Date())); lock.unlock() }
            func finish(_ i: Int) -> (Int, [String], Date?) {
                lock.lock(); defer { lock.unlock() }
                running.removeAll { $0.0 == i }; done += 1
                let r = running.sorted { $0.2 < $1.2 }
                return (done, r.map(\.1), r.first?.2)
            }
            func snapshot() -> (Int, [String], Date?) {
                lock.lock(); defer { lock.unlock() }
                let r = running.sorted { $0.2 < $1.2 }
                return (done, r.map(\.1), r.first?.2)
            }
        }
        let meter = Measuring()
        progress?(ScanProgress(phase: .measuring, done: 0, total: work.count, oldestStart: measureStart))
        struct Measured: Sendable { var bytes: Int64; var files: Int; var complete: Bool; var seconds: Double; var perPath: [Int64] = [] }
        var measured = [Measured](repeating: Measured(bytes: 0, files: 0, complete: true, seconds: 0), count: work.count)
        let items = work
        await withTaskGroup(of: (Int, Measured).self) { group in
            for (i, item) in items.enumerated() {
                group.addTask {
                    let t0 = Date()
                    if let s = item.2.size {
                        // Already known; still counts towards "Measuring sizes · N of M".
                        let after = meter.finish(i)
                        progress?(ScanProgress(phase: .measuring, done: after.0, total: items.count, running: after.1, oldestStart: after.2))
                        return (i, Measured(bytes: s, files: 0, complete: true, seconds: 0))
                    }
                    meter.start(i, item.2.title ?? item.1.displayTitle)
                    let snap = meter.snapshot()
                    progress?(ScanProgress(phase: .measuring, done: snap.0, total: items.count, running: snap.1, oldestStart: snap.2))
                    let deadline = t0.addingTimeInterval(measureTimeout)
                    let hasParts = item.2.parts != nil
                    // Measuring stops itself at the deadline between files, but a single
                    // file read can hang (macOS waiting on a permission prompt), so give
                    // up waiting a little after the deadline too.
                    typealias Sized = (bytes: Int64, files: Int, complete: Bool, perPath: [Int64])
                    let grace = max(0.5, min(10, measureTimeout / 4))
                    let r: Sized = await Deadline.run(seconds: measureTimeout + grace) { () -> Sized in
                        guard hasParts else { let m = measurePaths(item.2.paths, deadline); return (m.bytes, m.files, m.complete, []) }
                        // Each part needs its own size for the Review checkboxes.
                        let groups = item.2.paths.enumerated().map { i, url in
                            [url] + ((item.2.partExtras?.indices.contains(i) ?? false) ? item.2.partExtras![i] : [])
                        }
                        let m = FS.measureEach(groups.flatMap { $0 }, until: deadline)
                        var sizes: [Int64] = [], k = 0
                        for g in groups where k + g.count <= m.sizes.count {
                            sizes.append(m.sizes[k..<(k + g.count)].reduce(0, +)); k += g.count
                        }
                        return (m.sizes.reduce(0, +), m.files, m.complete, sizes)
                    } ?? (0, 0, false, [])
                    let after = meter.finish(i)
                    progress?(ScanProgress(phase: .measuring, done: after.0, total: items.count, running: after.1, oldestStart: after.2))
                    return (i, Measured(bytes: r.bytes, files: r.files, complete: r.complete, seconds: Date().timeIntervalSince(t0), perPath: r.perPath))
                }
            }
            for await (i, m) in group { measured[i] = m }
        }
        for (i, item) in work.enumerated() { checks[item.0]?.measureSeconds += measured[i].seconds }

        // 4. Build findings.
        var findings: [Finding] = []
        var unmeasured = 0
        for (i, (ruleIndex, rule, c0)) in work.enumerated() {
            var c = c0
            let size = measured[i].bytes
            if !measured[i].complete {
                unmeasured += 1
                c.checks.append(.warning("At least this size. Measuring stopped after \(Int(measureTimeout)) s with \(Fmt.count(measured[i].files)) files counted, so the real size is larger."))
            }
            let minBytes = Int64(rule.minSizeMB ?? 1) * 1_000_000
            if size < minBytes { continue }
            let id = "\(rule.id):\(c.key)"
            if ignored.contains(id) { continue }
            var finding = makeFinding(rule: rule, candidate: c, size: size, id: id)
            if !measured[i].complete { finding.sizeIsLowerBound = true }
            if let parts = c.parts, parts.count == c.paths.count, measured[i].perPath.count == c.paths.count {
                finding.parts = c.paths.indices.map { j in
                    let extras = (c.partExtras?.indices.contains(j) ?? false) ? c.partExtras![j].map(\.path) : []
                    return FindingPart(path: c.paths[j].path, title: parts[j].title, subtitle: parts[j].subtitle, size: measured[i].perPath[j],
                                       kind: c.partKind ?? "parts", selectedByDefault: c.partsSelected, also: extras)
                }.sorted { $0.size > $1.size }
                finding.paths = finding.parts?.flatMap(\.allPaths) ?? finding.paths
            } else if let extras = c.partExtras {
                // Couldn't size each piece: still clean everything that belongs to them.
                finding.paths += extras.flatMap { $0 }.map(\.path)
            }
            findings.append(finding)
            if checks[ruleIndex]?.outcome != .timedOut {
                checks[ruleIndex]?.found += 1
                checks[ruleIndex]?.outcome = .found
            }
        }
        findings.sort { ($0.risk, -$0.size) < ($1.risk, -$1.size) }

        // Looking into a protected folder can wait on a macOS permission prompt,
        // so every lookup here has a short limit; one still waiting counts as blocked.
        let fixed = ["~/Downloads", "~/Desktop", "~/Documents", "~/Movies", "~/Library/Containers"]
        let watched = await Deadline.run(seconds: 3) { Self.watchedFolders(ctx) } ?? fixed
        var folders: [ScanReport.Folder] = []
        for p in watched {
            let state = await Deadline.run(seconds: 3) { FS.folderState(FS.expand(p, home: ctx.home)) } ?? .denied
            folders.append(ScanReport.Folder(path: p, state: state))
        }
        let report = ScanReport(date: Date(), totalSeconds: Date().timeIntervalSince(started),
                                measuringSeconds: Date().timeIntervalSince(measureStart),
                                checks: checks.compactMap { $0 }, unmeasured: unmeasured,
                                folders: Array(Set(folders)).sorted { $0.path < $1.path }, checkTimeout: checkTimeout)
        return ScanResult(findings: findings, errors: [], date: Date(), disk: DiskInfo.current(for: ctx.home), report: report)
    }

    private func makeFinding(rule: Rule, candidate c: Candidate, size: Int64, id: String) -> Finding {
        let paths = c.paths.map { $0.path }
        var facts = c.facts
        facts["size"] = SizeFormat.string(size)
        facts["count"] = String(paths.count)
        if let first = paths.first { facts["path"] = FS.abbreviate(first, home: context.home) }

        let blockers = rule.blockers ?? []
        let blocking = context.running(blockers)
        var checks = c.checks
        if !blocking.isEmpty {
            checks.append(.warning("\(ListFormat.join(blocking)) is running. It has to quit first."))
        } else if !blockers.isEmpty {
            checks.append(.passed("\(ListFormat.join(blockers)) is not running"))
        }

        let title = c.title ?? Template.render(rule.title, facts)
        facts["title"] = title
        var subtitle = c.subtitle ?? ""
        if subtitle.isEmpty, let first = facts["path"] {
            subtitle = paths.count > 1 ? "\(first) and \(paths.count - 1) more" : first
        }
        let actions = (c.actions ?? rule.actions).map { a -> CleanAction in
            var a = a
            a.command = a.command?.map { Template.render($0, facts) }
            a.detail = a.detail.map { Template.render($0, facts) }
            return a
        }

        return Finding(
            id: id, ruleID: rule.id, title: title, subtitle: subtitle,
            category: rule.category, risk: c.risk ?? rule.risk,
            paths: paths, size: size,
            explanation: rule.explain.rendered(with: facts),
            checks: checks, actions: actions,
            blockingApps: blocking, blockers: blockers
        )
    }
}
