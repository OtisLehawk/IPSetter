//
//  NmapScan.swift
//  IPSetter
//

import Foundation

// Listed best first, which is also the sort order of the Status column.
enum HostStatus: Int {
    case match, web, up, unknown, down

    var title: String {
        switch self {
        case .match: return "Port open"
        case .web: return "Web"
        case .up: return "Up"
        case .unknown: return "Unknown"
        case .down: return "Down"
        }
    }
}

struct ScanHost: Identifiable {
    var id: String { ip }
    var ip = ""
    var name = ""
    var mac = ""
    var vendor = ""
    var ports = ""          // open ports, for display
    var wanted = ""         // what happened on the ports the user typed
    var comment = ""
    var milliseconds: Double?
    var status = HostStatus.down
    var saysUp = false      // nmap's own up/down verdict
    var userSet = false     // "up" only because -Pn told nmap to assume so
    var answered = false    // some port replied
    var openPorts = Set<Int>()
    var securePorts = Set<Int>()    // open ports that expect https
    var portStates: [Int: String] = [:]
    var otherPortState = ""         // state nmap gives for the ports it does not list one by one

    var hasWeb: Bool { openPorts.contains(80) || openPorts.contains(443) }

    // Sort keys
    var statusRank: Int { status.rawValue }
    var ipValue: UInt32 { ip.split(separator: ".").reduce(0) { ($0 << 8) | (UInt32($1) ?? 0) } }
    var ping: Double { milliseconds ?? -1 }
    var pingText: String { milliseconds.map { String(format: "%.1f", $0) } ?? "" }

    // Run once the MAC is known.
    mutating func judge(wantedPorts: Set<Int>) {
        if !saysUp { status = .down }
        else if hasWeb { status = .web }
        // With -Pn nmap calls every address "up"; without any reply we do not actually know.
        else if userSet && mac.isEmpty && !answered { status = .unknown }
        else { status = .up }

        wanted = ""
        if wantedPorts.isEmpty || status == .down { return }
        let open = wantedPorts.intersection(openPorts).sorted()
        if !open.isEmpty { status = .match }

        // A few ports are each reported, open ones first. For long lists only the open ones are.
        if wantedPorts.count <= 4 {
            let ordered = open + wantedPorts.subtracting(openPorts).sorted()
            wanted = ordered.map { port -> String in
                let state = portStates[port] ?? (otherPortState.isEmpty ? "not open" : otherPortState)
                return "\(port) \(state)"
            }.joined(separator: ", ")
        } else if !open.isEmpty {
            wanted = open.map(String.init).joined(separator: ", ") + " open"
        } else {
            wanted = "none of \(wantedPorts.count) open"
        }
    }

    // Ports that no web browser will talk to.
    private static let notWeb: Set<Int> = [21, 22, 23, 25, 53, 110, 135, 139, 143, 445, 3389]

    // Addresses worth opening in a browser, best first: the typed ports, then 443, 80 and the rest.
    func links(wantedPorts: Set<Int>) -> [String] {
        func rank(_ port: Int) -> Int {
            wantedPorts.contains(port) ? 0 : port == 443 ? 1 : port == 80 ? 2 : 3
        }
        return openPorts.subtracting(Self.notWeb)
            .sorted { (rank($0), $0) < (rank($1), $1) }
            .map { port -> String in
                let secure = securePorts.contains(port) || port == 443 || port == 8443
                let standard = port == (secure ? 443 : 80)
                return (secure ? "https://" : "http://") + ip + (standard ? "" : ":\(port)")
            }
    }
}

// One run of nmap. Results are handed over host by host while it is still running.
final class NmapScan {
    private let program: String
    private let arguments: [String]
    private let lock = NSLock()
    private var process: Process?
    private var cancelled = false

    init(program: String, arguments: [String]) {
        self.program = program
        self.arguments = arguments
    }

    var stopped: Bool {
        lock.lock(); defer { lock.unlock() }
        return cancelled
    }

    // Where the nmap.org installer and Homebrew put it.
    static func find() -> String? {
        ["/usr/local/bin/nmap", "/opt/homebrew/bin/nmap", "/opt/local/bin/nmap"]
            .first { FileManager.default.isExecutableFile(atPath: $0) }
    }

    // Blocks until nmap exits. Returns nil on success, otherwise the message to show.
    func run(found: (ScanHost) -> Void, progress: (String) -> Void) -> String? {
        let task = Process()
        task.executableURL = URL(fileURLWithPath: program)
        task.arguments = arguments
        let output = Pipe()
        let errors = Pipe()
        task.standardOutput = output
        task.standardError = errors

        lock.lock()
        if cancelled { lock.unlock(); return nil }
        do {
            try task.run()
        } catch {
            lock.unlock()
            return error.localizedDescription
        }
        process = task
        lock.unlock()

        // Both pipes must be drained at once, or nmap can stall on a full one.
        var errorData = Data()
        let group = DispatchGroup()
        DispatchQueue.global().async(group: group) {
            errorData = errors.fileHandleForReading.readDataToEndOfFile()
        }

        var buffer = Data()
        var host: String?
        while true {
            let chunk = output.fileHandleForReading.availableData
            if chunk.isEmpty { break }
            buffer.append(chunk)

            while let newline = buffer.firstIndex(of: 10) {
                let line = String(decoding: buffer[buffer.startIndex..<newline], as: UTF8.self)
                buffer.removeSubrange(buffer.startIndex...newline)

                if host == nil {
                    if line.hasPrefix("<host ") || line.hasPrefix("<host>") {
                        host = ""
                    } else if line.hasPrefix("<taskprogress ") {
                        if let element = try? XMLElement(xmlString: line) {
                            progress("\(Self.attribute(element, "task")) \(Self.attribute(element, "percent"))%")
                        }
                    }
                }
                guard host != nil else { continue }
                host! += line + "\n"
                if let end = host!.range(of: "</host>") {
                    if let result = Self.parseHost(String(host![..<end.upperBound])) { found(result) }
                    host = nil
                }
            }
        }

        task.waitUntilExit()
        group.wait()
        if stopped || task.terminationStatus == 0 { return nil }
        let message = String(decoding: errorData, as: UTF8.self).trimmingCharacters(in: .whitespacesAndNewlines)
        return message.isEmpty ? "nmap failed with exit code \(task.terminationStatus)" : message
    }

    func stop() {
        lock.lock(); defer { lock.unlock() }
        cancelled = true
        if let task = process, task.isRunning { task.terminate() }
    }

    private static func attribute(_ element: XMLElement, _ name: String) -> String {
        element.attribute(forName: name)?.stringValue ?? ""
    }

    static func parseHost(_ xml: String) -> ScanHost? {
        guard let element = try? XMLElement(xmlString: xml) else { return nil }
        var host = ScanHost()

        for address in element.elements(forName: "address") {
            switch attribute(address, "addrtype") {
            case "ipv4": host.ip = attribute(address, "addr")
            case "mac":
                host.mac = attribute(address, "addr")
                host.vendor = attribute(address, "vendor")
            default: break
            }
        }
        if host.ip.isEmpty { return nil }

        if let name = element.elements(forName: "hostnames").first?.elements(forName: "hostname").first {
            host.name = attribute(name, "name")
        }
        if let times = element.elements(forName: "times").first,
           let microseconds = Int(attribute(times, "srtt")), microseconds >= 0 {
            host.milliseconds = Double(microseconds) / 1000
        }

        var open: [String] = []
        let portsElement = element.elements(forName: "ports").first
        for port in portsElement?.elements(forName: "port") ?? [] {
            guard let state = port.elements(forName: "state").first,
                  let number = Int(attribute(port, "portid")) else { continue }
            let value = attribute(state, "state")
            if value == "open" || value == "closed" { host.answered = true }
            host.portStates[number] = value
            if value != "open" { continue }

            host.openPorts.insert(number)
            var detail = ""
            if let service = port.elements(forName: "service").first {
                // product and version are only present after -sV
                detail = "\(attribute(service, "product")) \(attribute(service, "version"))".trimmingCharacters(in: .whitespaces)
                if attribute(service, "tunnel") == "ssl" { host.securePorts.insert(number) }
            }
            open.append(detail.isEmpty ? "\(number)" : "\(number) (\(detail))")
        }
        host.ports = open.joined(separator: ", ")

        let others = portsElement?.elements(forName: "extraports") ?? []
        if others.count == 1 { host.otherPortState = attribute(others[0], "state") }

        if let status = element.elements(forName: "status").first {
            host.saysUp = attribute(status, "state") == "up"
            host.userSet = attribute(status, "reason") == "user-set"
        }
        return host
    }
}
