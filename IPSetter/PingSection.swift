//
//  PingSection.swift
//  IPSetter
//

import SwiftUI

// Live ping of the gateway, or of an address of the user's choosing: green when it answers, red when not.
struct PingSection: View {
    let typedGateway: String?   // the gateway about to be applied, if an IP has been entered
    let service: String?        // otherwise the selected service's current router is used

    @State private var useGateway = true
    @State private var customIP = ""
    @State private var color = Color.gray
    @State private var result = "no gateway"
    @State private var shownTarget = ""
    @State private var waiting = false

    init(typedGateway: String?, service: String?) {
        self.typedGateway = typedGateway
        self.service = service
    }

    private static let ticker = Timer.publish(every: 1, on: .main, in: .common).autoconnect()
    private static let help = """
        Pings a device once a second so you can see when it comes up.
        Green: it replied, with the reply time. Red: no reply.

        Gateway: pings the gateway set above. With DHCP, or no IP entered, it pings the selected interface's current gateway.

        Custom IP: type an address to ping that instead, for example a new Ubiquiti device at 192.168.1.20.

        Optional: this does not change any settings. Some devices block ping.
        """

    var body: some View {
        HStack(spacing: 8) {
            Text("Ping")
                .help(Self.help)
            Toggle("Gateway", isOn: $useGateway)
                .toggleStyle(.checkbox)
                .onChange(of: useGateway) { checked in
                    if checked { customIP = "" }
                    tick()
                }
            TextField("Custom IP", text: $customIP)
                .textFieldStyle(.roundedBorder)
                .frame(width: 120)
                .onChange(of: customIP) { text in
                    if !text.isEmpty { useGateway = false }
                    tick()
                }
            Circle()
                .fill(color)
                .frame(width: 12, height: 12)
            HStack(spacing: 8) {
                Text(result)
                if !shownTarget.isEmpty {
                    Button {
                        if let url = URL(string: "http://\(shownTarget)") { NSWorkspace.shared.open(url) }
                    } label: {
                        Image(systemName: "network").foregroundColor(.green)
                    }
                    .buttonStyle(.plain)
                    .help("Open this address in the browser")
                }
            }
            .frame(width: 110, alignment: .leading)
        }
        .onReceive(Self.ticker) { _ in tick() }
    }

    private func tick() {
        guard !waiting else { return }
        waiting = true

        let gatewayMode = useGateway
        let custom = customIP.trimmingCharacters(in: .whitespaces)
        let typed = typedGateway
        let serviceName = service

        DispatchQueue.global(qos: .utility).async {
            var target = custom
            if gatewayMode {
                target = typed ?? serviceName.map { currentRouter(of: $0) } ?? ""
            }
            if !isValidIPv4(target) || target == "0.0.0.0" { target = "" }

            DispatchQueue.main.async {
                // Never leave the last address's colour showing against a new one.
                if target != shownTarget || target.isEmpty {
                    shownTarget = target
                    color = .gray
                    result = !target.isEmpty ? "..." : useGateway ? "no gateway" : "enter an address"
                }
            }
            let reply = target.isEmpty ? nil : pingOnce(target)

            DispatchQueue.main.async {
                waiting = false
                // Drop the answer if the choice changed while the ping was out.
                guard !target.isEmpty, gatewayMode == useGateway,
                      gatewayMode || custom == customIP.trimmingCharacters(in: .whitespaces) else { return }
                if let milliseconds = reply {
                    color = .green
                    result = milliseconds < 1 ? "<1 ms" : "\(Int(milliseconds.rounded())) ms"
                } else {
                    color = .red
                    result = "no reply"
                }
            }
        }
    }
}
