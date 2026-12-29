//
//  Network.swift
//  IPSetter
//

import AppKit
import Foundation

struct CommandResult {
    var status: Int32
    var output: String
}

// Runs a program and waits for it. Call from a background queue if it can be slow.
@discardableResult
func runCommand(_ path: String, _ arguments: [String]) -> CommandResult {
    let task = Process()
    task.executableURL = URL(fileURLWithPath: path)
    task.arguments = arguments
    let pipe = Pipe()
    task.standardOutput = pipe
    task.standardError = pipe
    do {
        try task.run()
    } catch {
        return CommandResult(status: -1, output: error.localizedDescription)
    }
    let data = pipe.fileHandleForReading.readDataToEndOfFile()
    task.waitUntilExit()
    return CommandResult(status: task.terminationStatus, output: String(decoding: data, as: UTF8.self))
}

func isValidIPv4(_ text: String) -> Bool {
    let parts = text.split(separator: ".", omittingEmptySubsequences: false)
    guard parts.count == 4 else { return false }
    return parts.allSatisfy { part in
        !part.isEmpty && part.count <= 3 && part.allSatisfy { $0.isASCII && $0.isNumber } && Int(part)! <= 255
    }
}

// The first three octets of the IP plus the typed last octet; "" for no gateway.
func buildGateway(ip: String, lastOctet: String) -> String {
    let octet = lastOctet.trimmingCharacters(in: .whitespaces)
    guard isValidIPv4(ip), !octet.isEmpty else { return "" }
    return ip.split(separator: ".").prefix(3).joined(separator: ".") + "." + octet
}

struct NetworkService: Hashable {
    let name: String    // what networksetup calls it, e.g. "Wi-Fi"
    let device: String  // e.g. "en0"
}

// Every enabled network service with the device behind it.
func listNetworkServices() -> [NetworkService] {
    let output = runCommand("/usr/sbin/networksetup", ["-listnetworkserviceorder"]).output
    var services: [NetworkService] = []
    var name: String?

    for line in output.components(separatedBy: "\n") {
        if line.hasPrefix("(Hardware Port:") {
            guard let serviceName = name, let range = line.range(of: "Device: ") else { continue }
            let device = line[range.upperBound...].trimmingCharacters(in: CharacterSet(charactersIn: ") "))
            services.append(NetworkService(name: serviceName, device: device))
            name = nil
        } else if line.hasPrefix("("), let close = line.firstIndex(of: ")") {
            // "(1) Wi-Fi". A disabled service shows as "(*)", which is left out.
            let number = line[line.index(after: line.startIndex)..<close]
            name = Int(number) == nil ? nil : line[line.index(after: close)...].trimmingCharacters(in: .whitespaces)
        }
    }
    return services
}

// IPv4 address of each device that is up and has a link.
func activeAddresses() -> [String: String] {
    var addresses: [String: String] = [:]
    var first: UnsafeMutablePointer<ifaddrs>?
    guard getifaddrs(&first) == 0 else { return addresses }
    defer { freeifaddrs(first) }

    var cursor = first
    while let entry = cursor {
        cursor = entry.pointee.ifa_next
        let flags = Int32(entry.pointee.ifa_flags)
        guard flags & IFF_UP != 0, flags & IFF_RUNNING != 0, flags & IFF_LOOPBACK == 0,
              let address = entry.pointee.ifa_addr, address.pointee.sa_family == UInt8(AF_INET) else { continue }
        var host = [CChar](repeating: 0, count: Int(NI_MAXHOST))
        if getnameinfo(address, socklen_t(address.pointee.sa_len), &host, socklen_t(host.count), nil, 0, NI_NUMERICHOST) == 0 {
            addresses[String(cString: entry.pointee.ifa_name)] = String(cString: host)
        }
    }
    return addresses
}

// The router the service currently uses, or "".
func currentRouter(of service: String) -> String {
    let output = runCommand("/usr/sbin/networksetup", ["-getinfo", service]).output
    for line in output.components(separatedBy: "\n") where line.hasPrefix("Router:") {
        let router = line.dropFirst("Router:".count).trimmingCharacters(in: .whitespaces)
        if isValidIPv4(router) { return router }
    }
    return ""
}

// One ping. Returns the reply time in milliseconds, or nil if there was no reply.
func pingOnce(_ address: String) -> Double? {
    // -W is the reply wait in milliseconds; -t ends the whole command after a second.
    let result = runCommand("/sbin/ping", ["-n", "-c", "1", "-W", "900", "-t", "1", address])
    guard result.status == 0, let start = result.output.range(of: "time=") else { return nil }
    return Double(result.output[start.upperBound...].prefix { $0.isNumber || $0 == "." })
}

// Whether another device on this interface's own network answers at the address.
func isInUse(_ address: String, device: String) -> Bool {
    if activeAddresses().values.contains(address) { return false } // this Mac itself
    // -b keeps the ping on this interface, whatever other networks there are.
    let reply = runCommand("/sbin/ping", ["-n", "-c", "1", "-W", "900", "-t", "1", "-b", device, address])
    return reply.status == 0 && isNeighbour(address, device: device, arpTable: runCommand("/usr/sbin/arp", ["-an"]).output)
}

// Only devices on the same network are in the ARP table; anything else was reached through a router.
func isNeighbour(_ address: String, device: String, arpTable: String) -> Bool {
    arpTable.components(separatedBy: "\n").contains { line in
        // ? (192.168.1.1) at 0:11:22:a:b:c on en0 ifscope [ethernet]
        let words = line.split(separator: " ")
        return words.count > 5 && words[1] == "(\(address))" && words[3].contains(":") && words[5] == device
    }
}

// A coloured dot that keeps its colour inside menus.
func dotImage(_ color: NSColor) -> NSImage {
    let image = NSImage(size: NSSize(width: 10, height: 10), flipped: false) { rect in
        color.setFill()
        NSBezierPath(ovalIn: rect).fill()
        return true
    }
    image.isTemplate = false
    return image
}
