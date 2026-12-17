//
//  ScanInput.swift
//  IPSetter
//
//  Turns what the user typed into nmap arguments. Only checked values reach nmap.
//

import Foundation

struct InputError: Error {
    let message: String
}

enum ScanInput {
    private static let maxAddresses = 65536

    private static func split(_ text: String) -> [String] {
        text.split { ",; \t".contains($0) }.map(String.init)
    }

    private static func number(_ text: String, _ range: ClosedRange<Int>) -> Int? {
        guard !text.isEmpty, text.count <= 5, text.allSatisfy({ $0.isASCII && $0.isNumber }),
              let value = Int(text), range.contains(value) else { return nil }
        return value
    }

    // Accepts 192.168.1.5, 192.168.1.0/24, 192.168.1.1-10 and 192.168.1.1-192.168.1.10, separated by commas.
    static func parseTargets(_ text: String) throws -> [String] {
        let tidy = text.replacingOccurrences(of: "\\s*([-/])\\s*", with: "$1", options: .regularExpression)
        var targets: [String] = []
        var total = 0

        for token in split(tidy) {
            let bad = InputError(message: "Not a valid address or range: \(token)")
            var target = token

            if token.contains("/") {
                let parts = token.components(separatedBy: "/")
                guard parts.count == 2, isValidIPv4(parts[0]), let prefix = number(parts[1], 16...32) else {
                    throw InputError(message: "Not a valid subnet (use /16 to /32): \(token)")
                }
                total += 1 << (32 - prefix)
            } else if token.contains("-") {
                let parts = token.components(separatedBy: "-")
                guard parts.count == 2, isValidIPv4(parts[0]) else { throw bad }
                let start = parts[0], end = parts[1]
                let first = Int(start.split(separator: ".")[3])!
                var last: Int
                if isValidIPv4(end) {
                    guard end.split(separator: ".").prefix(3) == start.split(separator: ".").prefix(3) else {
                        throw InputError(message: "A start-end range must stay within one /24: \(token)\nFor a larger block, use a subnet such as /23.")
                    }
                    last = Int(end.split(separator: ".")[3])!
                } else {
                    guard let value = number(end, 0...255) else { throw bad }
                    last = value
                }
                guard last >= first else { throw bad }
                total += last - first + 1
                target = "\(start)-\(last)"
            } else {
                guard isValidIPv4(token) else { throw bad }
                total += 1
            }
            targets.append(target)
        }

        if targets.isEmpty { throw InputError(message: "Enter an address, range or subnet to scan.") }
        if total > maxAddresses { throw InputError(message: "That is more than 65,536 addresses. Scan a smaller range.") }
        return targets
    }

    // The ports typed in the Ports box, such as "22, 8000-8010".
    static func parsePorts(_ text: String) throws -> Set<Int> {
        var ports = Set<Int>()
        let tidy = text.replacingOccurrences(of: "\\s*-\\s*", with: "-", options: .regularExpression)
        for token in split(tidy) {
            let ends = token.components(separatedBy: "-")
            guard ends.count <= 2,
                  let first = number(ends[0], 1...65535),
                  let last = number(ends[ends.count - 1], 1...65535),
                  first <= last else {
                throw InputError(message: "Not a valid port or port range: \(token)")
            }
            ports.formUnion(first...last)
        }
        return ports
    }

    // nmap's -p format. Empty means no port scan.
    static func portList(_ ports: Set<Int>) -> String {
        var ranges: [(Int, Int)] = []
        for port in ports.sorted() {
            if let last = ranges.last, last.1 == port - 1 {
                ranges[ranges.count - 1].1 = port
            } else {
                ranges.append((port, port))
            }
        }
        return ranges.map { $0.0 == $0.1 ? "\($0.0)" : "\($0.0)-\($0.1)" }.joined(separator: ",")
    }

    static func arguments(targets: [String], ports: Set<Int>, flags: [String]) throws -> [String] {
        // XML to stdout; -v includes hosts that are down.
        var arguments = ["-oX", "-", "-v", "--stats-every", "1s"] + flags
        if ports.isEmpty {
            if flags.contains("-sV") { throw InputError(message: "-sV needs ports to scan. Tick 80/443 or enter a port.") }
            arguments.append("-sn")
        } else {
            arguments += ["-p", portList(ports)]
        }
        return arguments + targets
    }
}
