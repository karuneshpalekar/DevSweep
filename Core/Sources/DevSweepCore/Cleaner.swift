import Foundation

public struct PlannedAction: Sendable {
    public let finding: Finding
    public let action: CleanAction

    public init(finding: Finding, action: CleanAction) {
        self.finding = finding
        self.action = action
    }
}

public struct ActionOutcome: Sendable, Identifiable {
    public var id: String { finding.id }
    public let finding: Finding
    public let action: CleanAction
    public let succeeded: Bool
    public let message: String
    public let freed: Int64
}

/// Carries out a reviewed plan and records every change in History.
public final class Cleaner {
    let history: HistoryStore
    let home: URL
    let fm = FileManager.default
    /// Programs with files open inside a folder, asked right before removing
    /// it. Nil means lsof couldn't tell in time. Replaceable in tests.
    var openFileUsers: (URL) -> [String]? = { OpenFiles.users(of: $0, timeout: 10) }

    public init(history: HistoryStore, home: URL = FileManager.default.homeDirectoryForCurrentUser) {
        self.history = history
        self.home = home
    }

    public func run(_ plan: [PlannedAction], context: ScanContext? = nil,
                    progress: ((String) -> Void)? = nil) -> [ActionOutcome] {
        let ctx = context ?? ScanContext(home: home)
        return plan.map { item in
            progress?(item.finding.title)
            let (outcome, moved) = perform(item, context: ctx)
            if outcome.succeeded || !moved.isEmpty { recordHistory(item, outcome, moved) }
            return outcome
        }
    }

    private func perform(_ item: PlannedAction, context: ScanContext) -> (ActionOutcome, [MovedItem]) {
        let f = item.finding
        func result(_ ok: Bool, _ message: String, freed: Int64 = 0, _ moved: [MovedItem] = []) -> (ActionOutcome, [MovedItem]) {
            (ActionOutcome(finding: f, action: item.action, succeeded: ok, message: message, freed: freed), moved)
        }

        // Re-check blockers now; the user may have reopened the app.
        let blocking = context.running(f.blockers)
        if !blocking.isEmpty { return result(false, "Quit \(ListFormat.join(blocking)) first.") }

        switch item.action.kind {
        case .manual:
            return result(false, "Run the commands yourself; DevSweep didn't change anything.")

        case .command:
            guard let cmd = item.action.command, !cmd.isEmpty else { return result(false, "No command to run.") }
            let res = Shell.run(cmd, timeout: 600)
            guard res.ok else {
                let err = res.stderr.trimmingCharacters(in: .whitespacesAndNewlines)
                return result(false, err.isEmpty ? "\(cmd.joined(separator: " ")) failed (exit \(res.status))." : err)
            }
            return result(true, "Ran \(cmd.joined(separator: " "))", freed: f.size)

        case .delete, .trash:
            var moved: [MovedItem] = []
            var errors: [String] = []
            var freed: Int64 = 0
            // Measured again now: what's removed must be about what was reviewed.
            // Per piece when Review had pieces, otherwise the item as a whole. A
            // size that was only "at least" when scanned can't be compared.
            let sizes = Dictionary(f.paths.map { ($0, FS.allocatedSize(URL(fileURLWithPath: $0))) }, uniquingKeysWith: { a, _ in a })
            let partSizes = Dictionary((f.parts ?? []).map { ($0.path, $0.size) }, uniquingKeysWith: { a, _ in a })
            let total = sizes.values.reduce(0, +)
            let checkSize = f.sizeIsLowerBound != true
            for path in f.paths {
                let url = URL(fileURLWithPath: path)
                do {
                    var scanned: Int64?, now: Int64?
                    if checkSize, let part = partSizes[path] { scanned = part; now = sizes[path] }
                    else if checkSize, partSizes.isEmpty { scanned = f.size; now = total }
                    guard try Safety.recheck(url, home: home, scannedBytes: scanned, currentBytes: now) else { continue }
                    if context.isExcluded(url.path) { throw SafetyError.excluded(url.path) }
                    if let users = openFileUsers(url), !users.isEmpty { throw SafetyError.inUse(url.path, users) }
                    let size = sizes[path] ?? FS.allocatedSize(url)
                    stopLaunchAgentIfNeeded(url)
                    let trashed = try remove(url, toTrash: item.action.kind == .trash)
                    moved.append(MovedItem(original: path, trashed: trashed?.path))
                    freed += size
                } catch {
                    errors.append("\(FS.abbreviate(path, home: home)): \(error.localizedDescription)")
                }
            }
            if errors.isEmpty {
                return result(true, item.action.kind == .trash ? (Platform.current == .windows ? "Moved to the Recycle Bin" : "Moved to Trash") : "Deleted",
                              freed: freed, moved)
            }
            return result(false, errors.joined(separator: "\n"), freed: freed, moved)
        }
    }

    /// Moves `url` to the Trash (returning where it landed) or deletes it.
    /// On Windows the item is first renamed: Windows refuses that while a
    /// program has a file in it open, so nothing is touched then. If the
    /// removal itself fails, the item goes back under its own name.
    private func remove(_ url: URL, toTrash: Bool) throws -> URL? {
        #if os(Windows)
        let staged = try RecycleBin.stageForRemoval(url)
        do {
            if toTrash { return try RecycleBin.move(staged) }
            try fm.removeItem(at: staged)
            return nil
        } catch {
            if FS.exists(staged) { try? fm.moveItem(at: staged, to: url) }
            throw error
        }
        #else
        if toTrash {
            #if os(macOS)
            var landed: NSURL?
            try fm.trashItem(at: url, resultingItemURL: &landed)
            return landed as URL?
            #else
            // Linux builds are only for developing the core: a plain ~/.Trash.
            let trash = home.appendingPathComponent(".Trash")
            try fm.createDirectory(at: trash, withIntermediateDirectories: true)
            let landed = trash.appendingPathComponent("\(url.lastPathComponent) \(UUID().uuidString.prefix(6))")
            try fm.moveItem(at: url, to: landed)
            return landed
            #endif
        }
        try fm.removeItem(at: url)
        return nil
        #endif
    }

    private func stopLaunchAgentIfNeeded(_ url: URL) {
        guard url.pathExtension == "plist",
              url.deletingLastPathComponent().path == home.appendingPathComponent("Library/LaunchAgents").path else { return }
        #if os(macOS)
        Shell.run(["launchctl", "bootout", "gui/\(getuid())", url.path], timeout: 15)
        #endif
    }

    private func recordHistory(_ item: PlannedAction, _ outcome: ActionOutcome, _ moved: [MovedItem]) {
        history.append(HistoryEntry(
            id: UUID(), date: Date(), title: item.finding.title, findingID: item.finding.id,
            ruleID: item.finding.ruleID, actionKind: item.action.kind, actionLabel: item.action.displayLabel,
            size: outcome.freed, items: moved,
            command: item.action.kind == .command ? item.action.command : nil,
            note: item.finding.explanation.undo, restoredAt: nil
        ))
    }
}
