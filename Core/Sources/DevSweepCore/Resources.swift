import Foundation

/// Files that ship with DevSweep: the rule packs.
enum Resources {
    static func url(_ name: String) -> URL? {
        // The command-line tool inside DevSweep.app (Contents/Helpers) shares the
        // app's copy. `Bundle.module` doesn't look there, and stops the program
        // when it finds nothing, so this comes first.
        if let exe = Bundle.main.executableURL?.resolvingSymlinksInPath() {
            let app = exe.deletingLastPathComponent().deletingLastPathComponent()
                .appendingPathComponent("Resources/DevSweepCore_DevSweepCore.bundle")
            if let url = Bundle(url: app)?.url(forResource: name, withExtension: nil) { return url }
        }
        return Bundle.module.url(forResource: name, withExtension: nil)
    }
}
