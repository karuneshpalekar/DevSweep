import Foundation

public enum SafetyError: LocalizedError, Equatable {
    case outsideHome(String)
    case protected(String)
    case tooShallow(String)
    case trackedByGit(String, Int)
    case inUse(String, [String])
    case linksOutsideHome(String)
    case grewSinceScan(String)
    case excluded(String)
    case worktree(String, String)

    public var errorDescription: String? {
        switch self {
        case .outsideHome(let p): return "\(p) is outside your home folder, so DevSweep won't touch it."
        case .protected(let p): return "\(p) is a protected folder."
        case .tooShallow(let p): return "\(p) is too close to your home folder to remove safely."
        case .trackedByGit(let p, let n):
            return "\(p) has \(n) file\(n == 1 ? "" : "s") tracked by git, so it's part of the project, not build output."
        case .inUse(let p, let apps): return "\(ListFormat.join(apps)) has files open in \(p). Quit it and try again."
        case .linksOutsideHome(let p): return "\(p) leads outside your home folder through a link, so DevSweep won't touch it."
        case .grewSinceScan(let p): return "\(p) is much bigger than when DevSweep scanned it. Scan again before cleaning it."
        case .excluded(let p): return "\(p) is in a folder you told DevSweep never to scan."
        case .worktree(let p, let why): return "\(p) \(why), so DevSweep won't remove it."
        }
    }
}

/// Last line of defence before anything is removed, whatever a rule says.
public enum Safety {
    static let protectedRelative: Set<String> = [
        "Library", "Library/Application Support", "Library/Caches", "Library/Preferences",
        "Library/Containers", "Library/Group Containers", "Library/Logs", "Library/LaunchAgents",
        "Library/Mobile Documents", "Library/Mail", "Library/Messages", "Library/Keychains",
        "Library/Developer", "Library/Android", "Library/Android/sdk", "Library/Java",
        "Library/Application Support/Google", "Library/Caches/Google",
        "Documents", "Desktop", "Downloads", "Pictures", "Movies", "Music", "Public", "Applications",
        ".Trash", ".cache", ".config", ".local", ".ssh", ".gnupg", ".aws", ".kube", ".docker",
        ".android", ".gradle", ".vscode", ".vscode/extensions", ".cursor/extensions",
        ".claude", ".npm",
        // Folders that hold logins, settings or installed toolchains. Rules may
        // reach into a cache inside some of them, never take the whole folder.
        ".codex", ".gemini", ".copilot", ".cursor", ".nuget", ".pub-cache", ".bun", ".yarn", ".conda",
        ".m2", ".m2/repository", ".stack", ".stack/programs", ".rustup", ".cargo", ".asdf", ".terraform.d",
        ".local/share", ".local/share/claude", ".local/bin", ".aws/cli", ".azure", ".config/gcloud",
        ".android/avd", ".kube/config", "Library/pnpm", ".gem", ".bundle",
    ]

    /// Windows: the AppData roots and the shell folders, the tool folders
    /// that hold logins or installed toolchains, and where Visual Studio puts
    /// projects. Compared without regard to case.
    static let protectedRelativeWindows: Set<String> = [
        "AppData", "AppData/Local", "AppData/Roaming", "AppData/LocalLow", "AppData/Local/Temp",
        "AppData/Local/Programs", "AppData/Local/Microsoft", "AppData/Roaming/Microsoft", "AppData/Local/Packages",
        "AppData/Local/Google", "AppData/Roaming/Google", "AppData/Local/Android", "AppData/Local/Android/Sdk",
        "AppData/Local/JetBrains", "AppData/Roaming/JetBrains", "AppData/Roaming/Code", "AppData/Roaming/Code/User",
        "AppData/Roaming/Cursor", "AppData/Roaming/Cursor/User", "AppData/Roaming/Claude", "AppData/Roaming/npm",
        "AppData/Local/Pub", "AppData/Local/Pub/Cache", "AppData/Roaming/terraform.d", "AppData/Roaming/Postman",
        "AppData/Roaming/GitHub Desktop", "AppData/Roaming/Insomnia", "AppData/Roaming/MongoDB Compass",
        "Documents", "Desktop", "Downloads", "Pictures", "Videos", "Music", "Favorites", "Links", "Contacts",
        "Saved Games", "Searches", "OneDrive", "source", "source/repos", "scoop", "scoop/apps", "scoop/persist",
        ".Trash", ".cache", ".config", ".local", ".local/share", ".local/share/claude", ".local/bin", ".ssh", ".gnupg",
        ".aws", ".azure", ".kube", ".docker", ".android", ".android/avd", ".gradle", ".m2", ".m2/repository",
        ".nuget", ".cargo", ".rustup", ".bun", ".codex", ".claude", ".gemini", ".copilot", ".cursor", ".vscode",
        ".vscode/extensions", ".cursor/extensions", ".ollama", ".lmstudio", ".conda", ".stack", ".stack/programs",
        "miniconda3", "anaconda3", "miniforge3",
    ].reduce(into: Set<String>()) { $0.insert($1.lowercased()) }

    /// Folder names that usually hold build output.
    public static let buildFolderNames: Set<String> = ["target", "build", "dist", ".build", "node_modules"]

    /// A path in a form that compares the way the platform's disks do: forward
    /// slashes, and on Windows lower case ("C:\\Users\\Me" == "c:/users/me").
    static func comparable(_ path: String, _ platform: Platform) -> String {
        guard platform == .windows else { return path }
        var p = path.replacingOccurrences(of: "\\", with: "/").lowercased()
        while p.count > 1 && p.hasSuffix("/") { p.removeLast() }
        return p
    }

    public static func check(_ url: URL, home: URL, platform: Platform = .current) throws {
        let path = url.standardizedFileURL.path
        let homePath = home.standardizedFileURL.path
        let p = comparable(path, platform), h = comparable(homePath, platform)
        guard p.hasPrefix(h + "/") else { throw SafetyError.outsideHome(path) }
        let relative = String(p.dropFirst(h.count + 1))
        let protected = platform == .windows ? protectedRelativeWindows : protectedRelative
        if protected.contains(relative) { throw SafetyError.protected(path) }
        if isProtectedClaudeData(relative) { throw SafetyError.protected(path) }
        let depth = relative.split(separator: "/").count
        // Top-level items are only allowed when they are hidden tool folders
        // like ~/.konan; never a visible folder such as ~/Projects.
        if depth < 2 && !relative.hasPrefix(".") { throw SafetyError.tooShallow(path) }
    }

    /// Inside ~/.claude/projects only a session may go: `<project>/<uuid>.jsonl`
    /// or the folder `<project>/<uuid>`. Memory and everything else stays.
    static func isProtectedClaudeData(_ relative: String) -> Bool {
        let parts = relative.split(separator: "/").map(String.init)
        guard parts.count >= 2, parts[0].lowercased() == ".claude", parts[1].lowercased() == "projects" else { return false }
        guard parts.count == 4 else { return true }
        let name = parts[3], suffix = ".jsonl"
        let id = name.hasSuffix(suffix) ? String(name.dropLast(suffix.count)) : name
        return UUID(uuidString: id) == nil
    }

    /// Checks made again right before an item is removed, in case something
    /// changed since the scan: the path now leads elsewhere through a link, a
    /// build folder holds files in git, or it grew far past what was measured.
    /// Returns false when the item is gone, so there's nothing to do.
    public static func recheck(_ url: URL, home: URL, scannedBytes: Int64?, currentBytes: Int64?,
                               platform: Platform = .current) throws -> Bool {
        guard FS.exists(url) else { return false }
        try check(url, home: home, platform: platform)
        // A link anywhere along the way (the item itself or a folder above it)
        // must still end up inside the home folder.
        let realHome = comparable(home.resolvingSymlinksInPath().standardizedFileURL.path, platform)
        let real = comparable(url.resolvingSymlinksInPath().standardizedFileURL.path, platform)
        if !FS.isInside(real, realHome) { throw SafetyError.linksOutsideHome(url.path) }
        if buildFolderNames.contains(url.lastPathComponent) {
            let tracked = trackedFileCount(in: url)
            if tracked > 0 { throw SafetyError.trackedByGit(url.path, tracked) }
        }
        if isAgentWorktree(url), let why = worktreeProblem(url) { throw SafetyError.worktree(url.path, why) }
        if let scannedBytes, let currentBytes, !sameSizeClass(scannedBytes, currentBytes) {
            throw SafetyError.grewSinceScan(url.path)
        }
        return true
    }

    /// Sizes fall in classes that double: up to 1 MB, 2 MB, 4 MB and so on. An
    /// item may move up one class between scan and clean (a cache keeps
    /// filling), but something four times bigger isn't what was reviewed.
    public static func sizeClass(_ bytes: Int64) -> Int {
        let mb = Double(max(bytes, 0)) / 1_000_000
        return mb <= 1 ? 0 : Int(log2(mb).rounded(.up))
    }

    public static func sameSizeClass(_ scanned: Int64, _ now: Int64) -> Bool {
        sizeClass(now) <= sizeClass(scanned) + 1
    }

    /// A folder tagged by the tool that made it as a disposable cache
    /// (https://bford.info/cachedir/). Cargo, Bazel and others write one.
    public static func hasCacheDirTag(_ url: URL) -> Bool {
        guard let handle = try? FileHandle(forReadingFrom: url.appendingPathComponent("CACHEDIR.TAG")) else { return false }
        defer { try? handle.close() }
        let head = handle.readData(ofLength: 43)
        return String(decoding: head, as: UTF8.self) == "Signature: 8a477f597d28d172789f06886806bc55"
    }

    /// Whether `url` is one of the worktrees kept in a project's .claude/worktrees.
    static func isAgentWorktree(_ url: URL) -> Bool {
        let parent = url.deletingLastPathComponent()
        return parent.lastPathComponent == "worktrees" && parent.deletingLastPathComponent().lastPathComponent == ".claude"
            && FS.isDirectory(url)
    }

    /// Why removing this git worktree could lose work, or nil when it can't.
    /// Anything git can't answer counts as a reason to leave it alone.
    public static func worktreeProblem(_ url: URL) -> String? {
        let link = url.appendingPathComponent(".git")
        guard !FS.isDirectory(link), let text = try? String(contentsOf: link, encoding: .utf8),
              text.hasPrefix("gitdir:") else { return "isn't a git worktree" }
        let raw = text.dropFirst("gitdir:".count).trimmingCharacters(in: .whitespacesAndNewlines)
        let admin = URL(fileURLWithPath: raw, relativeTo: url).standardizedFileURL
        if FS.exists(admin.appendingPathComponent("locked")) { return "is locked in git" }
        func git(_ args: [String]) -> ShellResult {
            Shell.run(["git", "--no-optional-locks", "-C", url.path] + args, timeout: 15)
        }
        let status = git(["status", "--porcelain", "--untracked-files=all"])
        guard status.ok else { return "couldn't be checked with git" }
        guard status.stdout.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return "has uncommitted or untracked files" }
        let remote = git(["branch", "-r", "--contains", "HEAD"])
        guard remote.ok, !remote.stdout.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return "has commits that aren't on a remote" }
        return nil
    }

    /// How many files in `url` git tracks, asked of the repository it's in.
    /// Zero when it isn't in a repository or git isn't installed.
    public static func trackedFileCount(in url: URL) -> Int {
        let parent = url.deletingLastPathComponent()
        guard FS.isDirectory(parent) else { return 0 }
        let res = Shell.run(["git", "-C", parent.path, "ls-files", "-z", "--", url.lastPathComponent], timeout: 15)
        guard res.ok else { return 0 }
        return res.stdout.split(separator: "\0").count
    }
}
