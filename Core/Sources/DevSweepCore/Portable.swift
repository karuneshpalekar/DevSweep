import Foundation
#if canImport(FoundationNetworking)
import FoundationNetworking
#endif
#if os(Windows)
import WinSDK
#endif

/// Where DevSweep keeps its own files, relative to the home folder.
public enum AppDirs {
    /// History, ignored items, excluded folders, user rule packs.
    public static var support: String {
        #if os(Windows)
        return "AppData/Local/DevSweep"
        #else
        return "Library/Application Support/DevSweep"
        #endif
    }

    /// Downloaded data that can be fetched again.
    public static var caches: String {
        #if os(Windows)
        return "AppData/Local/DevSweep/Cache"
        #else
        return "Library/Caches/DevSweep"
        #endif
    }

    static func supportFile(_ name: String, home: URL = FileManager.default.homeDirectoryForCurrentUser) -> URL {
        home.appendingPathComponent(support).appendingPathComponent(name)
    }
}

/// Dates and numbers in words. macOS uses the system formatters; elsewhere
/// some of them are missing, so plain English stands in.
public enum Fmt {
    /// "3 days ago", "in 2 weeks".
    public static func relative(_ date: Date, to now: Date = Date()) -> String {
        #if os(macOS)
        return RelativeDateTimeFormatter().localizedString(for: date, relativeTo: now)
        #else
        let seconds = now.timeIntervalSince(date)
        let past = seconds >= 0
        let s = abs(seconds)
        let (n, unit): (Int, String)
        switch s {
        case ..<60: return "just now"
        case ..<3_600: (n, unit) = (Int(s / 60), "minute")
        case ..<86_400: (n, unit) = (Int(s / 3_600), "hour")
        case ..<(86_400 * 7): (n, unit) = (Int(s / 86_400), "day")
        case ..<(86_400 * 30): (n, unit) = (Int(s / (86_400 * 7)), "week")
        case ..<(86_400 * 365): (n, unit) = (Int(s / (86_400 * 30)), "month")
        default: (n, unit) = (Int(s / (86_400 * 365)), "year")
        }
        let words = "\(n) \(unit)\(n == 1 ? "" : "s")"
        return past ? "\(words) ago" : "in \(words)"
        #endif
    }

    /// "8 Dec 2026"-style day, without the time.
    public static func day(_ date: Date) -> String {
        #if os(macOS)
        return date.formatted(date: .abbreviated, time: .omitted)
        #else
        let f = DateFormatter()
        f.dateStyle = .medium
        f.timeStyle = .none
        return f.string(from: date)
        #endif
    }

    /// "12,345".
    public static func count(_ n: Int) -> String {
        let f = NumberFormatter()
        f.numberStyle = .decimal
        return f.string(from: NSNumber(value: n)) ?? String(n)
    }
}

/// A value behind a lock (OSAllocatedUnfairLock is macOS-only).
final class Locked<Value>: @unchecked Sendable {
    private let lock = NSLock()
    private var value: Value
    init(_ value: Value) { self.value = value }
    func withLock<R>(_ body: (inout Value) throws -> R) rethrows -> R {
        lock.lock(); defer { lock.unlock() }
        return try body(&value)
    }
}

/// Running programs, gathered once per scan.
enum Processes {
    /// Lower-cased program names ("code", "postman") and full command lines.
    static func snapshot() -> (names: Set<String>, commandLines: [String]) {
        #if os(Windows)
        // One PowerShell call gives both name and command line for every process.
        let script = "Get-CimInstance Win32_Process | ForEach-Object { $_.Name + \"`t\" + $_.CommandLine }"
        let out = Shell.run(["powershell", "-NoProfile", "-NonInteractive", "-Command", script], timeout: 20).stdout
        return parseWindows(out)
        #else
        let lines = Shell.run(["ps", "-axo", "args="], timeout: 10).stdout.split(separator: "\n").map(String.init)
        let names = lines.compactMap { $0.split(separator: " ").first.map { URL(fileURLWithPath: String($0)).lastPathComponent.lowercased() } }
        return (Set(names), lines)
        #endif
    }

    /// Parses "Name.exe<TAB>command line" lines. Names lose ".exe", so
    /// "Code.exe" counts as "code".
    static func parseWindows(_ text: String) -> (names: Set<String>, commandLines: [String]) {
        var names = Set<String>()
        var lines: [String] = []
        for raw in text.split(whereSeparator: { $0 == "\n" || $0 == "\r\n" }) {
            let line = raw.trimmingCharacters(in: CharacterSet(charactersIn: "\r"))
            let parts = line.split(separator: "\t", maxSplits: 1, omittingEmptySubsequences: false)
            guard let first = parts.first, !first.isEmpty else { continue }
            var name = first.lowercased()
            if name.hasSuffix(".exe") { name.removeLast(4) }
            names.insert(name)
            lines.append(parts.count > 1 && !parts[1].isEmpty ? String(parts[1]) : String(first))
        }
        return (names, lines)
    }
}

extension DiskInfo {
    /// Free and total space on the disk holding `url`.
    static func measure(_ url: URL) -> DiskInfo? {
        #if os(macOS)
        let keys: Set<URLResourceKey> = [.volumeTotalCapacityKey, .volumeAvailableCapacityForImportantUsageKey]
        guard let values = try? url.resourceValues(forKeys: keys),
              let total = values.volumeTotalCapacity,
              let free = values.volumeAvailableCapacityForImportantUsage else { return nil }
        return DiskInfo(total: Int64(total), free: free)
        #elseif os(Windows)
        var free = ULARGE_INTEGER(), total = ULARGE_INTEGER()
        let ok = FS.nativePath(url).withCString(encodedAs: UTF16.self) { GetDiskFreeSpaceExW($0, &free, &total, nil) }
        guard ok.boolValue else { return nil }
        return DiskInfo(total: Int64(total.QuadPart), free: Int64(free.QuadPart))
        #else
        let keys: Set<URLResourceKey> = [.volumeTotalCapacityKey, .volumeAvailableCapacityKey]
        guard let values = try? url.resourceValues(forKeys: keys),
              let total = values.volumeTotalCapacity, let free = values.volumeAvailableCapacity else { return nil }
        return DiskInfo(total: Int64(total), free: Int64(free))
        #endif
    }
}

/// An HTTP request as async/await. URLSession's own async `data(for:)` is
/// missing from some Foundation builds outside Apple's systems.
enum HTTP {
    static func data(_ session: URLSession = .shared, for request: URLRequest) async throws -> (Data, URLResponse) {
        try await withCheckedThrowingContinuation { c in
            session.dataTask(with: request) { data, response, error in
                if let error { c.resume(throwing: error) }
                else if let data, let response { c.resume(returning: (data, response)) }
                else { c.resume(throwing: URLError(.badServerResponse)) }
            }.resume()
        }
    }
}
