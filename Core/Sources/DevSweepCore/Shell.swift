import Foundation

public struct ShellResult: Sendable {
    public var status: Int32
    public var stdout: String
    public var stderr: String
    public var ok: Bool { status == 0 }
}

/// Runs command-line tools. A GUI app doesn't inherit the shell's PATH, so
/// tools are located explicitly and children get a PATH with the usual
/// package-manager locations.
public enum Shell {
    static let searchPaths: [String] = {
        #if os(Windows)
        // Windows apps do inherit PATH; it already lists npm, Scoop and friends.
        let path = ProcessInfo.processInfo.environment["Path"] ?? ProcessInfo.processInfo.environment["PATH"] ?? ""
        return path.split(separator: ";").map(String.init).filter { !$0.isEmpty }
        #else
        // Per-user installers (uv, bun, deno, mise, rustup) put tools in the home folder.
        let home = FileManager.default.homeDirectoryForCurrentUser.path
        return ["/opt/homebrew/bin", "/usr/local/bin", "/usr/bin", "/bin", "/usr/sbin", "/sbin"]
            + [".local/bin", ".bun/bin", ".deno/bin", ".cargo/bin"].map { "\(home)/\($0)" }
        #endif
    }()

    static var childPATH: String {
        #if os(Windows)
        searchPaths.joined(separator: ";")
        #else
        searchPaths.joined(separator: ":")
        #endif
    }

    /// File endings Windows tries when a command is named without one.
    static let executableExtensions: [String] = {
        #if os(Windows)
        let ext = ProcessInfo.processInfo.environment["PATHEXT"] ?? ".COM;.EXE;.BAT;.CMD"
        return ext.split(separator: ";").map { $0.lowercased() }
        #else
        return [""]
        #endif
    }()

    private static let lock = NSLock()
    private static var cache: [String: String] = [:]

    public static func locate(_ tool: String) -> String? {
        if tool.hasPrefix("/") || (tool.count > 2 && Array(tool)[1] == ":") {
            return FS.fileExists(tool) && FileManager.default.isExecutableFile(atPath: tool) ? tool : nil
        }
        lock.lock(); defer { lock.unlock() }
        if let hit = cache[tool] { return hit }
        for dir in searchPaths {
            for ext in executableExtensions {
                let candidate = "\(dir)/\(tool)\(ext)"
                // Foundation on Windows calls missing files executable, so check it's there.
                if FS.fileExists(candidate) && FileManager.default.isExecutableFile(atPath: candidate) {
                    cache[tool] = candidate
                    return candidate
                }
            }
        }
        return nil
    }

    @discardableResult
    public static func run(_ args: [String], env extra: [String: String] = [:], timeout: TimeInterval = 120) -> ShellResult {
        guard let tool = args.first, let exe = locate(tool) else {
            return ShellResult(status: 127, stdout: "", stderr: "\(args.first ?? "") not found")
        }
        let p = Process()
        p.executableURL = URL(fileURLWithPath: exe)
        p.arguments = Array(args.dropFirst())
        #if os(Windows)
        // npm, pnpm and friends are batch files, which only cmd can start.
        let lower = exe.lowercased()
        if lower.hasSuffix(".cmd") || lower.hasSuffix(".bat") {
            let comspec = ProcessInfo.processInfo.environment["ComSpec"] ?? "C:\\Windows\\System32\\cmd.exe"
            p.executableURL = URL(fileURLWithPath: comspec)
            p.arguments = ["/d", "/s", "/c", exe] + Array(args.dropFirst())
        }
        #endif
        var env = ProcessInfo.processInfo.environment
        #if !os(Windows)
        env["PATH"] = childPATH
        #endif
        env.merge(extra) { _, new in new }
        p.environment = env
        let out = Pipe(), err = Pipe()
        p.standardOutput = out
        p.standardError = err
        p.standardInput = FileHandle.nullDevice

        // Read pipes concurrently so large output can't deadlock the child.
        var outData = Data(), errData = Data()
        let group = DispatchGroup()
        group.enter()
        DispatchQueue.global().async { outData = out.fileHandleForReading.readDataToEndOfFile(); group.leave() }
        group.enter()
        DispatchQueue.global().async { errData = err.fileHandleForReading.readDataToEndOfFile(); group.leave() }

        do { try p.run() } catch {
            return ShellResult(status: 126, stdout: "", stderr: error.localizedDescription)
        }
        let deadline = DispatchTime.now() + timeout
        DispatchQueue.global().asyncAfter(deadline: deadline) { if p.isRunning { p.terminate() } }
        p.waitUntilExit()
        group.wait()
        return ShellResult(status: p.terminationStatus,
                           stdout: String(decoding: outData, as: UTF8.self),
                           stderr: String(decoding: errData, as: UTF8.self))
    }
}
