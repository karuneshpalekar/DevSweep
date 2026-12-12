import Foundation

extension Detectors {
    // MARK: - Editor workspace storage

    /// VS Code and the editors built on it (Cursor, Windsurf, Antigravity...)
    /// keep a folder per project under User/workspaceStorage: its index,
    /// extension data and AI chat history. They stay after the project is
    /// deleted or moved.
    ///
    /// With `staleDays` unset, one item for projects whose folder no longer
    /// exists. With `staleDays`, one item for projects that still exist but
    /// weren't opened in that many days, unticked by default in Review.
    static func workspaceStorage(_ rule: Rule, _ ctx: ScanContext) -> [Candidate] {
        let spec = rule.detector
        guard ctx.anyInstalled(spec.requireApps ?? []) else { return [] }
        var entries: [ProjectData] = []
        for root in FS.uniqueDirectories(spec.paths ?? [], home: ctx.home) {
            for dir in FS.children(root) where FS.isDirectory(dir) {
                guard let project = workspaceProject(dir) else { continue }
                entries.append(ProjectData(name: projectName(project), folders: [project], lastUsed: lastOpened(dir), paths: [dir]))
            }
        }
        return projectDataCandidates(entries, app: spec.browser ?? "the editor", staleDays: spec.staleDays, ctx: ctx)
    }

    /// What an app keeps about one project: the project's folders, when the
    /// app last used it, and the files that hold its data.
    struct ProjectData {
        var name: String
        var folders: [URL]
        var lastUsed: Date?
        var paths: [URL]
        var detail: String? = nil
    }

    /// One item with a choosable piece per project. With `staleDays` unset,
    /// projects whose folders are all gone (ticked). With `staleDays`,
    /// projects still here but unused that long (unticked).
    static func projectDataCandidates(_ entries: [ProjectData], app: String, staleDays: Int?, ctx: ScanContext,
                                      used: String = "last opened", noun: String = "data",
                                      idleTitle: String = "projects not opened lately") -> [Candidate] {
        let machine = ctx.platform == .windows ? "PC" : "Mac"
        let idleCutoff = staleDays.map { Date().addingTimeInterval(-Double($0) * 86_400) }
        var dirs: [URL] = [], extras: [[URL]] = []
        var parts: [(title: String, subtitle: String)] = []
        for e in entries {
            guard let first = e.paths.first, !e.folders.isEmpty else { continue }
            let exists = e.folders.contains { FileManager.default.fileExists(atPath: $0.path) }
            let ago = e.lastUsed.map { Fmt.relative($0) } ?? "a while ago"
            let shown = FS.abbreviate(e.folders[0].path, home: ctx.home)
            let detail = e.detail.map { " · \($0)" } ?? ""
            if let idleCutoff {
                guard exists, let used0 = e.lastUsed, used0 < idleCutoff else { continue }
                parts.append((e.name, "\(shown)\(detail) · \(used) \(ago)"))
            } else {
                guard !exists else { continue }
                parts.append((e.name, "\(shown) · no longer on this \(machine)\(detail) · \(used) \(ago)"))
            }
            dirs.append(first); extras.append(Array(e.paths.dropFirst()))
        }
        guard !dirs.isEmpty else { return [] }
        let n = dirs.count
        let stale = idleCutoff != nil
        var checks: [Check] = stale
            ? [.passed("Each project still exists; only \(app)'s data about it is removed"),
               .warning("This includes \(app)'s AI chat history for these projects"),
               .passed("Nothing is selected until you tick it in Review")]
            : [.passed("Each project's folder is gone from this Mac"),
               .passed("Only \(app)'s data about these projects is removed")]
        checks.append(.passed("Each project can be left out in Review"))
        return [Candidate(
            key: stale ? "idle" : "missing", paths: dirs,
            title: stale ? "\(app) \(noun) for \(idleTitle)" : "\(app) \(noun) for deleted projects",
            subtitle: "\(n) project\(n == 1 ? "" : "s") · choose which in Review",
            facts: ["app": app, "count": String(n), "days": staleDays.map(String.init) ?? ""],
            checks: checks,
            parts: parts, partKind: "projects", partsSelected: !stale,
            partExtras: extras.contains { !$0.isEmpty } ? extras : nil
        )]
    }

    /// A folder's name; a .code-workspace file without its extension; the
    /// editor's own untitled workspaces as "Untitled workspace".
    static func projectName(_ project: URL) -> String {
        if project.lastPathComponent == "workspace.json" { return "Untitled workspace" }
        if project.pathExtension == "code-workspace" { return project.deletingPathExtension().lastPathComponent }
        return project.lastPathComponent
    }

    /// The local folder a workspace-storage entry belongs to, from its
    /// workspace.json ("folder" or "workspace", a file:// URI). Remote
    /// workspaces (SSH, containers) return nil and are never touched.
    static func workspaceProject(_ dir: URL) -> URL? {
        guard let data = try? Data(contentsOf: dir.appendingPathComponent("workspace.json")),
              let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
              let uri = (json["folder"] as? String) ?? (json["workspace"] as? String),
              let url = URL(string: uri), url.isFileURL else { return nil }
        return url
    }

    /// When the editor last wrote this project's state, which it does while
    /// the project is open.
    static func lastOpened(_ dir: URL) -> Date? {
        let candidates = ["state.vscdb", "state.vscdb.backup", "workspace.json"].map { dir.appendingPathComponent($0) }
        return (candidates.compactMap { FS.modificationDate($0) } + [FS.modificationDate(dir)].compactMap { $0 }).max()
    }
}
