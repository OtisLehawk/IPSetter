//
//  Csv.swift
//  IPSetter
//

import Foundation

enum Csv {
    static func line(_ values: [String]) -> String {
        values.map(field).joined(separator: ",") + "\r\n"
    }

    private static func field(_ text: String) -> String {
        var value = text
        // Names come from devices on the network. A leading quote mark stops a spreadsheet
        // from running one that is written as a formula.
        if let first = value.unicodeScalars.first, "=+-@\t\r".unicodeScalars.contains(first) { value = "'" + value }
        guard value.unicodeScalars.contains(where: { ",\"\r\n".unicodeScalars.contains($0) }) else { return value }
        return "\"" + value.replacingOccurrences(of: "\"", with: "\"\"") + "\""
    }
}
