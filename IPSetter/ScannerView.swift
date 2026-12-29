//
//  ScannerView.swift
//  IPSetter
//
//  The IP Scanner tab.
//

import SwiftUI
import UniformTypeIdentifiers

private let matchColor = Color(red: 1.0, green: 0.73, blue: 0.16)
private let webColor = Color(red: 0.31, green: 0.65, blue: 1.0)

private func color(of status: HostStatus) -> Color {
    switch status {
    case .match: return matchColor
    case .web: return webColor
    case .up: return .green
    case .unknown: return .gray
    case .down: return .red
    }
}

struct ScannerView: View {
    @ObservedObject var model: ScannerModel
    let preferredDevice: String


    init(model: ScannerModel, preferredDevice: String) {
        self.model = model
        self.preferredDevice = preferredDevice
    }

    private var rows: [ScanHost] {
        let visible = model.hosts.values.filter { !(model.hideDown && $0.status == .down) }
        let key = model.sortOrder.first?.keyPath
        let reverse = model.sortOrder.first?.order == .reverse

        // Blanks always go to the bottom, whichever way the column is sorted.
        func text(_ host: ScanHost) -> String? {
            let value: String
            if key == \ScanHost.name { value = host.name }
            else if key == \ScanHost.vendor { value = host.vendor }
            else if key == \ScanHost.mac { value = host.mac }
            else if key == \ScanHost.wanted { value = host.wanted }
            else if key == \ScanHost.ports { value = host.ports }
            else if key == \ScanHost.comment { value = host.comment }
            else { return nil }
            return value.isEmpty ? nil : value.uppercased()
        }
        func compare<T: Comparable>(_ a: T?, _ b: T?) -> Bool? {
            switch (a, b) {
            case (nil, nil): return nil
            case (nil, _): return false
            case (_, nil): return true
            case let (x?, y?): return x == y ? nil : (x < y) != reverse
            }
        }

        return visible.sorted { a, b in
            let order: Bool?
            if key == \ScanHost.ipValue { order = compare(a.ipValue, b.ipValue) }
            else if key == \ScanHost.statusRank { order = compare(a.statusRank, b.statusRank) }
            else if key == \ScanHost.ping { order = compare(a.milliseconds, b.milliseconds) }
            else { order = compare(text(a), text(b)) }
            return order ?? (a.ipValue < b.ipValue)
        }
    }

    private var selected: ScanHost? {
        model.selection.flatMap { model.hosts[$0] }
    }

    var body: some View {
        VStack(alignment: .leading, spacing: 8) {
            if model.nmapPath == nil {
                HStack {
                    Text("Nmap is needed for scanning. Install it, then check again.").foregroundColor(.orange)
                    Button("Get Nmap") { open("https://nmap.org/download.html") }
                    Button("Check again") { model.checkForNmap() }
                }
            }

            HStack {
                Text("Targets").frame(width: 55, alignment: .leading)
                TextField("192.168.1.0/24  or  192.168.1.1-10", text: $model.targets)
                    .textFieldStyle(.roundedBorder)
                    .frame(width: 330)
                    .onSubmit { model.start() }
                Button("Scan") { model.start() }
                    .buttonStyle(.borderedProminent)
                    .tint(.blue)
                    .disabled(model.scanning || model.nmapPath == nil)
                Button("Stop") { model.stop() }
                    .disabled(!model.scanning)
                browseButton
                Button("Export CSV") { export() }
                    .disabled(rows.isEmpty)
            }

            HStack {
                Text("Ports").frame(width: 55, alignment: .leading)
                TextField("Extra ports, e.g. 22, 8000-8100", text: $model.ports)
                    .textFieldStyle(.roundedBorder)
                    .frame(width: 330)
                    .onSubmit { model.start() }
                Toggle("Always check 80/443", isOn: $model.webPorts)
            }

            HStack {
                Button((model.showAdvanced ? "▾" : "▸") + " Advanced options") { model.showAdvanced.toggle() }
                // The count shows that options are in effect even while they are folded away.
                let count = model.flags.filter { $0.on }.count
                Text(count > 0 ? "\(count) on" : "").foregroundColor(.secondary)
            }

            if model.showAdvanced {
                VStack(alignment: .leading, spacing: 3) {
                    ForEach($model.flags) { $flag in
                        Toggle("\(flag.flag)   \(flag.description)", isOn: $flag.on)
                    }
                }
            }

            table

            HStack(spacing: 14) {
                Text(model.status).lineLimit(1)
                Spacer()
                Text("● Custom Port Open").foregroundColor(matchColor)
                Text("● Web (80/443)").foregroundColor(webColor)
                Text("● Up").foregroundColor(.green)
                Text("● Down").foregroundColor(.red)
                Text("● Unknown").foregroundColor(.gray)
                Toggle("Hide offline", isOn: $model.hideDown)
            }
        }
        .padding(10)
        .onAppear { model.activate(preferredDevice: preferredDevice) }
        .alert("Error", isPresented: Binding(get: { model.error != nil }, set: { if !$0 { model.error = nil } })) {
            Button("OK", role: .cancel) {}
        } message: {
            Text(model.error ?? "")
        }
    }

    // Opens the selected host; with several open ports, asks which one.
    @ViewBuilder
    private var browseButton: some View {
        let links = selected?.links(wantedPorts: model.wantedPorts) ?? []
        if links.count > 1 {
            Menu("Open in browser") {
                ForEach(links, id: \.self) { link in
                    Button(link) { open(link) }
                }
            }
            .fixedSize()
        } else {
            Button("Open in browser") {
                if let host = selected { open(links.first ?? "http://\(host.ip)") }
            }
            .disabled(selected == nil || selected?.status == .down)
        }
    }

    private var table: some View {
        Table(rows, selection: $model.selection, sortOrder: $model.sortOrder) {
            TableColumn("Status", value: \ScanHost.statusRank) { (host: ScanHost) in
                HStack(spacing: 5) {
                    Circle().fill(color(of: host.status)).frame(width: 9, height: 9)
                    Text(host.status.title)
                }
            }
            .width(min: 60, ideal: 85)
            TableColumn("Name", value: \ScanHost.name)
            TableColumn("IP", value: \ScanHost.ipValue) { (host: ScanHost) in Text(host.ip) }
                .width(min: 80, ideal: 105)
            TableColumn("Ping (ms)", value: \ScanHost.ping) { (host: ScanHost) in Text(host.pingText) }
                .width(min: 50, ideal: 65)
            TableColumn("Manufacturer", value: \ScanHost.vendor)
            TableColumn("MAC Address", value: \ScanHost.mac)
                .width(min: 80, ideal: 120)
            TableColumn("Your Ports", value: \ScanHost.wanted)
            TableColumn("Open Ports", value: \ScanHost.ports)
            TableColumn("Comments", value: \ScanHost.comment) { (host: ScanHost) in
                TextField("", text: Binding(get: { host.comment }, set: { model.setComment($0, ip: host.ip) }))
                    .textFieldStyle(.plain)
            }
        }
        .contextMenu(forSelectionType: String.self) { ids in
            if let id = ids.first, let host = model.hosts[id] {
                Button("Open in browser") { open(host.links(wantedPorts: model.wantedPorts).first ?? "http://\(host.ip)") }
                    .disabled(host.status == .down)
                Button("Copy IP") { copy(host.ip) }
                Button("Copy MAC address") { copy(host.mac) }
                    .disabled(host.mac.isEmpty)
            }
        } primaryAction: { ids in
            // Double-click
            if let id = ids.first, let link = model.hosts[id]?.links(wantedPorts: model.wantedPorts).first {
                open(link)
            }
        }
    }

    // The list as it is on screen: same order, without hidden rows.
    private func csv() -> String {
        let wanted = !model.wantedPorts.isEmpty
        var text = Csv.line(["Status", "Name", "IP", "Ping (ms)", "Manufacturer", "MAC Address"]
            + (wanted ? ["Your Ports"] : []) + ["Open Ports", "Comments"])
        for host in rows {
            text += Csv.line([host.status.title, host.name, host.ip, host.pingText, host.vendor, host.mac]
                + (wanted ? [host.wanted] : []) + [host.ports, host.comment])
        }
        return text
    }

    private func export() {
        let format = DateFormatter()
        format.locale = Locale(identifier: "en_US_POSIX")
        format.dateFormat = "yyyy-MM-dd HHmm"
        let panel = NSSavePanel()
        panel.allowedContentTypes = [.commaSeparatedText]
        panel.nameFieldStringValue = "IPSetter scan \(format.string(from: Date())).csv"
        guard panel.runModal() == .OK, let url = panel.url else { return }
        do {
            // The byte order mark tells Excel that the file is UTF-8.
            try Data(("\u{FEFF}" + csv()).utf8).write(to: url, options: .atomic)
        } catch {
            model.error = "The file could not be saved: \(error.localizedDescription)"
        }
    }

    private func open(_ address: String) {
        if let url = URL(string: address) { NSWorkspace.shared.open(url) }
    }

    private func copy(_ text: String) {
        NSPasteboard.general.clearContents()
        NSPasteboard.general.setString(text, forType: .string)
    }
}
