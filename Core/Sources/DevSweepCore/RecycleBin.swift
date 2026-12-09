import Foundation
#if os(Windows)
import WinSDK
#endif

/// The Windows Recycle Bin, and the Windows way of telling whether a folder is
/// in use. Each item moved there becomes two files in
/// `<drive>:\$Recycle.Bin\<user SID>`: `$R…` holds the item and `$I…` records
/// where it came from. DevSweep finds the `$R` copy so History can put it back.
public enum RecycleBin {
    /// The original path and deletion date recorded in a `$I` file, or nil if
    /// it isn't one. Version 1 (Windows Vista to 8.1) has a fixed 260-character
    /// path; version 2 (Windows 10 and later) gives the length first.
    public static func parseIndex(_ data: Data) -> (path: String, deleted: Date)? {
        guard data.count >= 24 else { return nil }
        func int64(_ at: Int) -> Int64 {
            data.subdata(in: at..<at + 8).withUnsafeBytes { $0.loadUnaligned(as: Int64.self) }.littleEndian
        }
        let version = int64(0)
        let filetime = int64(16)
        // FILETIME counts 100 ns steps from 1601-01-01.
        let deleted = Date(timeIntervalSince1970: Double(filetime) / 10_000_000 - 11_644_473_600)
        let start: Int, chars: Int
        switch version {
        case 1:
            start = 24; chars = 260
        case 2:
            guard data.count >= 28 else { return nil }
            let n = data.subdata(in: 24..<28).withUnsafeBytes { $0.loadUnaligned(as: UInt32.self) }.littleEndian
            start = 28; chars = Int(n)
        default:
            return nil
        }
        guard chars > 0, data.count >= start + chars * 2 else { return nil }
        let units = data.subdata(in: start..<start + chars * 2).withUnsafeBytes {
            Array($0.bindMemory(to: UInt16.self)).map(UInt16.init(littleEndian:))
        }
        let path = String(decoding: units.prefix { $0 != 0 }, as: UTF16.self)
        return path.isEmpty ? nil : (path, deleted)
    }

    /// The `$R` item a `$I` file belongs to.
    static func itemPath(forIndex index: URL) -> URL {
        let name = index.lastPathComponent
        return index.deletingLastPathComponent().appendingPathComponent("$R" + name.dropFirst(2))
    }

    /// The `$I` file that goes with a `$R` item, if `url` is one.
    static func indexPath(forItem item: URL) -> URL? {
        let name = item.lastPathComponent
        guard name.hasPrefix("$R") else { return nil }
        return item.deletingLastPathComponent().appendingPathComponent("$I" + name.dropFirst(2))
    }

    /// In `bins` (each user's `$Recycle.Bin\<SID>` folder), the newest `$R` item
    /// whose `$I` file says it came from `original`, removed at or after `since`.
    static func find(original: String, since: Date, in bins: [URL]) -> URL? {
        let wanted = Safety.comparable(original, .windows)
        var best: (URL, Date)?
        for bin in bins {
            for index in FS.children(bin) where index.lastPathComponent.hasPrefix("$I") {
                guard let data = try? Data(contentsOf: index), let info = parseIndex(data),
                      Safety.comparable(info.path, .windows) == wanted,
                      info.deleted >= since.addingTimeInterval(-2) else { continue }
                if best == nil || info.deleted > best!.1 { best = (itemPath(forIndex: index), info.deleted) }
            }
        }
        return best?.0
    }

    #if os(Windows)
    /// The Recycle Bin folders this user can read on the drive holding `url`.
    static func bins(for url: URL) -> [URL] {
        let native = FS.nativePath(url)
        guard native.count >= 2, Array(native)[1] == ":" else { return [] }
        let root = URL(fileURLWithPath: String(native.prefix(2)) + "\\$Recycle.Bin")
        return FS.children(root).filter { (try? FileManager.default.contentsOfDirectory(atPath: $0.path)) != nil }
    }

    /// Moves `url` to the Recycle Bin and returns where it landed, or nil if
    /// it's there but couldn't be found again (then it can only be restored
    /// from the Recycle Bin itself).
    public static func move(_ url: URL) throws -> URL? {
        let started = Date()
        let native = FS.nativePath(url)
        // pFrom is a list of paths ending in an extra null.
        var from = Array(native.utf16) + [0, 0]
        let result: Int32 = from.withUnsafeMutableBufferPointer { buffer in
            var op = SHFILEOPSTRUCTW()
            op.wFunc = UINT(FO_DELETE)
            op.pFrom = UnsafePointer(buffer.baseAddress)
            op.fFlags = FILEOP_FLAGS(FOF_ALLOWUNDO | FOF_NOCONFIRMATION | FOF_SILENT | FOF_NOERRORUI)
            return SHFileOperationW(&op)
        }
        guard result == 0 else {
            throw CocoaError(.fileWriteUnknown, userInfo: [NSFilePathErrorKey: url.path,
                                                           NSLocalizedDescriptionKey: "Windows couldn't move \(native) to the Recycle Bin (error \(result))."])
        }
        return find(original: native, since: started, in: bins(for: url))
    }
    #endif

    /// Windows won't rename a folder while a program has a file in it open, so
    /// renaming is the in-use check there. Moves `url` to a hidden sibling
    /// name and returns it; the caller removes that or moves it back.
    public static func stageForRemoval(_ url: URL) throws -> URL {
        let staged = url.deletingLastPathComponent()
            .appendingPathComponent(".\(url.lastPathComponent).devsweep-\(UUID().uuidString.prefix(8))")
        do {
            try FileManager.default.moveItem(at: url, to: staged)
        } catch {
            throw SafetyError.inUse(url.path, ["Another program"])
        }
        return staged
    }
}
