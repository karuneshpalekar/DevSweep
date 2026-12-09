import Foundation

/// Folders the user told DevSweep never to scan (Settings, Folders DevSweep
/// never scans). Stored as a file, not app preferences, so the devsweep
/// command line honours the same list.
public final class ExcludedFolders: @unchecked Sendable {
    public let url: URL
    public let home: URL
    /// As the user chose them, "~/Work/client" style.
    public private(set) var folders: [String] = []

    public init(home: URL = FileManager.default.homeDirectoryForCurrentUser, url: URL? = nil) {
        self.home = home
        self.url = url ?? home.appendingPathComponent(AppDirs.support).appendingPathComponent("excluded-folders.json")
        if let data = try? Data(contentsOf: self.url), let list = try? JSONDecoder().decode([String].self, from: data) {
            folders = list
        }
    }

    /// Full paths, without a trailing slash.
    public var paths: [String] {
        folders.map { FS.expand($0, home: home).standardizedFileURL.path }
    }

    public func add(_ folder: String) {
        guard !folders.contains(folder) else { return }
        folders.append(folder)
        save()
    }

    public func remove(_ folder: String) {
        folders.removeAll { $0 == folder }
        save()
    }

    /// Whether `path` is one of the folders or inside one.
    public static func contains(_ path: String, in excluded: [String]) -> Bool {
        let p = URL(fileURLWithPath: path).standardizedFileURL.path
        return excluded.contains { FS.isInside(p, $0) }
    }

    private func save() {
        try? FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
        try? JSONEncoder().encode(folders).write(to: url, options: .atomic)
    }
}
