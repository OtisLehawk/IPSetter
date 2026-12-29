//
//  UpdateView.swift
//  IPSetter
//

import AppKit
import CryptoKit
import SwiftUI

// Finds the latest release on GitHub and puts it in place of the running app.
enum Updater {
    static let current = AppVersion(Bundle.main.object(forInfoDictionaryKey: "CFBundleShortVersionString") as? String ?? "") ?? AppVersion("0")!

    static func latestRelease() async throws -> AppRelease {
        try AppRelease.parse(try await fetch("https://api.github.com/repos/OtisLehawk/IPSetter/releases/latest"))
    }

    static func latestNmap() async -> AppVersion? {
        guard let page = try? await fetch("https://nmap.org/download.html") else { return nil }
        return NmapVersion.latest(inPage: String(decoding: page, as: UTF8.self))
    }

    static func update(to release: AppRelease) async throws {
        let zip = try await fetch(release.url.absoluteString)
        // Only install exactly what GitHub published.
        guard SHA256.hash(data: zip).map({ String(format: "%02x", $0) }).joined() == release.sha256 else {
            throw InputError(message: "The download was damaged, so it was not installed. Try again.")
        }
        try await Task.detached { try install(zip) }.value
    }

    private static func fetch(_ address: String) async throws -> Data {
        var request = URLRequest(url: URL(string: address)!, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: 15)
        request.setValue("IPSetter", forHTTPHeaderField: "User-Agent")
        let (data, response) = try await URLSession.shared.data(for: request)
        guard (response as? HTTPURLResponse)?.statusCode == 200 else {
            throw InputError(message: "The server did not answer as expected. Try again later.")
        }
        return data
    }

    private static func install(_ zip: Data) throws {
        let app = Bundle.main.bundleURL
        // macOS runs a downloaded app from a hidden read-only copy until it has been moved.
        if app.path.contains("/AppTranslocation/") {
            throw InputError(message: "Quit IPSetter, move it to the Applications folder and open it from there, then update.")
        }

        // On the same disk as the app, so that swapping them is a simple rename.
        let files = FileManager.default
        let folder = try files.url(for: .itemReplacementDirectory, in: .userDomainMask, appropriateFor: app, create: true)
        defer { try? files.removeItem(at: folder) }

        let archive = folder.appendingPathComponent("update.zip")
        try zip.write(to: archive)
        let unpacked = runCommand("/usr/bin/ditto", ["-x", "-k", archive.path, folder.path])
        let fresh = folder.appendingPathComponent("IPSetter.app")
        guard unpacked.status == 0, Bundle(url: fresh)?.bundleIdentifier == Bundle.main.bundleIdentifier else {
            throw InputError(message: "The update could not be unpacked. \(unpacked.output)")
        }
        _ = try files.replaceItemAt(app, withItemAt: fresh, options: .usingNewMetadataOnly)
    }

    // Opens the new version as soon as this one has gone.
    @MainActor
    static func restart() {
        let task = Process()
        task.executableURL = URL(fileURLWithPath: "/bin/sh")
        task.arguments = ["-c", "while kill -0 \"$1\" 2>/dev/null; do sleep 0.2; done; open \"$2\"", "sh",
                          String(ProcessInfo.processInfo.processIdentifier), Bundle.main.bundlePath]
        try? task.run()
        // An open sheet would otherwise stop the app from quitting.
        for window in NSApp.windows { window.preventsApplicationTerminationWhenModal = false }
        NSApp.terminate(nil)
    }
}

// Shows the installed and latest versions of the app and of Nmap, and updates the app.
struct UpdateView: View {
    @Environment(\.dismiss) private var dismiss
    @State private var release: AppRelease?
    @State private var appLatest = "Checking..."
    @State private var nmapInstalled = "Checking..."
    @State private var nmapLatest = "Checking..."
    @State private var nmapButton: String?
    @State private var status = "Checking for updates..."
    @State private var updating = false

    private var newer: Bool { release.map { $0.version > Updater.current } ?? false }

    var body: some View {
        VStack(alignment: .leading, spacing: 14) {
            Text("Updates").font(.headline)

            Grid(alignment: .leading, horizontalSpacing: 30, verticalSpacing: 6) {
                GridRow {
                    Text("")
                    Text("Installed")
                    Text("Latest")
                }
                .foregroundColor(.secondary)
                GridRow {
                    Text("IPSetter")
                    Text(Updater.current.title)
                    Text(appLatest).foregroundColor(newer ? .green : .primary)
                }
                GridRow {
                    Text("Nmap")
                    Text(nmapInstalled)
                    Text(nmapLatest)
                }
            }

            Text(status).fixedSize(horizontal: false, vertical: true)

            HStack {
                Spacer()
                if let title = nmapButton {
                    Button(title) { NSWorkspace.shared.open(URL(string: "https://nmap.org/download.html")!) }
                }
                Button("Close") { dismiss() }
                    .keyboardShortcut(.cancelAction)
                    .disabled(updating)
                Button("Update and restart") { update() }
                    .buttonStyle(.borderedProminent)
                    .tint(.blue)
                    .disabled(!newer || updating)
            }
        }
        .padding()
        .frame(width: 400)
        // Separate, so that trouble with one does not hold up the other.
        .task { await checkApp() }
        .task { await checkNmap() }
    }

    private func checkApp() async {
        do {
            let found = try await Updater.latestRelease()
            release = found
            appLatest = found.version.title
            status = found.version > Updater.current ? "A new version of IPSetter is available." : "IPSetter is up to date."
        } catch {
            appLatest = "Unknown"
            status = message(for: error)
        }
    }

    private func checkNmap() async {
        let program = NmapScan.find()
        var installed: AppVersion?
        if let program = program {
            installed = await Task.detached { NmapVersion.installed(inOutput: runCommand(program, ["--version"]).output) }.value
        }
        nmapInstalled = program == nil ? "Not installed" : installed?.title ?? "Unknown"

        let latest = await Updater.latestNmap()
        nmapLatest = latest?.title ?? "Unknown"
        if program == nil {
            nmapButton = "Get Nmap"
        } else if let installed = installed, let latest = latest, latest > installed {
            nmapButton = "Update Nmap"
        }
    }

    private func update() {
        guard let release = release else { return }
        updating = true
        status = "Downloading \(release.version.title)..."
        Task {
            do {
                try await Updater.update(to: release)
                Updater.restart()
            } catch {
                status = message(for: error)
                updating = false
            }
        }
    }

    private func message(for error: Error) -> String {
        if error is URLError { return "Could not reach the internet to check. Try again when you are connected." }
        return (error as? InputError)?.message ?? "The update could not be installed: \(error.localizedDescription)"
    }
}
