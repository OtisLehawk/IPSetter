//
//  Presets.swift
//  IPSetter
//

import Foundation

// One entry of the Preset IPs list.
struct Preset: Codable, Identifiable {
    var id = UUID()
    var ip = ""
    var description = ""

    // The id only tells rows apart on screen, so it is not saved.
    private enum CodingKeys: String, CodingKey { case ip, description }

    var title: String { description.isEmpty ? ip : "\(ip)  -  \(description)" }

    // Used until the user saves a list of their own.
    static let defaults = [
        Preset(ip: "192.168.88.250", description: "Mikrotik"),
        Preset(ip: "192.168.1.250", description: "Common/Ubiquiti"),
        Preset(ip: "192.168.0.250", description: "TP-Link/D-Link"),
        Preset(ip: "169.254.1.250", description: "Cambium")
    ]

    private static let key = "presetIPs"

    static func load(from store: UserDefaults = .standard) -> [Preset] {
        guard let data = store.data(forKey: key),
              let saved = try? JSONDecoder().decode([Preset].self, from: data) else { return defaults }
        return saved
    }

    static func save(_ presets: [Preset], to store: UserDefaults = .standard) {
        if let data = try? JSONEncoder().encode(presets) { store.set(data, forKey: key) }
    }

    // Trims what was typed and drops empty rows. Throws if an address is missing, wrong or repeated.
    static func check(_ rows: [Preset]) throws -> [Preset] {
        var checked: [Preset] = []
        for row in rows {
            var preset = row
            preset.ip = row.ip.trimmingCharacters(in: .whitespaces)
            preset.description = row.description.trimmingCharacters(in: .whitespaces)
            if preset.ip.isEmpty && preset.description.isEmpty { continue }

            if preset.ip.isEmpty { throw InputError(message: "Enter an IP address for \"\(preset.description)\".") }
            if !isValidIPv4(preset.ip) { throw InputError(message: "Not a valid IP address: \(preset.ip)") }
            if checked.contains(where: { $0.ip == preset.ip }) {
                throw InputError(message: "This IP address is in the list twice: \(preset.ip)")
            }
            checked.append(preset)
        }
        return checked
    }
}
