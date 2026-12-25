import DevSweepCore
import SwiftUI

/// Kinds of things to clean, shown as filter chips instead of one sidebar
/// row per category.
enum CleanupKind: String, CaseIterable, Identifiable {
    case caches, oldVersions, largeFiles, docker, backups, leftovers, projectFiles

    var id: String { rawValue }

    var title: String {
        switch self {
        case .caches: return "Caches"
        case .oldVersions: return "Old and unused"
        case .largeFiles: return "Large files"
        case .docker: return "Docker"
        case .backups: return "Backups"
        case .leftovers: return "Leftovers"
        case .projectFiles: return "Project dependencies"
        }
    }

    static func of(_ f: Finding) -> CleanupKind {
        if f.ruleID == "chrome-profiles" { return .oldVersions }
        switch f.category {
        case .largeFiles: return .largeFiles
        case .docker: return .docker
        case .backups: return .backups
        case .packageCaches, .browsers, .aiModels: return .caches
        case .ideVersions:
            switch f.risk {
            case .rebuilds: return .caches
            case .leftover: return .leftovers
            default: return .oldVersions
            }
        case .android, .toolchains: return .oldVersions
        case .xcode: return f.risk == .rebuilds ? .caches : .oldVersions
        case .leftovers, .backgroundServices: return .leftovers
        case .projects: return .projectFiles
        }
    }
}

@MainActor
struct CleanUpView: View {
    @Environment(AppModel.self) private var model

    @State private var search = ""

    private var visible: [Finding] {
        model.findings.filter { f in
            (model.cleanupKind == nil || CleanupKind.of(f) == model.cleanupKind)
                && (search.isEmpty || f.title.localizedCaseInsensitiveContains(search)
                    || f.subtitle.localizedCaseInsensitiveContains(search))
        }
    }

    var body: some View {
        @Bindable var model = model
        let items = visible
        // A plain side panel instead of SwiftUI's .inspector: on macOS 14,
        // .inspector inside a NavigationSplitView crashes in NSToolbar
        // (registerSeparator) when it opens or the toolbar changes.
        //
        // The panel stays in the view tree and animates its width, so the list
        // resizes in step with it instead of jumping. It keeps showing the
        // last item while it closes, rather than going blank mid-slide.
        let isOpen = model.inspected != nil
        HStack(spacing: 0) {
            listColumn(items)
            Divider().opacity(isOpen ? 1 : 0)
            ZStack(alignment: .topLeading) {
                if let f = panelFinding {
                    InspectorView(finding: f)
                        .id(f.id)
                        .transition(.opacity)
                }
            }
            .frame(width: Self.panelWidth, alignment: .leading)
            .frame(width: isOpen ? Self.panelWidth : 0, alignment: .leading)
            .clipped()
            .background(.background.secondary)
            .opacity(isOpen ? 1 : 0)
        }
        .animation(Motion.panel, value: isOpen)
        .animation(Motion.swap, value: panelFinding?.id)
        .onChange(of: model.inspectedID, initial: true) { _, _ in
            if let f = model.inspected { panelFinding = f }
        }
        .navigationTitle("Clean up")
        .navigationSubtitle(subtitle)
    }

    private static let panelWidth: CGFloat = 344
    @State private var panelFinding: Finding?

    private func listColumn(_ items: [Finding]) -> some View {
        @Bindable var model = model
        return VStack(spacing: 0) {
            if model.hasScanned && !model.showingIgnored { filterBar; Divider() }
            if model.showingIgnored {
                IgnoredList()
            } else if !model.hasScanned {
                NotScannedView(title: "Not scanned yet", detail: "Scan to see what's safe to clean on this Mac. Nothing changes until you review and confirm.",
                               isWorking: model.isScanning, status: model.scanStatus) { model.scanEverything() }
                    .overlay(alignment: .bottom) { ScanStallHint().padding(20) }
            } else if items.isEmpty {
                ScrollView {
                    VStack(spacing: 20) {
                        ContentUnavailableView(model.findings.isEmpty ? "Nothing to clean" : "Nothing matches",
                                               systemImage: model.findings.isEmpty ? "checkmark.seal" : "line.3.horizontal.decrease.circle",
                                               description: Text(model.findings.isEmpty ? "DevSweep didn't find anything to clean. Every check below ran."
                                                                                          : "Try another filter or search."))
                            .frame(minHeight: 240)
                        if model.findings.isEmpty, let r = model.lastScanReport {
                            ScanSummaryView(report: r).frame(maxWidth: 560)
                        }
                    }
                    .padding(24)
                    .frame(maxWidth: .infinity)
                }
            } else {
                ScrollViewReader { proxy in
                List {
                    ForEach(Risk.allCases, id: \.self) { risk in
                        let group = items.filter { $0.risk == risk }
                        if !group.isEmpty {
                            Section {
                                ForEach(group) { f in
                                    FindingRow(finding: f)
                                        .listRowBackground(
                                            RoundedRectangle(cornerRadius: 6)
                                                .fill(model.inspectedID == f.id ? Color.accentColor.opacity(0.14) : .clear)
                                                .padding(.horizontal, 4)
                                        )
                                }
                            } header: {
                                groupHeader(risk, group)
                            }
                        }
                    }
                }
                .listStyle(.inset)
                // Opened from Home on one item: bring its row into view.
                // The list has to be laid out first, or the scroll is ignored.
                .task {
                    guard let id = model.inspectedID else { return }
                    try? await Task.sleep(for: .milliseconds(150))
                    proxy.scrollTo(id, anchor: .center)
                }
                }
            }
        }
        .safeAreaInset(edge: .bottom, spacing: 0) {
            VStack(spacing: 0) {
                if let f = model.justIgnored { ignoredBar(f) }
                if model.hasScanned && !model.findings.isEmpty && !model.showingIgnored { selectionBar }
            }
        }
        .onDisappear { model.justIgnored = nil; model.broughtBack = nil }
    }

    private var subtitle: String {
        if model.showingIgnored {
            let n = model.ignoredIDs.count
            return (n == 0 ? "Nothing ignored" : "\(n) item\(n == 1 ? "" : "s") ignored") + (model.isScanning ? " · scanning again" : "")
        }
        guard model.hasScanned else { return model.isScanning ? "Scanning · \(model.scanStatus)" : "Not scanned yet" }
        let list = model.findings
        if list.isEmpty { return model.isScanning ? "Scanning again…" : "Nothing to clean" }
        let size = list.reduce(0) { $0 + $1.size }
        return "\(list.count) item\(list.count == 1 ? "" : "s") · \(SizeFormat.string(size)) can be cleaned" + (model.isScanning ? " · scanning again" : "")
    }

    private var filterBar: some View {
        HStack(spacing: 12) {
            if !model.ignoredIDs.isEmpty {
                Button("\(model.ignoredIDs.count) ignored") { withAnimation(Motion.slide) { model.showIgnored() } }
                    .buttonStyle(.link)
                    .help("See what's left out of scans, and bring it back")
            }
            Spacer()
            HStack(spacing: 6) {
                Image(systemName: "magnifyingglass").foregroundStyle(.secondary)
                TextField("Search", text: $search)
                    .textFieldStyle(.plain)
                if !search.isEmpty {
                    Button { search = "" } label: { Image(systemName: "xmark.circle.fill") }
                        .buttonStyle(.plain)
                        .foregroundStyle(.secondary)
                        .accessibilityLabel("Clear search")
                }
            }
            .padding(.horizontal, 8)
            .frame(width: 200, height: 26)
            .background(.quaternary.opacity(0.6), in: RoundedRectangle(cornerRadius: 6))
        }
        .padding(.horizontal, 16)
        .padding(.vertical, 8)
    }

    /// Right after ignoring something: what happened, and how to take it back.
    private func ignoredBar(_ f: Finding) -> some View {
        HStack(spacing: 12) {
            Image(systemName: "eye.slash").foregroundStyle(.secondary)
            Text("\(f.title) will be left out of every scan.").lineLimit(1).truncationMode(.middle)
            Spacer()
            Button("Undo") { model.unignore(f.id) }
            Button { model.justIgnored = nil } label: { Image(systemName: "xmark") }
                .buttonStyle(.plain).foregroundStyle(.secondary)
                .accessibilityLabel("Dismiss")
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 8)
        .background(.bar)
        .overlay(alignment: .top) { Divider() }
    }

    private func chip(_ title: String, selected: Bool, action: @escaping () -> Void) -> some View {
        Button(action: action) {
            Text(title).font(.callout)
                .padding(.horizontal, 10).padding(.vertical, 3)
                .foregroundStyle(selected ? Color(nsColor: .windowBackgroundColor) : .primary)
                .background(selected ? Color.primary : Color.secondary.opacity(0.12), in: Capsule())
        }
        .buttonStyle(.plain)
    }

    private func groupHeader(_ risk: Risk, _ group: [Finding]) -> some View {
        let allChecked = group.allSatisfy { model.checked.contains($0.id) }
        return HStack(spacing: 10) {
            RiskBadge(risk: risk)
            Text("\(group.count) item\(group.count == 1 ? "" : "s") · \(SizeFormat.string(group.reduce(0) { $0 + $1.size }))")
                .foregroundStyle(.secondary)
            Spacer()
            if risk != .needsAdmin {
                Button(allChecked ? "Deselect all" : "Select all") {
                    let ids = group.filter { $0.defaultAction?.kind != .manual }.map(\.id)
                    if allChecked { model.checked.subtract(ids) } else { model.checked.formUnion(ids) }
                }
                .buttonStyle(.link)
                .font(.callout)
            }
        }
        .padding(.vertical, 4)
    }

    private var selectionBar: some View {
        HStack(spacing: 12) {
            if model.checked.isEmpty {
                Text("Select items to clean. Nothing changes until you review and confirm.")
                    .foregroundStyle(.secondary)
            } else {
                Text("\(model.checked.count) item\(model.checked.count == 1 ? "" : "s") selected").fontWeight(.semibold)
                    + Text(" · \(SizeFormat.string(model.checkedSize))").foregroundColor(.secondary)
            }
            Spacer()
            if !model.checked.isEmpty {
                Button("Clear selection") { model.checked.removeAll() }
            }
            Button("Review \(model.checked.count) item\(model.checked.count == 1 ? "" : "s")") {
                model.outcomes = nil
                model.showReview = true
            }
            .buttonStyle(.borderedProminent)
            .controlSize(.large)
            .disabled(model.checked.isEmpty)
        }
        .padding(.horizontal, 20)
        .padding(.vertical, 10)
        .background(.bar)
        .overlay(alignment: .top) { Divider() }
    }
}

/// Clean up, Ignored: everything left out of scans, with a way back.
@MainActor
struct IgnoredList: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        VStack(spacing: 0) {
            if let note = model.broughtBack {
                HStack(spacing: 8) {
                    Image(systemName: "checkmark.circle.fill").foregroundStyle(.green)
                    Text(note).lineLimit(2)
                    Spacer()
                    Button("Show Clean up") { model.showCleanup(nil) }.controlSize(.small)
                }
                .padding(.horizontal, 16).padding(.vertical, 8)
                Divider()
            }
            list
        }
    }

    @ViewBuilder
    private var list: some View {
        if model.ignoredIDs.isEmpty {
            ContentUnavailableView("Nothing ignored", systemImage: "eye",
                                   description: Text("To leave something out of every scan, right-click it in Clean up and choose Always ignore. It moves here, so you can bring it back."))
                .frame(maxWidth: .infinity, maxHeight: .infinity)
        } else {
            List {
                Section("Left out of every scan") {
                    ForEach(model.ignoredItems) { IgnoredRow(item: $0).padding(.vertical, 5) }
                }
            }
            .listStyle(.inset)
        }
    }
}

@MainActor
struct IgnoredRow: View {
    @Environment(AppModel.self) private var model
    let item: IgnoredItem

    var body: some View {
        HStack {
            VStack(alignment: .leading, spacing: 1) {
                Text(item.title).lineLimit(1).truncationMode(.middle)
                Text(item.detail).font(.caption).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
            }
            Spacer()
            Button("Stop ignoring") { model.unignore(item.id) }.controlSize(.small)
        }
    }
}

@MainActor
struct FindingRow: View {
    @Environment(AppModel.self) private var model
    let finding: Finding

    var body: some View {
        HStack(spacing: 12) {
            if finding.defaultAction?.kind != .manual {
                Toggle("", isOn: Binding(
                    get: { model.checked.contains(finding.id) },
                    set: { if $0 { model.checked.insert(finding.id) } else { model.checked.remove(finding.id) } }
                ))
                .toggleStyle(.checkbox)
                .labelsHidden()
                .accessibilityLabel("Select \(finding.title)")
            } else {
                Image(systemName: "lock").foregroundStyle(.secondary).frame(width: 14)
            }
            VStack(alignment: .leading, spacing: 2) {
                Text(finding.title).fontWeight(.medium).lineLimit(1)
                Text(finding.subtitle).font(.caption).foregroundStyle(.secondary).lineLimit(1).truncationMode(.middle)
            }
            Spacer(minLength: 8)
            SizeText(bytes: finding.size).frame(width: 80, alignment: .trailing)
            if finding.actions.count > 1 {
                Picker("Action", selection: Binding(
                    get: { model.action(for: finding).id },
                    set: { id in if let a = finding.actions.first(where: { $0.id == id }) { model.setAction(a, for: finding) } }
                )) {
                    ForEach(finding.actions) { a in Text(a.displayLabel).tag(a.id) }
                }
                .labelsHidden()
                .pickerStyle(.menu)
                .frame(width: 140)
            } else {
                // One option only: plain text, not a greyed-out menu.
                Text(model.action(for: finding).displayLabel)
                    .foregroundStyle(.secondary)
                    .padding(.leading, 8)
                    .frame(width: 140, alignment: .leading)
            }
            Button {
                model.toggleExplanation(for: finding)
            } label: {
                Image(systemName: model.inspectedID == finding.id ? "info.circle.fill" : "info.circle")
                    .font(.title3)
            }
            .buttonStyle(.plain)
            .foregroundStyle(model.inspectedID == finding.id ? Color.accentColor : .secondary)
            .help("What happens if I clean this?")
            .accessibilityLabel("Explain \(finding.title)")
        }
        .padding(.vertical, 3)
        // Clicking anywhere on the row (outside its controls) opens or closes
        // the explanation, same as the ⓘ button.
        .contentShape(Rectangle())
        .onTapGesture { model.toggleExplanation(for: finding) }
        .contextMenu {
            Button("Show in Finder") { if let p = finding.paths.first { model.reveal(p) } }
                .disabled(finding.paths.isEmpty)
            Button("Always ignore") { model.ignore(finding) }
        }
    }
}
