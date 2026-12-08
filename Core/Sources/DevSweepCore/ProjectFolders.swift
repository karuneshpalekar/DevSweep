import Foundation

/// Folders searched for idle projects, chosen in Settings. The Mac app keeps
/// its own copy in preferences; the command line and the Windows app use
/// this file. Nil `folders` means DevSweep's defaults.
public final class ProjectFolders: @unchecked Sendable {
    public let url: URL
    public private(set) var folders: [String]?

    public init(home: URL = FileManager.default.homeDirectoryForCurrentUser, url: URL? = nil) {
        self.url = url ?? home.appendingPathComponent(AppDirs.support).appendingPathComponent("project-folders.json")
        if let data = try? Data(contentsOf: self.url) { folders = try? JSONDecoder().decode([String].self, from: data) }
    }

    /// Saves `list`, or goes back to the defaults with nil.
    public func set(_ list: [String]?) {
        folders = list
        if let list {
            try? FileManager.default.createDirectory(at: url.deletingLastPathComponent(), withIntermediateDirectories: true)
            try? JSONEncoder().encode(list).write(to: url, options: .atomic)
        } else {
            try? FileManager.default.removeItem(at: url)
        }
    }
}
