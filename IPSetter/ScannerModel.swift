//
//  ScannerModel.swift
//  IPSetter
//

import AppKit
import Combine
import Foundation

struct ScanFlag: Identifiable {
    var id: String { flag }
    let flag: String
    let description: String
    var on: Bool
}

final class ScannerModel: ObservableObject {
    @Published var targets = ""
    @Published var ports = ""
    @Published var webPorts = true

    // How the list is being viewed, kept here so it survives switching tabs.
    @Published var showAdvanced = false
    @Published var hideDown = false
    @Published var selection: String? = nil
    @Published var sortOrder = [KeyPathComparator(\ScanHost.ipValue)]
    // -O (operating system guess) is left out: nmap only allows it when run as root.
    @Published var flags = [
        ScanFlag(flag: "-T4", description: "Faster timing. Good on a local network; may miss hosts on slow links.", on: true),
        ScanFlag(flag: "-Pn", description: "Don't ping first. Checks ports on hosts that ignore ping. Slower.", on: false),
        ScanFlag(flag: "-sV", description: "Identify the software and version on open ports. Slower.", on: false),
        ScanFlag(flag: "-n", description: "Skip name lookups. Faster, but the Name column stays empty.", on: false)
    ]
    @Published private(set) var hosts: [String: ScanHost] = [:]
    @Published private(set) var scanning = false
    @Published private(set) var status = "Ready"
    @Published private(set) var nmapPath: String?
    @Published var error: String?

    private(set) var wantedPorts = Set<Int>()
    private var scan: NmapScan?
    private var generation = 0 // results from an earlier scan are ignored
    private var comments: [String: String] = [:]

    // Used only by the scanning thread.
    private var arpTable: [String: String] = [:]
    private var arpRead = Date.distantPast
    private lazy var vendors: [String: String] = [:]

    private let commentsFile = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask)[0]
        .appendingPathComponent("IPSetter/comments.json")

    init() {
        if let data = try? Data(contentsOf: commentsFile),
           let saved = try? JSONDecoder().decode([String: String].self, from: data) {
            comments = saved
        }
        NotificationCenter.default.addObserver(forName: NSApplication.willTerminateNotification, object: nil, queue: .main) { [weak self] _ in
            self?.stop() // don't leave nmap running after the app has gone
        }
    }

    // Called each time the tab is opened.
    func activate(preferredDevice: String) {
        checkForNmap()
        if targets.isEmpty {
            let addresses = activeAddresses()
            if let address = addresses[preferredDevice] ?? addresses.sorted(by: { $0.key < $1.key }).first?.value {
                targets = address.split(separator: ".").prefix(3).joined(separator: ".") + ".0/24"
            }
        }
    }

    func checkForNmap() {
        nmapPath = NmapScan.find()
    }

    func start() {
        guard !scanning, let program = nmapPath else { return }

        let chosen = flags.filter { $0.on }.map { $0.flag }
        let arguments: [String]
        var scanPorts: Set<Int>
        do {
            let list = try ScanInput.parseTargets(targets)
            let typed = try ScanInput.parsePorts(ports)
            scanPorts = webPorts ? typed.union([80, 443]) : typed
            arguments = try ScanInput.arguments(targets: list, ports: scanPorts, flags: chosen)
            wantedPorts = typed
        } catch {
            self.error = (error as? InputError)?.message ?? error.localizedDescription
            return
        }

        hosts = [:]
        scanning = true
        status = "Starting scan..."
        generation += 1
        let current = generation
        let wanted = wantedPorts
        let lookUpNames = !chosen.contains("-n")
        let running = NmapScan(program: program, arguments: arguments)
        scan = running

        DispatchQueue.global(qos: .userInitiated).async {
            let local = activeAddresses()
            var missed: [String] = []

            var failure = running.run(found: { host in
                var host = host
                self.complete(&host, local: local, program: program)
                // Without root, nmap only notices hosts that answer on 80 or 443. Ping the
                // silent ones that are on this network, and scan those that reply.
                if !host.saysUp && !host.mac.isEmpty { missed.append(host.ip) }
                self.publish(host, wanted: wanted, lookUpName: lookUpNames, generation: current)
            }, progress: { text in
                self.post(current) { self.status = "Scanning: \(text)   \(self.summary())" }
            })

            let alive = missed.filter { !running.stopped && pingOnce($0) != nil }
            if failure == nil && !alive.isEmpty && !running.stopped {
                let ports = scanPorts.isEmpty ? ["-sn"] : ["-p", ScanInput.portList(scanPorts)]
                let second = NmapScan(program: program, arguments: ["-oX", "-", "-v", "-Pn"] + chosen.filter { $0 != "-Pn" } + ports + alive)
                self.post(current) { self.scan = second }
                failure = second.run(found: { host in
                    var host = host
                    self.complete(&host, local: local, program: program)
                    self.publish(host, wanted: wanted, lookUpName: lookUpNames, generation: current)
                }, progress: { _ in })
            }

            self.post(current) {
                let stopped = self.scan?.stopped ?? false
                self.scan = nil
                self.scanning = false
                self.status = (stopped ? "Stopped. " : failure != nil ? "Scan failed. " : "Done. ") + self.summary()
                // nmap can be long winded; the last lines say what went wrong.
                if let failure = failure {
                    self.error = failure.components(separatedBy: "\n").suffix(8).joined(separator: "\n")
                }
            }
        }
    }

    func stop() {
        scan?.stop()
    }

    func setComment(_ text: String, ip: String) {
        guard var host = hosts[ip] else { return }
        host.comment = text
        hosts[ip] = host
        let key = host.mac.isEmpty ? host.ip : host.mac
        comments[key] = text.isEmpty ? nil : text
        do {
            try FileManager.default.createDirectory(at: commentsFile.deletingLastPathComponent(), withIntermediateDirectories: true)
            try JSONEncoder().encode(comments).write(to: commentsFile, options: .atomic)
        } catch {
            self.error = "The comment could not be saved: \(error.localizedDescription)"
        }
    }

    func summary() -> String {
        let all = hosts.values
        let up = all.filter { $0.status.rawValue <= HostStatus.up.rawValue }.count
        let web = all.filter { $0.hasWeb }.count
        let text = "\(up) up, \(web) with 80/443, \(all.count) listed"
        if wantedPorts.isEmpty { return text }

        let matches = all.filter { $0.status == .match }.count
        let one = wantedPorts.count == 1
        let what = one ? "Port \(wantedPorts.first!)" : "Your ports"
        let place = matches == 0 ? "not open on any host" : "open on \(matches) \(matches == 1 ? "host" : "hosts")"
        return "\(what)\(one || matches > 0 ? " " : " are ")\(place).  \(text)"
    }

    private func post(_ scanGeneration: Int, _ action: @escaping () -> Void) {
        DispatchQueue.main.async {
            if scanGeneration == self.generation { action() }
        }
    }

    private func publish(_ found: ScanHost, wanted: Set<Int>, lookUpName: Bool, generation: Int) {
        var host = found
        host.judge(wantedPorts: wanted)
        post(generation) {
            var shown = host
            shown.comment = self.comments[shown.mac.isEmpty ? shown.ip : shown.mac] ?? ""
            if shown.name.isEmpty { shown.name = self.hosts[shown.ip]?.name ?? "" }
            self.hosts[shown.ip] = shown
        }
        guard lookUpName, host.name.isEmpty, host.status != .down else { return }
        let ip = host.ip
        DispatchQueue.global(qos: .utility).async {
            guard let name = Self.reverseName(ip) else { return }
            self.post(generation) {
                if self.hosts[ip]?.name.isEmpty == true { self.hosts[ip]?.name = name }
            }
        }
    }

    // Fills in what an unprivileged nmap cannot: MAC address and manufacturer.
    private func complete(_ host: inout ScanHost, local: [String: String], program: String) {
        if Date().timeIntervalSince(arpRead) > 1 {
            arpTable = Self.readArpTable()
            arpRead = Date()
        }
        if host.mac.isEmpty { host.mac = arpTable[host.ip] ?? "" }

        if let device = local.first(where: { $0.value == host.ip })?.key {
            if host.mac.isEmpty {
                let words = runCommand("/sbin/ifconfig", [device]).output.split { $0.isWhitespace }
                if let index = words.firstIndex(of: "ether"), index + 1 < words.endIndex {
                    host.mac = words[index + 1].uppercased()
                }
            }
            if host.name.isEmpty { host.name = Foundation.Host.current().localizedName ?? "This Mac" }
            host.name += " (this Mac)"
        }

        if host.vendor.isEmpty && !host.mac.isEmpty {
            if vendors.isEmpty { vendors = Self.readVendors(program: program) }
            host.vendor = vendors[String(host.mac.replacingOccurrences(of: ":", with: "").prefix(6))] ?? ""
        }
    }

    // IP -> MAC for devices on this Mac's own networks.
    private static func readArpTable() -> [String: String] {
        var table: [String: String] = [:]
        for line in runCommand("/usr/sbin/arp", ["-an"]).output.components(separatedBy: "\n") {
            // ? (192.168.1.1) at 0:11:22:a:b:c on en0 ifscope [ethernet]
            let words = line.split(separator: " ")
            guard words.count > 3, words[2] == "at" else { continue }
            let octets = words[3].split(separator: ":")
            guard octets.count == 6 else { continue } // "(incomplete)"
            let mac = octets.map { $0.count == 1 ? "0\($0)" : String($0) }.joined(separator: ":").uppercased()
            guard mac != "FF:FF:FF:FF:FF:FF", !mac.hasPrefix("01:00:5E") else { continue }
            table[words[1].trimmingCharacters(in: CharacterSet(charactersIn: "()"))] = mac
        }
        return table
    }

    // nmap ships the manufacturer list next to itself, in ../share/nmap.
    private static func readVendors(program: String) -> [String: String] {
        let file = URL(fileURLWithPath: program).deletingLastPathComponent().deletingLastPathComponent()
            .appendingPathComponent("share/nmap/nmap-mac-prefixes")
        guard let text = try? String(contentsOf: file, encoding: .utf8) else { return [:] }

        var vendors: [String: String] = [:]
        for line in text.components(separatedBy: "\n") where !line.hasPrefix("#") {
            let parts = line.split(separator: " ", maxSplits: 1)
            if parts.count == 2 { vendors[String(parts[0])] = String(parts[1]) }
        }
        return vendors
    }

    private static func reverseName(_ ip: String) -> String? {
        var address = sockaddr_in()
        let length = socklen_t(MemoryLayout<sockaddr_in>.size)
        address.sin_len = UInt8(length)
        address.sin_family = sa_family_t(AF_INET)
        guard inet_pton(AF_INET, ip, &address.sin_addr) == 1 else { return nil }

        var host = [CChar](repeating: 0, count: Int(NI_MAXHOST))
        let result = withUnsafePointer(to: &address) { pointer in
            pointer.withMemoryRebound(to: sockaddr.self, capacity: 1) {
                getnameinfo($0, length, &host, socklen_t(host.count), nil, 0, NI_NAMEREQD)
            }
        }
        return result == 0 ? String(cString: host) : nil
    }
}
