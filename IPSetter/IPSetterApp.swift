//
//  IPSetterApp.swift
//  IPSetter
//
//  Created by Otis Lehawk on 9/17/23.
//

import SwiftUI

final class AppDelegate: NSObject, NSApplicationDelegate {
    // As on Windows, closing the window ends the app.
    func applicationShouldTerminateAfterLastWindowClosed(_ sender: NSApplication) -> Bool { true }
}

@main
struct IPSetterApp: App {
    @NSApplicationDelegateAdaptor(AppDelegate.self) private var delegate

    var body: some Scene {
        WindowGroup {
            RootView()
                .preferredColorScheme(.dark)
        }
        .windowResizability(.contentMinSize)
    }
}

struct RootView: View {
    private enum Page { case setter, scanner }

    @State private var tab = Page.setter
    @State private var preferredDevice = ""
    @State private var scannerSize = CGSize(width: 1040, height: 660)
    @StateObject private var scanner = ScannerModel()

    private static let setterSize = CGSize(width: 600, height: 520)

    var body: some View {
        TabView(selection: $tab) {
            ContentView(preferredDevice: $preferredDevice)
                .tabItem { Text("IP Setter") }
                .tag(Page.setter)
            ScannerView(model: scanner, preferredDevice: preferredDevice)
                .tabItem { Text("IP Scanner") }
                .tag(Page.scanner)
        }
        .padding(.top, 8)
        .frame(minWidth: tab == .setter ? Self.setterSize.width : 900,
               minHeight: tab == .setter ? Self.setterSize.height : 540)
        .onChange(of: tab) { selected in
            // The scanner needs a bigger window; go back to the small one afterwards.
            DispatchQueue.main.async {
                guard let window = NSApp.keyWindow else { return }
                if selected == .setter { scannerSize = window.contentLayoutRect.size }
                resize(window, to: selected == .setter ? Self.setterSize : scannerSize)
            }
        }
    }

    // Grows and shrinks around the same spot.
    private func resize(_ window: NSWindow, to size: CGSize) {
        var frame = window.frameRect(forContentRect: NSRect(origin: .zero, size: size))
        frame.origin.x = window.frame.midX - frame.width / 2
        frame.origin.y = window.frame.maxY - frame.height
        window.setFrame(frame, display: true, animate: true)
    }
}
