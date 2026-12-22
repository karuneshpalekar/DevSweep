import Foundation

/// One of macOS's own protections, and whether it's on. DevSweep only reads
/// the setting; turning one on is always done by the user, in System Settings.
public struct MacSecurityCheck: Codable, Hashable, Sendable, Identifiable {
    public enum Kind: String, Codable, Sendable, CaseIterable {
        case fileVault, firewall, gatekeeper, systemIntegrity
    }
    public enum State: String, Codable, Sendable { case on, off, unknown }

    public static let idPrefix = "mac-security:"

    public var id: String { Self.idPrefix + kind.rawValue }
    public var kind: Kind
    public var state: State
    public var title: String
    public var summary: String
    public var why: String
    public var whatToDo: String
    /// The command whose answer this is, so anyone can check it themselves.
    public var command: String
    /// Opens the right page of System Settings, when there is one.
    public var settingsURL: String?

    /// Off and worth acting on. The firewall is off on every new Mac, so it's
    /// shown as a suggestion and never counted as a problem.
    public var needsAttention: Bool { state == .off && kind != .firewall }

    public var status: String {
        switch state {
        case .on: return "On"
        case .off: return kind == .firewall ? "Off, optional" : "Off"
        case .unknown: return "Couldn't check"
        }
    }

    public init(_ kind: Kind, _ state: State) {
        self.kind = kind
        self.state = state
        title = Self.title(kind)
        let privacy = "x-apple.systempreferences:com.apple.settings.PrivacySecurity.extension"
        let whenOff: String
        switch kind {
        case .fileVault:
            summary = "Encrypts everything on this Mac's disk"
            why = "Without it, someone who takes your Mac may be able to read its files, including source code, keys and saved sessions, without your password."
            whenOff = "In System Settings, open Privacy & Security, then FileVault, and turn it on. Keep the recovery key somewhere other than this Mac: without it and your password, the files can't be recovered."
            command = "fdesetup status"
            settingsURL = privacy + "?FileVault"
        case .firewall:
            summary = "Blocks unexpected connections from other devices"
            why = "It matters most on public or shared Wi-Fi, where others could reach dev servers and databases listening on your network. macOS ships with it off."
            whenOff = "In System Settings, open Network, then Firewall, and turn it on. macOS may then ask whether apps such as Node.js can accept connections; allow the ones you test from your phone."
            command = "/usr/libexec/ApplicationFirewall/socketfilterfw --getglobalstate"
            settingsURL = "x-apple.systempreferences:com.apple.Network-Settings.extension?Firewall"
        case .gatekeeper:
            summary = "Checks downloaded apps before they first open"
            why = "With it off, a downloaded app opens without macOS checking who made it or whether it's known malware."
            whenOff = "In System Settings, open Privacy & Security, scroll to Security, and choose to allow apps from the App Store and known developers instead of anywhere."
            command = "spctl --status"
            settingsURL = privacy + "?Security"
        case .systemIntegrity:
            summary = "Stops software from changing macOS itself"
            why = "With it off, anything running as an administrator can change protected parts of macOS and hide there."
            whenOff = "It can only be turned on from Recovery. Shut down, start up in Recovery (on Apple silicon, hold the power button; on Intel, hold Command-R), open Utilities, Terminal, type csrutil enable, then restart. If you turned it off on purpose for a tool, check whether that tool still needs it."
            command = "csrutil status"
            settingsURL = nil
        }
        switch state {
        case .on: whatToDo = "Nothing to do."
        case .off: whatToDo = whenOff
        case .unknown: whatToDo = "macOS didn't give a clear answer, so DevSweep won't guess. Run the command below in Terminal to see what it says."
        }
    }

    public static func title(_ kind: Kind) -> String {
        switch kind {
        case .fileVault: return "FileVault"
        case .firewall: return "Firewall"
        case .gatekeeper: return "Gatekeeper"
        case .systemIntegrity: return "System Integrity Protection"
        }
    }
}

public enum MacSecurity {
    /// Asks macOS about each protection. Read-only, and none needs a password.
    public static func scan() -> [MacSecurityCheck] {
        #if os(macOS)
        return MacSecurityCheck.Kind.allCases.map { kind in
            let command = MacSecurityCheck(kind, .unknown).command.split(separator: " ").map(String.init)
            let r = Shell.run(command, timeout: 10)
            // spctl answers on either stream, depending on the macOS version.
            return MacSecurityCheck(kind, state(kind, r.stdout + "\n" + r.stderr))
        }
        #else
        return []
        #endif
    }

    /// Reads a tool's answer. Anything unfamiliar is `unknown`, never a guess.
    static func state(_ kind: MacSecurityCheck.Kind, _ output: String) -> MacSecurityCheck.State {
        let text = output.lowercased()
        func pick(on: [String], off: [String]) -> MacSecurityCheck.State {
            let isOn = on.contains { text.contains($0) }, isOff = off.contains { text.contains($0) }
            return isOn == isOff ? .unknown : (isOn ? .on : .off)
        }
        switch kind {
        case .fileVault: return pick(on: ["filevault is on"], off: ["filevault is off"])
        // 1 is on, 2 is on and blocking all incoming connections.
        case .firewall: return pick(on: ["state = 1", "state = 2"], off: ["state = 0"])
        case .gatekeeper: return pick(on: ["assessments enabled"], off: ["assessments disabled"])
        // "unknown (Custom Configuration)" lists parts as enabled and disabled.
        case .systemIntegrity: return pick(on: ["protection status: enabled"], off: ["protection status: disabled"])
        }
    }
}
