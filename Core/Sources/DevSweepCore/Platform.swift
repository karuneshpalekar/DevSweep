import Foundation

/// The operating system a rule applies to. Rules without `platforms` are macOS
/// rules, so every pack written before Windows support keeps its meaning.
public enum Platform: String, Codable, Sendable, CaseIterable {
    case macOS
    case windows

    /// Where this build runs. Linux builds (used only to develop and test the
    /// core) count as macOS.
    public static var current: Platform {
        #if os(Windows)
        return .windows
        #else
        return .macOS
        #endif
    }

    /// Whether paths differ only by letter case still name the same file. Both
    /// default macOS and Windows disks ignore case; only Windows rules rely on it.
    var ignoresCase: Bool { self == .windows }
}
