import Foundation

extension Detectors {
    // MARK: - Old builds of AI command-line tools

    /// Claude Code, cursor-agent and the Copilot CLI update themselves by
    /// downloading each new build next to the old ones and pointing their
    /// command at it. Keeps the build the command points to and the newest
    /// other one (to go back to); the rest are offered, one item per tool.
    /// When it can't tell which build the command uses, it offers nothing.
    static func agentVersions(_ rule: Rule, _ ctx: ScanContext) -> [Candidate] {
        let spec = rule.detector
        guard let linkPath = spec.activeLink else { return [] }
        let keepOthers = spec.keep ?? 1
        let pattern = spec.pattern ?? #"^[0-9]+(\.[0-9]+)*([-+][0-9A-Za-z.-]+)?$"#
        guard let regex = try? NSRegularExpression(pattern: pattern) else { return [] }
        let link = FS.expand(linkPath, home: ctx.home)
        let command = link.lastPathComponent

        var out: [Candidate] = []
        for parentPattern in spec.parents ?? [] {
            for root in FS.glob(parentPattern, home: ctx.home, ignoreCase: ctx.platform.ignoresCase) where FS.isDirectory(root) {
                let builds = FS.children(root).filter { url in
                    let name = url.lastPathComponent
                    return regex.firstMatch(in: name, range: NSRange(name.startIndex..., in: name)) != nil
                }
                guard builds.count > keepOthers + 1, let active = activeBuild(link: link, among: builds) else { continue }
                let others = builds.filter { $0 != active }
                    .sorted { Version.less($1.lastPathComponent, $0.lastPathComponent) }
                let kept = Array(others.prefix(keepOthers))
                var old = Array(others.dropFirst(keepOthers))
                // A build still running in another terminal stays.
                let running = old.filter { b in ctx.processArgs.contains { $0.contains(b.path) } }
                old.removeAll { running.contains($0) }
                guard !old.isEmpty else { continue }

                let versions = old.map(\.lastPathComponent).sorted(by: Version.less)
                var checks: [Check] = [
                    .passed("\(command) uses \(active.lastPathComponent), which stays"),
                ]
                if !kept.isEmpty {
                    checks.append(.passed("\(ListFormat.join(kept.map(\.lastPathComponent))) also stay\(kept.count == 1 ? "s" : "") as a spare"))
                }
                if !running.isEmpty {
                    checks.append(.passed("\(ListFormat.join(running.map(\.lastPathComponent))) still running, so left alone"))
                }
                out.append(Candidate(
                    key: root.path, paths: old,
                    subtitle: "Versions \(ListFormat.join(versions))",
                    facts: ["versions": ListFormat.join(versions), "active": active.lastPathComponent,
                            "kept": ListFormat.join([active.lastPathComponent] + kept.map(\.lastPathComponent)),
                            "command": command],
                    checks: checks
                ))
            }
        }
        return out
    }

    /// The build `link` resolves to, following every link on the way. Nil
    /// when the command is missing or points somewhere else.
    static func activeBuild(link: URL, among builds: [URL]) -> URL? {
        guard (try? link.checkResourceIsReachable()) == true else { return nil }
        let target = link.resolvingSymlinksInPath().standardizedFileURL.path
        return builds.first { FS.isInside(target, $0.resolvingSymlinksInPath().standardizedFileURL.path) }
    }

    // MARK: - Android emulators

    /// One item per emulator nobody has started in `unusedDays`, judged by the
    /// newest file in its folder: the emulator writes to its disk images and
    /// snapshots every time it runs.
    static func androidEmulators(_ rule: Rule, _ ctx: ScanContext) -> [Candidate] {
        let spec = rule.detector
        let env = ProcessInfo.processInfo.environment
        let avdDir: URL
        if let p = spec.paths?.first { avdDir = FS.expand(p, home: ctx.home) }
        else { avdDir = env["ANDROID_AVD_HOME"].map { URL(fileURLWithPath: $0) } ?? ctx.home.appendingPathComponent(".android/avd") }
        let unusedDays = spec.unusedDays ?? 60
        let cutoff = Date().addingTimeInterval(-Double(unusedDays) * 86_400)

        // Each NAME.ini points at its folder with path=; usually NAME.avd next to it.
        var iniFor: [String: URL] = [:]
        for ini in FS.children(avdDir) where ini.pathExtension == "ini" {
            guard let text = try? String(contentsOf: ini, encoding: .utf8) else { continue }
            for line in text.split(separator: "\n") where line.hasPrefix("path=") {
                let p = String(line.dropFirst("path=".count)).trimmingCharacters(in: .whitespaces)
                iniFor[URL(fileURLWithPath: p).standardizedFileURL.path] = ini
            }
        }

        var out: [Candidate] = []
        for avd in FS.children(avdDir) where avd.pathExtension == "avd" && FS.isDirectory(avd) {
            // A running emulator holds .lock files in its folder.
            let locked = FS.children(avd).contains { $0.pathExtension == "lock" }
            guard !locked, let last = FS.newestModification(avd), last < cutoff else { continue }
            let name = avd.deletingPathExtension().lastPathComponent
            let ini = iniFor[avd.standardizedFileURL.path]
                ?? Optional(avdDir.appendingPathComponent(name + ".ini")).flatMap { FS.exists($0) ? $0 : nil }
            let config = (try? String(contentsOf: avd.appendingPathComponent("config.ini"), encoding: .utf8)) ?? ""
            var display = name.replacingOccurrences(of: "_", with: " ")
            var image = ""
            for line in config.split(separator: "\n") {
                let kv = line.split(separator: "=", maxSplits: 1).map { $0.trimmingCharacters(in: .whitespaces) }
                guard kv.count == 2 else { continue }
                if kv[0] == "avd.ini.displayname", !kv[1].isEmpty { display = kv[1] }
                if kv[0] == "image.sysdir.1" { image = kv[1] }
            }
            let days = Int(Date().timeIntervalSince(last) / 86_400)
            let ago = RelativeDateTimeFormatter().localizedString(for: last, relativeTo: Date())
            var checks: [Check] = [.passed("Not started for \(days) days (newest file in it is from \(ago))"),
                                   .passed("It isn't running")]
            if !image.isEmpty {
                let level = image.split(separator: "/").first(where: { $0.hasPrefix("android-") })
                    .map { $0.replacingOccurrences(of: "android-", with: "API ") }
                if let level { checks.append(.passed("Its system image (\(level)) stays installed")) }
            }
            out.append(Candidate(
                key: name, paths: [avd] + (ini.map { [$0] } ?? []),
                title: "Android emulator \(display)",
                subtitle: "Last used \(ago)",
                facts: ["name": display, "ago": ago, "days": String(days)],
                checks: checks
            ))
        }
        return out
    }
}
