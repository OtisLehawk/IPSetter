//
//  Updates.swift
//  IPSetter
//

import Foundation

// Numbers separated by dots, where 1.2 equals 1.2.0.
struct AppVersion: Comparable {
    let parts: [Int]

    init?(_ text: String) {
        let words = text.split(separator: ".", omittingEmptySubsequences: false)
        let numbers = words.compactMap { $0.allSatisfy { $0.isASCII && $0.isNumber } ? Int($0) : nil }
        guard !words.isEmpty, numbers.count == words.count else { return nil }
        parts = numbers
    }

    private func part(_ index: Int) -> Int { index < parts.count ? parts[index] : 0 }

    static func == (a: AppVersion, b: AppVersion) -> Bool { !(a < b) && !(b < a) }

    static func < (a: AppVersion, b: AppVersion) -> Bool {
        for index in 0..<max(a.parts.count, b.parts.count) where a.part(index) != b.part(index) {
            return a.part(index) < b.part(index)
        }
        return false
    }

    // A build made by hand has no version of its own.
    var title: String { parts.allSatisfy { $0 == 0 } ? "dev" : "v" + parts.map(String.init).joined(separator: ".") }
}

struct AppRelease {
    let version: AppVersion
    let url: URL
    let sha256: String  // as published by GitHub

    private struct Answer: Decodable {
        struct Asset: Decodable {
            let name: String
            let digest: String?
            let browser_download_url: String
        }
        let tag_name: String
        let assets: [Asset]
    }

    static func parse(_ data: Data) throws -> AppRelease {
        guard let answer = try? JSONDecoder().decode(Answer.self, from: data),
              let version = AppVersion(answer.tag_name.hasPrefix("v") ? String(answer.tag_name.dropFirst()) : answer.tag_name) else {
            throw InputError(message: "GitHub's answer was not understood.")
        }
        guard let asset = answer.assets.first(where: { $0.name == "IPSetter-macOS.zip" }),
              asset.browser_download_url.hasPrefix("https://github.com/OtisLehawk/IPSetter/releases/download/"),
              let url = URL(string: asset.browser_download_url),
              let digest = asset.digest, digest.hasPrefix("sha256:") else {
            throw InputError(message: "The latest release has no download for macOS.")
        }
        return AppRelease(version: version, url: url, sha256: String(digest.dropFirst(7)).lowercased())
    }
}

enum NmapVersion {
    // From nmap.org's download page.
    static func latest(inPage page: String) -> AppVersion? {
        matches("nmap-([0-9]+\\.[0-9]+)\\.dmg", in: page).compactMap { AppVersion($0) }.max()
    }

    // From "nmap --version".
    static func installed(inOutput output: String) -> AppVersion? {
        matches("Nmap version ([0-9]+\\.[0-9]+)", in: output).first.flatMap { AppVersion($0) }
    }

    private static func matches(_ pattern: String, in text: String) -> [String] {
        guard let expression = try? NSRegularExpression(pattern: pattern) else { return [] }
        return expression.matches(in: text, range: NSRange(text.startIndex..., in: text))
            .compactMap { Range($0.range(at: 1), in: text).map { String(text[$0]) } }
    }
}
