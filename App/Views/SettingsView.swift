import AppKit
import DevSweepCore
import SwiftUI

enum AppearanceMode: String, CaseIterable, Identifiable {
    case system, light, dark

    var id: String { rawValue }

    var title: String {
        switch self {
        case .system: return "Match System"
        case .light: return "Light"
        case .dark: return "Dark"
        }
    }

    static let storageKey = "appearance"

    static var current: AppearanceMode {
        AppearanceMode(rawValue: UserDefaults.standard.string(forKey: storageKey) ?? "") ?? .system
    }

    /// Applies to every window, including the menu bar popover.
    @MainActor
    func apply() {
        switch self {
        case .system: NSApp.appearance = nil
        case .light: NSApp.appearance = NSAppearance(named: .aqua)
        case .dark: NSApp.appearance = NSAppearance(named: .darkAqua)
        }
    }
}

extension AppearanceMode {
    var symbol: String {
        switch self {
        case .system: return "circle.lefthalf.filled"
        case .light: return "sun.max"
        case .dark: return "moon"
        }
    }
}

/// Always-visible System / Light / Dark switch for the sidebar.
@MainActor
struct AppearanceToggle: View {
    @AppStorage(AppearanceMode.storageKey) private var appearance = AppearanceMode.system.rawValue

    var body: some View {
        Picker("Appearance", selection: $appearance) {
            ForEach(AppearanceMode.allCases) { mode in
                Image(systemName: mode.symbol)
                    .help(mode.title)
                    .accessibilityLabel(mode.title)
                    .tag(mode.rawValue)
            }
        }
        .pickerStyle(.segmented)
        .labelsHidden()
        .onChange(of: appearance) { _, new in
            (AppearanceMode(rawValue: new) ?? .system).apply()
        }
    }
}

/// Settings, inline in the main window: one page, sections in order.
@MainActor
struct SettingsView: View {
    var body: some View {
        Form {
            GeneralSettings()
            UpdateSettings()
            ScanSettings()
            GitHubSettings()
            FolderSettings()
            ExcludedFolderSettings()
            IgnoredSettings()
            AgentSkillSettings()
            PermissionSettings()
            TroubleshootingSettings()
        }
        .formStyle(.grouped)
        .modifier(FadeIn())
        .navigationTitle("Settings")
        .navigationSubtitle("General")
    }
}

@MainActor
struct GeneralSettings: View {
    @AppStorage(AppearanceMode.storageKey) private var appearance = AppearanceMode.system.rawValue

    var body: some View {
        Section("Appearance") {
            Picker("Appearance", selection: $appearance) {
                ForEach(AppearanceMode.allCases) { Text($0.title).tag($0.rawValue) }
            }
            .pickerStyle(.segmented)
        }
        .onChange(of: appearance) { _, new in
            (AppearanceMode(rawValue: new) ?? .system).apply()
        }
    }
}

/// The update check and its one setting.
@MainActor
struct UpdateSettings: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        Section {
            LabeledContent("Installed", value: "DevSweep \(AppModel.currentVersion) (beta)")
            Toggle("Check for updates automatically", isOn: Binding(
                get: { model.autoUpdateCheck }, set: { model.setAutoUpdateCheck($0) }))
            HStack {
                Button("Check now") { model.checkForUpdate(manual: true) }.disabled(model.isCheckingUpdate)
                if model.isCheckingUpdate { ProgressView().controlSize(.small) }
                if let status = model.updateStatus { Text(status).foregroundStyle(.secondary) }
                Spacer()
                if model.update != nil {
                    Button(model.installedViaHomebrew ? "Update with Homebrew" : "Get the update") { model.installUpdate() }
                        .buttonStyle(.borderedProminent)
                }
            }
        } header: {
            Text("Updates")
        } footer: {
            Text("Asks GitHub for the latest release, about once a day. Nothing about your Mac is sent."
                 + (model.installedViaHomebrew ? " Installed with Homebrew, so updates run `brew upgrade --cask devsweep`." : ""))
                .frame(maxWidth: .infinity, alignment: .leading)
        }
    }
}

/// Open at login, scheduled scans and alerts.
@MainActor
struct ScanSettings: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        Group {
            Section {
                Toggle("Open DevSweep at login, in the menu bar", isOn: Binding(
                    get: { model.loginState == .on || model.loginState == .needsApproval },
                    set: { model.setLoginItem($0) }))
                if model.loginState == .needsApproval {
                    HStack {
                        Text("macOS needs your approval.").foregroundStyle(.orange)
                        Button("Open Login Items") { LoginItem.openSettings() }.controlSize(.small)
                    }
                    .font(.callout)
                }
            } header: {
                Text("Open at login")
            } footer: {
                Text("Scheduled scans and alerts only run while DevSweep is open. Opening it at login keeps it in the menu bar.")
                    .frame(maxWidth: .infinity, alignment: .leading)
            }

            Section {
                Toggle("Scan on a schedule", isOn: schedule(\.enabled))
                if model.schedule.enabled {
                    Picker("Repeat", selection: schedule(\.frequency)) {
                        ForEach(ScanSchedule.Frequency.allCases) { Text($0.title).tag($0) }
                    }
                    if model.schedule.frequency == .weekly {
                        Picker("Day", selection: schedule(\.weekday)) {
                            ForEach(1...7, id: \.self) { Text(ScanSchedule.weekdayNames[$0 - 1]).tag($0) }
                        }
                    }
                    Picker("Time", selection: schedule(\.hour)) {
                        ForEach(0..<24, id: \.self) { Text(String(format: "%02d:00", $0)).tag($0) }
                    }
                    if let next = model.nextScanText { LabeledContent("Next scan", value: next) }
                }
            } header: {
                Text("Scheduled scans")
            } footer: {
                Text("Scans are read-only, like every scan. Nothing is cleaned until you review and confirm. A Mac that was asleep at the scheduled time scans when it wakes.")
                    .frame(maxWidth: .infinity, alignment: .leading)
            }

            Section("Alert me when") {
                Toggle(isOn: alerts(\.diskEnabled)) {
                    HStack(spacing: 4) {
                        Text("The disk is more than")
                        Picker("", selection: alerts(\.diskPercent)) {
                            ForEach([70, 75, 80, 85, 90, 95], id: \.self) { Text("\($0)%").tag($0) }
                        }
                        .labelsHidden().fixedSize()
                        Text("full")
                    }
                }
                Toggle(isOn: alerts(\.growthEnabled)) {
                    HStack(spacing: 4) {
                        Text("Something grows by more than")
                        Picker("", selection: alerts(\.growthGB)) {
                            ForEach([1, 2, 5, 10], id: \.self) { Text("\($0) GB").tag($0) }
                        }
                        .labelsHidden().fixedSize()
                        Text("in a week")
                    }
                }
                Toggle("A tool I use reaches end of life", isOn: alerts(\.endOfLifeEnabled))
                Toggle("A new file that looks like a secret appears", isOn: alerts(\.secretsEnabled))
                HStack {
                    Button("Send a test notification") { model.sendTestNotification() }
                    if model.notificationsStatus == .denied {
                        Text("Notifications are off for DevSweep.").font(.callout).foregroundStyle(.orange)
                        Button("Open Notification settings") { Notifier.openNotificationSettings() }.controlSize(.small)
                    }
                }
            }
        }
        .task { await model.refreshNotificationStatus() }
    }

    private func schedule<V>(_ key: WritableKeyPath<ScanSchedule, V>) -> Binding<V> {
        Binding(get: { model.schedule[keyPath: key] }, set: { v in
            var s = model.schedule
            s[keyPath: key] = v
            model.setSchedule(s)
        })
    }

    private func alerts<V>(_ key: WritableKeyPath<AlertSettings, V>) -> Binding<V> {
        Binding(get: { model.alertSettings[keyPath: key] }, set: { v in
            var a = model.alertSettings
            a[keyPath: key] = v
            model.setAlertSettings(a)
        })
    }
}

/// GitHub accounts known to `gh`, each with the commit identity written into its clones.
@MainActor
struct GitHubSettings: View {
    @Environment(AppModel.self) private var model
    @State private var showAddAccount = false

    var body: some View {
        Group {
            Section {
                if model.githubAccounts.isEmpty { GitHubSetupCard { showAddAccount = true } }
                ForEach(model.githubAccounts) { account in
                    AccountCard(account: account, summary: model.accountSummaries.first { $0.login == account.login })
                }
                HStack {
                    Button("Add account…") { showAddAccount = true }
                    Button("Refresh") { model.refreshProjects() }
                }
            } header: {
                Text("GitHub accounts")
            } footer: {
                Text("Each account's name and email are written into the projects you download with it, so commits are attributed correctly whatever your global Git identity is.")
                    .frame(maxWidth: .infinity, alignment: .leading)
            }

            Section("Downloads") {
                LabeledContent("Downloads go to") {
                    HStack {
                        Text(model.projectsState.workspaceRoot).font(.callout.monospaced()).foregroundStyle(.secondary)
                        Button("Choose…") { chooseWorkspace() }
                    }
                }
            }
        }
        .task { if !model.hasLoadedProjects { model.refreshProjects() } }
        .sheet(isPresented: $showAddAccount) { AddAccountSheet() }
    }

    private func chooseWorkspace() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.canCreateDirectories = true
        panel.prompt = "Choose"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        let home = NSHomeDirectory()
        model.setWorkspaceRoot(url.path.hasPrefix(home) ? "~" + url.path.dropFirst(home.count) : url.path)
    }
}

@MainActor
struct FolderSettings: View {
    @Environment(AppModel.self) private var model
    @State private var folders: [String] = AppSettings.projectFolders ?? RuleLoader.defaultProjectRoots

    var body: some View {
        let states: [String: FolderState] = folderStates
        let unique: [String] = FolderState.dedupe(folders)
        let present: [String] = unique.filter { states[$0] != .missing }
        let missing: [String] = unique.filter { states[$0] == .missing }
        Section {
            if present.isEmpty {
                Text("None of these folders are on this Mac. Add the folder you keep your projects in.")
                    .foregroundStyle(.secondary)
            }
            ForEach(present, id: \.self) { f in
                let denied: Bool = states[f] == .denied
                HStack {
                    Image(systemName: denied ? "lock.fill" : "folder")
                        .foregroundStyle(denied ? Color.orange : Color.secondary)
                    Text(f)
                    if denied {
                        Text("macOS isn't letting DevSweep look inside").font(.caption).foregroundStyle(.orange)
                        Button("Allow access") { FullDiskAccess.openSettings() }.controlSize(.small)
                    }
                    Spacer()
                    removeButton(f)
                }
            }
            if !missing.isEmpty {
                DisclosureGroup(missingTitle(missing.count)) {
                    ForEach(missing, id: \.self) { f in
                        HStack {
                            Image(systemName: "folder").foregroundStyle(.tertiary)
                            Text(f).foregroundStyle(.secondary)
                            Spacer()
                            removeButton(f)
                        }
                    }
                    Text("These are common names for project folders. DevSweep skips any that don't exist, so they do no harm.")
                        .font(.caption).foregroundStyle(.secondary)
                }
            }
            HStack {
                Button("Add folder…") { add() }
                Button("Restore defaults") { save(RuleLoader.defaultProjectRoots, isDefault: true) }
            }
        } header: {
            Text("Project folders")
        } footer: {
            Text("DevSweep looks for idle projects in these folders. Only node_modules, virtual environments and Pods are suggested, and only in projects untouched for 30 days.")
                .frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    private var folderStates: [String: FolderState] {
        var out: [String: FolderState] = [:]
        for f in folders { out[f] = FolderState.of(URL(fileURLWithPath: (f as NSString).expandingTildeInPath)) }
        return out
    }

    private func missingTitle(_ n: Int) -> String {
        n == 1 ? "1 suggested folder isn't on this Mac" : "\(n) suggested folders aren't on this Mac"
    }

    private func removeButton(_ f: String) -> some View {
        Button { save(folders.filter { $0 != f }, isDefault: false) } label: { Image(systemName: "minus.circle") }
            .buttonStyle(.borderless)
            .accessibilityLabel("Remove \(f)")
    }

    private func add() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.allowsMultipleSelection = true
        panel.prompt = "Add"
        guard panel.runModal() == .OK else { return }
        let home = NSHomeDirectory()
        let added = panel.urls.map { $0.path.hasPrefix(home) ? "~" + $0.path.dropFirst(home.count) : $0.path }
        save(folders + added.filter { !folders.contains($0) }, isDefault: false)
    }

    private func save(_ list: [String], isDefault: Bool) {
        folders = list
        AppSettings.projectFolders = isDefault ? nil : list
        model.scan()
    }
}

/// Folders left out of every scan: rules, idle projects and the Projects list.
/// Saved in a file in Core, so the devsweep command line honours it too.
@MainActor
struct ExcludedFolderSettings: View {
    @Environment(AppModel.self) private var model
    @State private var store = ExcludedFolders()
    @State private var folders: [String] = ExcludedFolders().folders

    var body: some View {
        Section {
            if folders.isEmpty {
                Text("None. Add a folder to keep DevSweep out of it, such as a client's work or a drive you manage yourself.")
                    .foregroundStyle(.secondary)
            }
            ForEach(folders, id: \.self) { f in
                HStack {
                    Image(systemName: "eye.slash").foregroundStyle(.secondary)
                    Text(f)
                    Spacer()
                    Button {
                        store.remove(f)
                        folders = store.folders
                        rescan()
                    } label: { Image(systemName: "minus.circle") }
                        .buttonStyle(.borderless)
                        .accessibilityLabel("Stop excluding \(f)")
                }
            }
            Button("Add folder…") { add() }
        } header: {
            Text("Folders DevSweep never scans")
        } footer: {
            Text("Nothing inside these folders is listed, measured or cleaned, and Projects doesn't look in them.")
                .frame(maxWidth: .infinity, alignment: .leading)
        }
    }

    private func add() {
        let panel = NSOpenPanel()
        panel.canChooseDirectories = true
        panel.canChooseFiles = false
        panel.allowsMultipleSelection = true
        panel.prompt = "Exclude"
        guard panel.runModal() == .OK else { return }
        let home = NSHomeDirectory()
        for url in panel.urls {
            store.add(url.path.hasPrefix(home) ? "~" + url.path.dropFirst(home.count) : url.path)
        }
        folders = store.folders
        rescan()
    }

    private func rescan() {
        model.scan()
        model.refreshProjects()
    }
}

@MainActor
struct IgnoredSettings: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        Section {
            if model.ignoredIDs.isEmpty {
                Text("Nothing ignored. Items you choose to always ignore show up here, so you can bring them back.")
                    .foregroundStyle(.secondary)
            } else {
                ForEach(model.ignoredItems) { IgnoredRow(item: $0) }
            }
        } header: {
            Text("Ignored items")
        } footer: {
            if !model.ignoredIDs.isEmpty { Text("These are left out of every scan.").frame(maxWidth: .infinity, alignment: .leading) }
        }
    }
}

/// Lets Claude Code and Codex run DevSweep's read-only checks.
@MainActor
struct AgentSkillSettings: View {
    @State private var states: [AgentSkill.Agent: AgentSkill.State] = [:]
    @State private var problem: String?

    var body: some View {
        Section {
            ForEach(AgentSkill.Agent.allCases) { agent in
                let state = states[agent] ?? .notInstalled
                LabeledContent {
                    switch state {
                    case .notInstalled: Button("Add") { change { try AgentSkill.install(agent) } }
                    case .installed: Button("Remove") { change { try AgentSkill.remove(agent) } }
                    case .outdated:
                        HStack {
                            Button("Update") { change { try AgentSkill.install(agent) } }
                            Button("Remove") { change { try AgentSkill.remove(agent) } }
                        }
                    case .notOurs: EmptyView()
                    }
                } label: {
                    Text(agent.title)
                    Text(detail(agent, state))
                }
            }
            if let problem { Text(problem).foregroundStyle(.red) }
        } header: {
            Text("AI coding agents")
        } footer: {
            Text("Adds a skill so you can ask “what's filling up my disk?” and get DevSweep's answer. It covers DevSweep's read-only checks and tells agents to leave cleaning to you, here.")
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        .onAppear(perform: refresh)
    }

    private func detail(_ agent: AgentSkill.Agent, _ state: AgentSkill.State) -> String {
        let path = FS_abbreviate(AgentSkill.file(agent).path)
        switch state {
        case .notInstalled: return "Not added"
        case .installed: return "Added at \(path)"
        case .outdated: return "Different from this version's, at \(path)"
        case .notOurs: return "You already have another skill at \(path)"
        }
    }

    private func change(_ body: () throws -> Void) {
        do { try body(); problem = nil } catch { problem = error.localizedDescription }
        refresh()
    }

    private func refresh() {
        for a in AgentSkill.Agent.allCases { states[a] = AgentSkill.state(a) }
    }
}

@MainActor
struct PermissionSettings: View {
    @State private var granted = FullDiskAccess.isGranted

    var body: some View {
        Section {
            HStack(spacing: 10) {
                Image(systemName: granted ? "checkmark.shield.fill" : "lock.shield")
                    .font(.title).foregroundStyle(granted ? .green : .orange)
                VStack(alignment: .leading, spacing: 2) {
                    Text(granted ? "Full Disk Access is on" : "Full Disk Access is off").font(.headline)
                    Text(granted ? "DevSweep can check every folder it needs, without prompts."
                                 : "macOS asks before DevSweep looks in some folders, and a few leftovers may be missed.")
                        .foregroundStyle(.secondary)
                }
                Spacer()
                Button(granted ? "Open Privacy settings" : "Turn on Full Disk Access") { FullDiskAccess.openSettings() }
            }
        } header: {
            Text("Permissions and privacy")
        } footer: {
            Text("DevSweep never sends anything about your Mac anywhere. The only network requests are for public support dates from endoflife.date and, unless you turn it off in Updates, the latest release from GitHub. Neither sends anything about your Mac.")
                .frame(maxWidth: .infinity, alignment: .leading)
        }
        .onAppear { granted = FullDiskAccess.isGranted }
        .onReceive(NotificationCenter.default.publisher(for: NSApplication.didBecomeActiveNotification)) { _ in
            granted = FullDiskAccess.isGranted
        }
    }
}


/// Lets someone send what their last scan did, without file names.
@MainActor
struct TroubleshootingSettings: View {
    @Environment(AppModel.self) private var model
    @State private var copied = false

    var body: some View {
        Section {
            if let r = model.lastScanReport {
                LabeledContent("Last scan", value: r.summary)
            }
            HStack {
                Button(copied ? "Copied" : "Copy scan report") {
                    NSPasteboard.general.clearContents()
                    NSPasteboard.general.setString(model.scanReportText(), forType: .string)
                    copied = true
                    Task { try? await Task.sleep(nanoseconds: 2_000_000_000); copied = false }
                }
                .disabled(model.lastScanReport == nil)
                if model.lastScanReport == nil { Text("Run a scan first.").foregroundStyle(.secondary) }
            }
        } header: {
            Text("Troubleshooting")
        } footer: {
            Text("The report lists each check, how long it took and what it found, which folders macOS blocked, and your macOS version. It has no file or project names. Paste it into an email or a GitHub issue.")
                .frame(maxWidth: .infinity, alignment: .leading)
        }
    }
}
