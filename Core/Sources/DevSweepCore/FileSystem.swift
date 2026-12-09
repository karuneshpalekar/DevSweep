import Foundation

enum FS {
    static let fm = FileManager.default

    static func expand(_ path: String, home: URL) -> URL {
        if path == "~" { return home }
        if path.hasPrefix("~/") { return home.appendingPathComponent(String(path.dropFirst(2))) }
        if path.hasPrefix("$ANDROID_HOME"), let env = ProcessInfo.processInfo.environment["ANDROID_HOME"] {
            return URL(fileURLWithPath: env + path.dropFirst("$ANDROID_HOME".count))
        }
        return URL(fileURLWithPath: path)
    }

    /// Minimal glob: `*`, `?` and `[...]` inside any path component. On
    /// Windows, names match whatever their case, as the file system does.
    static func glob(_ pattern: String, home: URL, ignoreCase: Bool = Platform.current.ignoresCase) -> [URL] {
        let url = expand(pattern, home: home)
        var parts = Array(url.pathComponents.dropFirst())
        var current: [URL] = [URL(fileURLWithPath: "/")]
        #if os(Windows)
        // "C:" comes first on Windows; start from that drive's root.
        if let drive = parts.first, drive.hasSuffix(":") {
            current = [URL(fileURLWithPath: drive + "\\")]
            parts.removeFirst()
        }
        #endif
        for part in parts {
            let isPattern = part.contains("*") || part.contains("?") || part.contains("[")
            var next: [URL] = []
            for base in current {
                if isPattern {
                    let children = (try? fm.contentsOfDirectory(atPath: base.path)) ?? []
                    for child in children.sorted() where Wildcard.matches(part, child, ignoreCase: ignoreCase) {
                        next.append(base.appendingPathComponent(child))
                    }
                } else {
                    let candidate = base.appendingPathComponent(part)
                    if exists(candidate) { next.append(candidate) }
                }
            }
            current = next
            if current.isEmpty { break }
        }
        return current
    }

    /// True for files, folders and symlinks (even dangling ones).
    static func exists(_ url: URL) -> Bool {
        (try? url.resourceValues(forKeys: [.isSymbolicLinkKey])) != nil || fm.fileExists(atPath: url.path)
    }

    /// A file (not a folder) at `path`.
    static func fileExists(_ path: String) -> Bool {
        var isDir: ObjCBool = false
        return fm.fileExists(atPath: path, isDirectory: &isDir) && !isDir.boolValue
    }

    static func isDirectory(_ url: URL) -> Bool {
        var isDir: ObjCBool = false
        return fm.fileExists(atPath: url.path, isDirectory: &isDir) && isDir.boolValue
    }

    static func children(_ url: URL) -> [URL] {
        ((try? fm.contentsOfDirectory(at: url, includingPropertiesForKeys: nil)) ?? [])
            .sorted { $0.lastPathComponent < $1.lastPathComponent }
    }

    /// Space the item actually takes on disk. Does not follow symlinks.
    static func allocatedSize(_ url: URL) -> Int64 { measure(url, until: nil).bytes }

    /// Bytes on disk under `url`. Stops at `until`, returning what it counted so
    /// far with `complete` false: a cache with hundreds of thousands of files can
    /// take minutes on a slow disk, and a partial size beats no answer.
    static func measure(_ url: URL, until deadline: Date?) -> (bytes: Int64, files: Int, complete: Bool) {
        let keys: Set<URLResourceKey> = [.totalFileAllocatedSizeKey, .fileAllocatedSizeKey, .fileSizeKey, .isSymbolicLinkKey, .isDirectoryKey]
        guard let values = try? url.resourceValues(forKeys: keys) else { return (0, 0, true) }
        if values.isSymbolicLink == true { return (0, 0, true) }
        if values.isDirectory != true {
            return (bytes(values), 1, true)
        }
        var total: Int64 = 0, files = 0
        guard let e = fm.enumerator(at: url, includingPropertiesForKeys: Array(keys), options: [], errorHandler: { _, _ in true }) else { return (0, 0, true) }
        for case let child as URL in e {
            guard let v = try? child.resourceValues(forKeys: keys), v.isSymbolicLink != true else { continue }
            total += bytes(v)
            files += 1
            if files % 2000 == 0, let deadline, Date() >= deadline { return (total, files, false) }
        }
        return (total, files, true)
    }

    /// Space a file takes on disk. Foundation on Windows doesn't report
    /// allocated size, so the file's length stands in there.
    static func bytes(_ v: URLResourceValues) -> Int64 {
        Int64(v.totalFileAllocatedSize ?? v.fileAllocatedSize ?? v.fileSize ?? 0)
    }

    /// Each folder's own size, measured side by side.
    static func measureEach(_ urls: [URL], until deadline: Date?) -> (sizes: [Int64], files: Int, complete: Bool) {
        let lock = NSLock()
        var each = [Int64](repeating: 0, count: urls.count), files = 0, complete = true
        DispatchQueue.concurrentPerform(iterations: urls.count) { k in
            let m = measure(urls[k], until: deadline)
            lock.lock(); each[k] = m.bytes; files += m.files; complete = complete && m.complete; lock.unlock()
        }
        return (each, files, complete)
    }

    /// Several folders measured side by side (an app's 13 browser profiles, say).
    static func measure(_ urls: [URL], until deadline: Date?) -> (bytes: Int64, files: Int, complete: Bool) {
        if urls.count == 1 { return measure(urls[0], until: deadline) }
        let lock = NSLock()
        var total: Int64 = 0, files = 0, complete = true
        DispatchQueue.concurrentPerform(iterations: urls.count) { i in
            let r = measure(urls[i], until: deadline)
            lock.lock(); total += r.bytes; files += r.files; complete = complete && r.complete; lock.unlock()
        }
        return (total, files, complete)
    }

    /// Expands and de-duplicates folders. "~/Code" and "~/code" are the same
    /// folder on a case-insensitive disk, so compare file identity, not text.
    static func uniqueDirectories(_ paths: [String], home: URL) -> [URL] {
        var seen: [NSObject] = []
        var out: [URL] = []
        var seenPaths = Set<String>()
        for p in paths {
            let url = expand(p, home: home)
            guard isDirectory(url) else { continue }
            // Windows has no file identity here; its disks ignore case, so compare that way.
            if Platform.current == .windows, !seenPaths.insert(Safety.comparable(url.standardizedFileURL.path, .windows)).inserted { continue }
            if let id = (try? url.resourceValues(forKeys: [.fileResourceIdentifierKey]))?.fileResourceIdentifier as? NSObject {
                if seen.contains(where: { $0.isEqual(id) }) { continue }
                seen.append(id)
            }
            out.append(url)
        }
        return out
    }

    static func modificationDate(_ url: URL) -> Date? {
        (try? url.resourceValues(forKeys: [.contentModificationDateKey]))?.contentModificationDate
    }

    /// When anything in `url` last changed: its own date for a file, the newest
    /// file inside for a folder. Looks at no more than `limit` files, so a huge
    /// folder can't stall a scan; nil when nothing can be read.
    static func newestModification(_ url: URL, limit: Int = 50_000) -> Date? {
        let keys: Set<URLResourceKey> = [.contentModificationDateKey, .isSymbolicLinkKey]
        guard let own = try? url.resourceValues(forKeys: keys) else { return nil }
        var newest = own.contentModificationDate
        guard own.isSymbolicLink != true, isDirectory(url),
              let e = fm.enumerator(at: url, includingPropertiesForKeys: Array(keys), options: [], errorHandler: { _, _ in true })
        else { return newest }
        var seen = 0
        for case let child as URL in e {
            seen += 1
            if seen > limit { break }
            guard let v = try? child.resourceValues(forKeys: keys), v.isSymbolicLink != true,
                  let d = v.contentModificationDate else { continue }
            if newest == nil || d > newest! { newest = d }
        }
        return newest
    }

    /// The path as the operating system writes it: on Windows "C:\\Users\\me"
    /// rather than Foundation's "/C:/Users/me"; elsewhere just the path.
    static func nativePath(_ url: URL) -> String {
        #if os(Windows)
        var p = url.standardizedFileURL.path
        if p.hasPrefix("/"), p.count >= 3, Array(p)[2] == ":" { p.removeFirst() }
        return p.replacingOccurrences(of: "/", with: "\\")
        #else
        return url.path
        #endif
    }

    /// Whether `path` is `folder` or inside it.
    static func isInside(_ path: String, _ folder: String) -> Bool {
        path == folder || path.hasPrefix(folder.hasSuffix("/") ? folder : folder + "/")
    }

    static func abbreviate(_ path: String, home: URL) -> String {
        let h = home.path
        if path == h { return "~" }
        if path.hasPrefix(h + "/") { return "~" + path.dropFirst(h.count) }
        return path
    }
}

/// Shell-style wildcards for one path component, as fnmatch with no flags:
/// `*` any run of characters, `?` one character, `[abc]`, `[a-z]` and `[!a]`
/// (or `[^a]`) one character from (or not from) a set. A `[` with no closing
/// `]` matches itself. Written out because Windows has no fnmatch.
enum Wildcard {
    static func matches(_ pattern: String, _ name: String, ignoreCase: Bool = false) -> Bool {
        let p = Array(ignoreCase ? pattern.lowercased() : pattern)
        let n = Array(ignoreCase ? name.lowercased() : name)
        var pi = 0, ni = 0
        var starP = -1, starN = 0
        while ni < n.count {
            if pi < p.count {
                switch p[pi] {
                case "*":
                    starP = pi; starN = ni; pi += 1
                    continue
                case "?":
                    pi += 1; ni += 1
                    continue
                case "[":
                    if let (hit, next) = matchSet(p, pi, n[ni]) {
                        if hit { pi = next; ni += 1; continue }
                    } else if n[ni] == "[" {
                        pi += 1; ni += 1; continue
                    }
                default:
                    if p[pi] == n[ni] { pi += 1; ni += 1; continue }
                }
            }
            // Mismatch: let the last * take one more character, if there was one.
            guard starP >= 0 else { return false }
            starN += 1; ni = starN; pi = starP + 1
        }
        while pi < p.count && p[pi] == "*" { pi += 1 }
        return pi == p.count
    }

    /// Matches `c` against the set starting at `p[start] == "["`. Returns
    /// whether it matched and the index after `]`, or nil if the set never closes.
    private static func matchSet(_ p: [Character], _ start: Int, _ c: Character) -> (Bool, Int)? {
        var i = start + 1
        var negate = false
        if i < p.count && (p[i] == "!" || p[i] == "^") { negate = true; i += 1 }
        var hit = false
        var first = true
        while i < p.count {
            if p[i] == "]" && !first { return (hit != negate, i + 1) }
            first = false
            if i + 2 < p.count && p[i + 1] == "-" && p[i + 2] != "]" {
                if p[i] <= c && c <= p[i + 2] { hit = true }
                i += 3
            } else {
                if p[i] == c { hit = true }
                i += 1
            }
        }
        return nil
    }
}

enum Version {
    /// Numeric pieces of a version string: "2024.2", "1.9.23", "30.0.3".
    static func parts(_ s: String) -> [Int] {
        s.split(whereSeparator: { !$0.isNumber }).compactMap { Int($0) }
    }

    static func less(_ a: String, _ b: String) -> Bool {
        let pa = parts(a), pb = parts(b)
        for i in 0..<max(pa.count, pb.count) {
            let x = i < pa.count ? pa[i] : 0
            let y = i < pb.count ? pb[i] : 0
            if x != y { return x < y }
        }
        return false
    }
}

enum ListFormat {
    /// "a", "a and b", "a, b and c"
    static func join(_ items: [String]) -> String {
        switch items.count {
        case 0: return ""
        case 1: return items[0]
        default: return items.dropLast().joined(separator: ", ") + " and " + items.last!
        }
    }
}
