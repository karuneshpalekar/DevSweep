import DevSweepCore
import SwiftUI

/// The first screen: how much space there is, what changed, and the few
/// things that need attention. Everything else lives in its own section.
@MainActor
struct HomeView: View {
    @Environment(AppModel.self) private var model

    var body: some View {
        ScrollView {
            VStack(alignment: .leading, spacing: 26) {
                if !model.hasFullDiskAccess && AppSettings.welcomeDone { fullDiskAccessHint }
                disk
                HStack(alignment: .top, spacing: 28) {
                    sinceLastWeek.frame(maxWidth: .infinity, alignment: .leading)
                    attention.frame(width: 380, alignment: .leading)
                }
                if !model.ruleErrors.isEmpty {
                    VStack(alignment: .leading, spacing: 4) {
                        Text("Some rule packs couldn't be read").font(.headline)
                        ForEach(model.ruleErrors, id: \.self) { Text($0).font(.caption).foregroundStyle(.secondary) }
                    }
                }
            }
            .padding(28)
        }
        .navigationTitle("Home")
        .navigationSubtitle(scanSubtitle)
    }

    private var scanSubtitle: String {
        if model.isScanning { return "Scanning · \(model.scanStatus)" }
        guard let date = model.lastScan else { return "Not scanned yet" }
        let scanned = "Scanned \(date.formatted(.relative(presentation: .named)))"
        return model.nextScanText.map { scanned + " · next scan " + $0 } ?? scanned
    }

    private var fullDiskAccessHint: some View {
        HStack(spacing: 10) {
            Image(systemName: "lock.shield").foregroundStyle(.orange)
            Text("Without Full Disk Access, a few leftovers can be missed.").font(.callout)
            Spacer()
            Button("Open Settings") { FullDiskAccess.openSettings() }.controlSize(.small)
        }
        .padding(.horizontal, 14).padding(.vertical, 9)
        .background(Color.orange.opacity(0.1), in: RoundedRectangle(cornerRadius: 8))
    }

    @ViewBuilder
    private var disk: some View {
        if let d = model.disk {
            VStack(alignment: .leading, spacing: 12) {
                HStack(alignment: .firstTextBaseline, spacing: 28) {
                    HStack(alignment: .firstTextBaseline, spacing: 6) {
                        SizeText(bytes: d.free).font(.system(size: 34, weight: .semibold))
                        Text("free").foregroundStyle(.secondary)
                    }
                    cleanableSummary
                    Spacer()
                    if model.hasScanned, !model.findings.isEmpty {
                        Button("Review \(model.findings.count) item\(model.findings.count == 1 ? "" : "s")") { model.selection = .cleanUp }
                            .buttonStyle(.borderedProminent).controlSize(.large)
                    } else if !model.hasScanned, !model.isScanning {
                        Button("Scan now") { model.scanEverything() }.buttonStyle(.borderedProminent).controlSize(.large)
                    }
                }
                // Used and free only: what can be cleaned is in the headline above.
                DiskBar(disk: d, cleanable: 0, height: 12)
                Text("Macintosh HD · \(SizeFormat.string(d.total))").font(.caption).foregroundStyle(.secondary)
            }
            .padding(20)
            .background(.background, in: RoundedRectangle(cornerRadius: 12))
            .overlay(RoundedRectangle(cornerRadius: 12).stroke(.separator))
        }
    }

    /// How much can be cleaned, or why that isn't known yet.
    @ViewBuilder
    private var cleanableSummary: some View {
        if model.hasScanned {
            if model.findings.isEmpty {
                Label("Nothing to clean", systemImage: "checkmark.circle.fill")
                    .font(.title2.weight(.semibold)).foregroundStyle(.green)
            } else {
                HStack(alignment: .firstTextBaseline, spacing: 6) {
                    SizeText(bytes: model.totalSize).font(.system(size: 34, weight: .semibold)).foregroundStyle(Color.accentColor)
                    Text("can be cleaned").foregroundStyle(.secondary)
                }
            }
        } else if model.isScanning {
            VStack(alignment: .leading, spacing: 10) {
                HStack(spacing: 10) {
                    ProgressView().controlSize(.small)
                    Text("Scanning · \(model.scanStatus)").foregroundStyle(.secondary).lineLimit(1)
                }
                ScanStallHint()
            }
        } else {
            Text("Not scanned yet").font(.title2.weight(.semibold)).foregroundStyle(.secondary)
        }
    }

    // MARK: - Since last week

    private var sinceLastWeek: some View {
        VStack(alignment: .leading, spacing: 0) {
            Text("Since last week").font(.headline).foregroundStyle(.secondary).padding(.bottom, 8)
            let cleaned = model.cleanedThisWeek
            if let c = model.changes {
                ForEach(c.grew.prefix(3)) { item in changeRow("Grew", .orange, item.title, "+" + SizeFormat.string(item.bytes)) { model.showFinding(item.id) } }
                ForEach(c.new.prefix(3)) { item in changeRow("New", .blue, item.title, SizeFormat.string(item.bytes)) { model.showFinding(item.id) } }
            }
            if cleaned.count > 0 {
                changeRow("Cleaned", .green, "You cleaned \(cleaned.count) item\(cleaned.count == 1 ? "" : "s")",
                          SizeFormat.string(cleaned.bytes)) { model.selection = .history }
            }
            if model.changes == nil && cleaned.count == 0 {
                Text("This is the first scan. From next week, this shows what grew and what's new.")
                    .foregroundStyle(.secondary).padding(.vertical, 8)
            } else if let c = model.changes, c.isEmpty, cleaned.count == 0 {
                Text("Nothing changed much since \(c.since.formatted(date: .abbreviated, time: .omitted)).")
                    .foregroundStyle(.secondary).padding(.vertical, 8)
            }
        }
    }

    private func changeRow(_ tag: String, _ color: Color, _ title: String, _ value: String, open: @escaping () -> Void) -> some View {
        VStack(spacing: 0) {
            Button(action: open) {
            HStack(spacing: 10) {
                Text(tag).font(.caption).padding(.horizontal, 7).padding(.vertical, 2)
                    .foregroundStyle(color).background(color.opacity(0.13), in: RoundedRectangle(cornerRadius: 5))
                Text(title).lineLimit(1)
                Spacer()
                Text(value).foregroundStyle(.secondary).monospacedDigit()
                Image(systemName: "chevron.right").font(.caption2).foregroundStyle(.tertiary)
            }
            .padding(.vertical, 9)
            .contentShape(Rectangle())
            }
            .buttonStyle(.plain)
            Divider()
        }
    }

    // MARK: - Needs attention

    @ViewBuilder
    private var attention: some View {
        let alerts = model.homeAlerts
        let blocked = model.homeBlocked
        VStack(alignment: .leading, spacing: 8) {
            Text("Needs attention").font(.headline).foregroundStyle(.secondary)
            if alerts.isEmpty && blocked == nil {
                if model.hasCheckedHealth {
                    Label("Nothing needs attention right now.", systemImage: "checkmark.circle").foregroundStyle(.secondary).padding(.vertical, 8)
                } else if model.isCheckingHealth {
                    Label("Checking your tools and files…", systemImage: "arrow.triangle.2.circlepath").foregroundStyle(.secondary).padding(.vertical, 8)
                } else {
                    Label("Not checked yet", systemImage: "questionmark.circle").foregroundStyle(.secondary).padding(.vertical, 8)
                }
            } else {
                VStack(spacing: 0) {
                    ForEach(Array(alerts.enumerated()), id: \.offset) { i, alert in
                        attentionRow(tag(alert.tab), alert.critical ? .red : .orange, alert.text) { model.open(alert) }
                        if i < alerts.count - 1 || blocked != nil { Divider() }
                    }
                    if let f = blocked {
                        attentionRow("Clean up", .secondary, "\(f.title): quit \(f.blockingApps.joined(separator: ", ")) before cleaning it") {
                            model.showFinding(f.id)
                        }
                    }
                }
                .background(.background, in: RoundedRectangle(cornerRadius: 12))
                .overlay(RoundedRectangle(cornerRadius: 12).stroke(.separator))
                if model.healthAlerts.count > alerts.filter({ $0.tab != .ports }).count {
                    Text("Showing the \(alerts.count) most important. Health has the rest.")
                        .font(.caption).foregroundStyle(.secondary)
                }
            }
        }
    }

    private func tag(_ tab: HealthTab) -> String {
        switch tab {
        case .security: return "Security"
        case .ports: return "Ports"
        case .tools: return "Health"
        }
    }

    private func attentionRow(_ tag: String, _ color: Color, _ text: String, open: @escaping () -> Void) -> some View {
        Button(action: open) {
            HStack(alignment: .top, spacing: 10) {
                StatusTag(text: tag, color: color)
                Text(text).multilineTextAlignment(.leading).fixedSize(horizontal: false, vertical: true)
                Spacer(minLength: 0)
            }
            .padding(12)
            .contentShape(Rectangle())
        }
        .buttonStyle(.plain)
    }
}
