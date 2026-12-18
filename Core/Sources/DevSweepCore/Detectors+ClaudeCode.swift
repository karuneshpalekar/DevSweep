import Foundation

extension Detectors {
    // MARK: - Claude Code chat history

    /// Claude Code saves each session as `<id>.jsonl` (plus sometimes a folder
    /// `<id>/`) under `~/.claude/projects/<encoded project path>/`. The folder
    /// name is a lossy encoding of the path, so a session is only offered when
    /// the working directory recorded inside it encodes to the name of the
    /// folder it's in. Anything else in there, above all `memory/`, is never
    /// offered.
    static func claudeSessions(_ rule: Rule, _ ctx: ScanContext) -> [Candidate] {
        let spec = rule.detector
        let justUsed = Date().addingTimeInterval(-86_400)
        var byProject: [String: ProjectData] = [:]
        var counts: [String: Int] = [:]
        // A project with a session used in the last day is left out whole: it
        // may still be open, even if its folder was just moved or deleted.
        var active: Set<String> = []
        for root in FS.uniqueDirectories(spec.paths ?? [], home: ctx.home) {
            for dir in FS.children(root) where FS.isDirectory(dir) {
                for file in FS.children(dir) where file.pathExtension == "jsonl" {
                    let id = file.deletingPathExtension().lastPathComponent
                    guard UUID(uuidString: id) != nil, let cwd = sessionWorkingDirectory(file),
                          claudeProjectFolderName(cwd) == dir.lastPathComponent else { continue }
                    // A drive that isn't plugged in looks exactly like a deleted folder.
                    if cwd.hasPrefix("/Volumes/") { continue }
                    var owned = [file]
                    let extra = dir.appendingPathComponent(id)
                    if FS.isDirectory(extra) { owned.append(extra) }
                    let used = owned.compactMap { FS.newestModification($0) }.max()
                    if let used, used > justUsed { active.insert(cwd) }
                    var e = byProject[cwd] ?? ProjectData(name: URL(fileURLWithPath: cwd).lastPathComponent,
                                                          folders: [URL(fileURLWithPath: cwd)], lastUsed: nil, paths: [])
                    e.paths += owned
                    if let used, used > (e.lastUsed ?? .distantPast) { e.lastUsed = used }
                    byProject[cwd] = e
                    counts[cwd, default: 0] += 1
                }
            }
        }
        let entries: [ProjectData] = byProject.keys.sorted().compactMap { key in
            guard !active.contains(key), var e = byProject[key] else { return nil }
            let n = counts[key] ?? 0
            e.detail = "\(n) session\(n == 1 ? "" : "s")"
            return e
        }
        return projectDataCandidates(entries, app: spec.browser ?? "Claude Code", staleDays: spec.staleDays,
                                     ctx: ctx, used: "last used", noun: "chat history",
                                     idleTitle: "projects not used lately")
    }

    /// How Claude Code names a project's folder: every character that isn't an
    /// ASCII letter or digit becomes a dash.
    static func claudeProjectFolderName(_ path: String) -> String {
        String(path.unicodeScalars.map { s in
            s.isASCII && (("a"..."z").contains(s) || ("A"..."Z").contains(s) || ("0"..."9").contains(s)) ? Character(s) : "-"
        })
    }

    /// The first working directory a session file records, read from its start.
    static func sessionWorkingDirectory(_ file: URL) -> String? {
        guard let handle = try? FileHandle(forReadingFrom: file) else { return nil }
        defer { try? handle.close() }
        let head = handle.readData(ofLength: 512_000)
        for line in head.split(separator: UInt8(ascii: "\n")) {
            guard let json = try? JSONSerialization.jsonObject(with: Data(line)) as? [String: Any],
                  let cwd = json["cwd"] as? String, !cwd.isEmpty else { continue }
            return cwd
        }
        return nil
    }

    // MARK: - Agent worktrees

    /// Git worktrees Claude Code makes under `<project>/.claude/worktrees/`.
    /// One is offered only when nothing in it would be lost: no uncommitted
    /// or untracked files, its commit is on a remote, it isn't locked, and
    /// nobody has touched it for `unusedDays`.
    static func agentWorktrees(_ rule: Rule, _ ctx: ScanContext) -> [Candidate] {
        let spec = rule.detector
        let unusedDays = spec.unusedDays ?? 14
        let cutoff = Date().addingTimeInterval(-Double(unusedDays) * 86_400)
        let skip: Set<String> = ["node_modules", "Library", "Applications"]
        var out: [Candidate] = []
        var seen: Set<String> = []

        func offer(_ wt: URL, project: URL) {
            guard !ctx.isExcluded(wt.path), seen.insert(wt.resolvingSymlinksInPath().path).inserted,
                  let last = FS.newestModification(wt), last < cutoff,
                  Safety.worktreeProblem(wt) == nil else { return }
            let ago = Fmt.relative(last)
            var checks: [Check] = [.passed("No uncommitted or untracked files in it"),
                                   .passed("Its latest commit is on a remote"),
                                   .passed("Last changed \(ago)")]
            let ignored = Shell.run(["git", "--no-optional-locks", "-C", wt.path, "status", "--porcelain", "--ignored"], timeout: 15)
            if ignored.ok, !ignored.stdout.isEmpty {
                checks.append(.warning("It has files git ignores, such as installed packages or a .env. They go to the Trash with it"))
            }
            out.append(Candidate(
                key: wt.path, paths: [wt],
                title: "Agent worktree \(wt.lastPathComponent)",
                subtitle: "\(project.lastPathComponent) · last changed \(ago)",
                facts: ["project": project.lastPathComponent, "name": wt.lastPathComponent, "ago": ago],
                checks: checks
            ))
        }

        func walk(_ dir: URL, depth: Int) {
            guard depth <= 4, !ctx.isExcluded(dir.path) else { return }
            let worktrees = dir.appendingPathComponent(".claude/worktrees")
            for wt in FS.children(worktrees) where FS.isDirectory(wt) { offer(wt, project: dir) }
            for child in FS.children(dir) where FS.isDirectory(child) {
                let name = child.lastPathComponent
                if skip.contains(name) || name.hasPrefix(".") || child.pathExtension == "app" { continue }
                walk(child, depth: depth + 1)
            }
        }

        for root in FS.uniqueDirectories(ctx.projectRoots ?? spec.roots ?? [], home: ctx.home) {
            walk(root, depth: 1)
        }
        return out
    }
}
