import Foundation
#if canImport(SQLite3)
import SQLite3
#endif

extension Detectors {
    // MARK: - Agent conversations (Antigravity 2)

    /// Antigravity 2 keeps each agent conversation as files named after the
    /// conversation's ID in its data folder (`conversations/<id>.db`,
    /// `brain/<id>/`, `annotations/<id>.pbtxt`...), and lists them in
    /// `conversation_summaries.db` with the project and folders each was for.
    /// Projects are JSON files in `roots` (`~/.gemini/config/projects`).
    ///
    /// Conversations are grouped by project, then treated like editor
    /// project data: projects whose folders are gone, or (with `staleDays`)
    /// projects not worked on in that long.
    static func agentConversations(_ rule: Rule, _ ctx: ScanContext) -> [Candidate] {
        let spec = rule.detector
        guard ctx.anyInstalled(spec.requireApps ?? []),
              let rootPath = spec.paths?.first else { return [] }
        let root = FS.expand(rootPath, home: ctx.home)
        let rows = agentConversationRows(root.appendingPathComponent("conversation_summaries.db"))
        guard !rows.isEmpty else { return [] }
        let projects = (spec.roots ?? []).map { FS.expand($0, home: ctx.home) }.reduce(into: [String: AgentProject]()) { all, dir in
            for file in FS.children(dir) where file.pathExtension == "json" {
                if let p = AgentProject(file: file) { all[p.id] = p }
            }
        }
        let files = agentConversationFiles(root)

        var byProject: [String: ProjectData] = [:]
        var counts: [String: Int] = [:]
        var order: [String] = []
        for row in rows {
            guard let owned = files[row.id], !owned.isEmpty else { continue }
            let project = projects[row.projectID]
            if project?.remote == true { continue }
            var folders = project?.folders ?? []
            var remote = false
            for uri in row.workspaceURIs {
                guard let url = URL(string: uri), url.isFileURL else { remote = true; continue }
                if !folders.contains(where: { $0.standardizedFileURL == url.standardizedFileURL }) { folders.append(url) }
            }
            // Never guess about conversations on remote machines or with no folder.
            if remote || folders.isEmpty { continue }
            let key = project?.id ?? folders.map(\.path).sorted().joined(separator: "\n")
            let used = owned.compactMap { FS.modificationDate($0) }.max()
            if var e = byProject[key] {
                e.paths += owned
                if let used, used > (e.lastUsed ?? .distantPast) { e.lastUsed = used }
                byProject[key] = e
            } else {
                order.append(key)
                byProject[key] = ProjectData(name: project?.name ?? folders[0].lastPathComponent, folders: folders,
                                             lastUsed: used, paths: owned)
            }
            counts[key, default: 0] += 1
        }
        let entries: [ProjectData] = order.compactMap { key in
            guard var e = byProject[key] else { return nil }
            let n = counts[key] ?? 0
            e.detail = "\(n) conversation\(n == 1 ? "" : "s")"
            // A project whose folder is gone goes too, so the app stops listing it.
            if spec.staleDays == nil, let file = projects[key]?.file,
               !e.folders.contains(where: { FileManager.default.fileExists(atPath: $0.path) }) {
                e.paths.append(file)
            }
            return e
        }
        return projectDataCandidates(entries, app: spec.browser ?? "the agent", staleDays: spec.staleDays,
                                     ctx: ctx, used: "last used", noun: "conversations",
                                     idleTitle: "projects not used lately")
    }

    struct AgentConversationRow {
        var id: String
        var projectID: String
        var workspaceURIs: [String]
    }

    /// Reads the conversation list from a copy, so the app's own database
    /// (open while the app runs, with recent changes in its -wal file) is
    /// never locked or changed.
    static func agentConversationRows(_ db: URL) -> [AgentConversationRow] {
        let fm = FileManager.default
        guard fm.fileExists(atPath: db.path) else { return [] }
        let tmp = fm.temporaryDirectory.appendingPathComponent("devsweep-agent-\(UUID().uuidString)")
        defer { try? fm.removeItem(at: tmp) }
        do {
            try fm.createDirectory(at: tmp, withIntermediateDirectories: true)
            for suffix in ["", "-wal", "-shm"] {
                let src = URL(fileURLWithPath: db.path + suffix)
                if fm.fileExists(atPath: src.path) {
                    try fm.copyItem(at: src, to: tmp.appendingPathComponent(db.lastPathComponent + suffix))
                }
            }
        } catch { return [] }
        #if canImport(SQLite3)
        var handle: OpaquePointer?
        guard sqlite3_open_v2(tmp.appendingPathComponent(db.lastPathComponent).path, &handle, SQLITE_OPEN_READWRITE, nil) == SQLITE_OK else {
            sqlite3_close(handle); return []
        }
        defer { sqlite3_close(handle) }
        var stmt: OpaquePointer?
        guard sqlite3_prepare_v2(handle, "SELECT conversation_id, project_id, workspace_uris FROM conversation_summaries", -1, &stmt, nil) == SQLITE_OK
        else { return [] }
        defer { sqlite3_finalize(stmt) }
        func text(_ i: Int32) -> String { sqlite3_column_text(stmt, i).map { String(cString: $0) } ?? "" }
        var rows: [AgentConversationRow] = []
        while sqlite3_step(stmt) == SQLITE_ROW {
            let id = text(0)
            guard !id.isEmpty, !id.contains("/") else { continue }
            let uris = (try? JSONSerialization.jsonObject(with: Data(text(2).utf8)) as? [String]) ?? []
            rows.append(AgentConversationRow(id: id, projectID: text(1), workspaceURIs: uris))
        }
        return rows
        #else
        return []
        #endif
    }

    /// Files and folders in the data folder's subfolders named after a
    /// conversation ID (`<id>`, `<id>.db`, `<id>.db-wal`...), by ID.
    static func agentConversationFiles(_ root: URL) -> [String: [URL]] {
        var all: [String: [URL]] = [:]
        for sub in FS.children(root) where FS.isDirectory(sub) {
            for item in FS.children(sub) {
                let name = item.lastPathComponent
                let id = name.split(separator: ".", maxSplits: 1).first.map(String.init) ?? name
                // Conversation IDs are UUIDs; anything else isn't one conversation's.
                guard UUID(uuidString: id) != nil else { continue }
                all[id, default: []].append(item)
            }
        }
        return all
    }

    struct AgentProject {
        var id: String
        var name: String
        var folders: [URL]
        var remote: Bool
        var file: URL

        init?(file: URL) {
            guard let data = try? Data(contentsOf: file),
                  let json = try? JSONSerialization.jsonObject(with: data) as? [String: Any],
                  let id = json["id"] as? String, !id.isEmpty else { return nil }
            self.id = id
            self.file = file
            self.name = json["name"] as? String ?? id
            var folders: [URL] = [], remote = false
            let resources = (json["projectResources"] as? [String: Any])?["resources"] as? [[String: Any]] ?? []
            for r in resources {
                for value in r.values {
                    guard let uri = (value as? [String: Any])?["folderUri"] as? String else { continue }
                    if let url = URL(string: uri), url.isFileURL { folders.append(url) } else { remote = true }
                }
            }
            self.folders = folders
            self.remote = remote
        }
    }
}
