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
        WindowGroup("Lehawk's IPSetter") {
            RootView()
                .preferredColorScheme(.dark)
        }
        .windowResizability(.contentSize)
    }
}

struct RootView: View {
    private enum Page { case setter, scanner }

    // Reports the size of the whole page, so that the window can be fitted to it.
    private struct SizeKey: PreferenceKey {
        static var defaultValue = CGSize.zero
        static func reduce(value: inout CGSize, nextValue: () -> CGSize) { value = nextValue() }
    }

    @State private var page = Page.setter
    @State private var preferredDevice = ""
    @State private var setterSize = CGSize.zero
    @State private var scannerSize = CGSize(width: 1040, height: 660)
    @StateObject private var scanner = ScannerModel()

    var body: some View {
        VStack(spacing: 0) {
            Picker("", selection: $page) {
                Text("IP Setter").tag(Page.setter)
                Text("IP Scanner").tag(Page.scanner)
            }
            .pickerStyle(.segmented)
            .labelsHidden()
            .fixedSize()
            .padding(.top, 8)

            // The setter stays in place while hidden, so that what was typed is not lost.
            ContentView(preferredDevice: $preferredDevice)
                .frame(width: 600)
                .fixedSize(horizontal: false, vertical: true)
                .frame(height: page == .setter ? nil : 0)
                .clipped()
                .opacity(page == .setter ? 1 : 0)
                .disabled(page != .setter)

            if page == .scanner {
                ScannerView(model: scanner, preferredDevice: preferredDevice)
                    .frame(minWidth: 900, maxWidth: .infinity, minHeight: 500, maxHeight: .infinity)
            }
        }
        .background(GeometryReader { area in
            Color.clear.preference(key: SizeKey.self, value: area.size)
        })
        .onPreferenceChange(SizeKey.self) { size in
            guard page == .setter, size != setterSize else { return }
            setterSize = size
            fit(to: size)
        }
        .onChange(of: page) { selected in
            // The scanner needs a bigger window; go back to the small one afterwards.
            if selected == .setter {
                if let window = mainWindow { scannerSize = window.contentLayoutRect.size }
                fit(to: setterSize)
            } else {
                fit(to: scannerSize)
            }
        }
    }

    private var mainWindow: NSWindow? {
        NSApp.keyWindow ?? NSApp.windows.first { $0.isVisible }
    }

    // Grows and shrinks the window around the same spot.
    private func fit(to size: CGSize) {
        DispatchQueue.main.async {
            guard size.height > 0, let window = mainWindow else { return }
            // Whatever the title bar takes up is added on top of the content.
            let titleBar = window.frame.height - window.contentLayoutRect.height
            var frame = window.frame
            frame.size = CGSize(width: size.width, height: size.height + titleBar)
            frame.origin.x = window.frame.midX - frame.width / 2
            frame.origin.y = window.frame.maxY - frame.height
            window.setFrame(frame, display: true)
        }
    }
}
