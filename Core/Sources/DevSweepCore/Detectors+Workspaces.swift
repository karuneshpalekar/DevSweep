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
        if let apps = spec.requireApps, !apps.isEmpty {
            let dirs = [URL(fileURLWithPath: "/Applications"), ctx.home.appendingPathComponent("Applications")]
            guard apps.contains(where: { app in dirs.contains { FileManager.default.fileExists(atPath: $0.appendingPathComponent(app).path) } })
            else { return [] }
        }
        let app = spec.browser ?? "the editor"
        let idleCutoff = spec.staleDays.map { Date().addingTimeInterval(-Double($0) * 86_400) }
        var dirs: [URL] = []
        var parts: [(title: String, subtitle: String)] = []
        for root in FS.uniqueDirectories(spec.paths ?? [], home: ctx.home) {
            for dir in FS.children(root) where FS.isDirectory(dir) {
                guard let project = workspaceProject(dir) else { continue }
                let exists = FileManager.default.fileExists(atPath: project.path)
                let opened = lastOpened(dir)
                let ago = opened.map { RelativeDateTimeFormatter().localizedString(for: $0, relativeTo: Date()) } ?? "a while ago"
                let shown = FS.abbreviate(project.path, home: ctx.home)
                let name = projectName(project)
                if let idleCutoff {
                    guard exists, let opened, opened < idleCutoff else { continue }
                    dirs.append(dir)
                    parts.append((name, "\(shown) · last opened \(ago)"))
                } else {
                    guard !exists else { continue }
                    dirs.append(dir)
                    parts.append((name, "\(shown) · no longer on this Mac · last opened \(ago)"))
                }
            }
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
            title: stale ? "\(app) data for projects not opened lately" : "\(app) data for deleted projects",
            subtitle: "\(n) project\(n == 1 ? "" : "s") · choose which in Review",
            facts: ["app": app, "count": String(n), "days": spec.staleDays.map(String.init) ?? ""],
            checks: checks,
            parts: parts, partKind: "projects", partsSelected: !stale
        )]
    }

    /// The local folder a workspace-storage entry belongs to, from its
    /// workspace.json ("folder" or "workspace", a file:// URI). Remote
    /// workspaces (SSH, containers) return nil and are never touched.
    /// A folder's name; a .code-workspace file without its extension; the
    /// editor's own untitled workspaces as "Untitled workspace".
    static func projectName(_ project: URL) -> String {
        if project.lastPathComponent == "workspace.json" { return "Untitled workspace" }
        if project.pathExtension == "code-workspace" { return project.deletingPathExtension().lastPathComponent }
        return project.lastPathComponent
    }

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
