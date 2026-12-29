//
//  ContentView.swift
//  IPSetter
//
//  Created by Otis Lehawk on 9/17/23.
//

import SwiftUI

//The IP Setter tab
struct ContentView: View {
    @Binding var preferredDevice: String   // shared with the scanner, to pick its starting subnet

    @State private var services: [NetworkService] = [] //Used for Int. Dropdown
    @State private var addresses: [String: String] = [:] // device -> IP, for connected devices
    @State private var devices: Set<String> = [] // to notice adapters being added or removed
    @State private var selectedInterface: NetworkService? = nil
    @State private var presets = Preset.load()
    @State private var isPresetsViewVisible = false
    @State private var isUpdateViewVisible = false
    @State private var ipAddress = ""
    @State private var selectedSubnet: String = "255.255.255.0" // Initialize with a default value
    @State private var gatewayLastOctet: String = "1" // Initialize with "1"
    @State private var DHCPcheck = false // Track the checkbox state
    @State private var errorMessage = ""
    @State private var showError = false
    @State private var addressInUse: String?
    @State private var applying = false
    @State private var applied = 0 // counts up, so that each success gets its full time on screen
    @State private var showApplied = false
    @State private var totalTimesUsed = UserDefaults.standard.integer(forKey: "totalTimesUsed")
    @State private var keystrokesSaved = UserDefaults.standard.integer(forKey: "keystrokesSaved")
    @State private var isStatsViewVisible = false
    @State private var resetCounters = false

    init(preferredDevice: Binding<String>) {
        _preferredDevice = preferredDevice
    }

    private static let ticker = Timer.publish(every: 1, on: .main, in: .common).autoconnect()

    let subnetOptions: [(String, String)] = [
        ("/30", "255.255.255.252"),
        ("/29", "255.255.255.248"),
        ("/28", "255.255.255.240"),
        ("/27", "255.255.255.224"),
        ("/26", "255.255.255.192"),
        ("/25", "255.255.255.128"),
        ("/24", "255.255.255.0"),
        ("/23", "255.255.254.0"),
        ("/22", "255.255.252.0"),
        ("/21", "255.255.248.0"),
        ("/20", "255.255.240.0"),
        ("/19", "255.255.224.0"),
        ("/18", "255.255.192.0"),
        ("/17", "255.255.128.0"),
        ("/16", "255.255.0.0")]

    // Connected interfaces first.
    private var sortedServices: [NetworkService] {
        services.filter { addresses[$0.device] != nil } + services.filter { addresses[$0.device] == nil }
    }

    private var typedGateway: String? {
        !DHCPcheck && isValidIPv4(ipAddress) ? buildGateway(ip: ipAddress, lastOctet: gatewayLastOctet) : nil
    }

    var body: some View {
        VStack(alignment: .center, spacing: 20.0) {
            // Dropdown to select network interface/service
            HStack {
                Picker("Select Interface", selection: $selectedInterface) {
                    Text("Select an Interface").tag(nil as NetworkService?)
                    ForEach(sortedServices, id: \.self) { service in
                        Label {
                            Text(title(of: service))
                        } icon: {
                            Image(nsImage: dotImage(addresses[service.device] == nil ? .gray : .systemGreen))
                        }
                        .labelStyle(.titleAndIcon)
                        .tag(service as NetworkService?)
                    }
                }
                .frame(width: 420.0)
                .onChange(of: selectedInterface) { service in
                    preferredDevice = service?.device ?? ""
                }

                Button(action: { fetchNetworkInterfaces() }) {
                    Label("Refresh", systemImage: "arrow.clockwise.circle")
                }
            }

            // Dropdown to select preset IPs
            HStack {
                Picker("Preset IPs", selection: $ipAddress) {
                    Text("").tag("") // no preset
                    ForEach(presets) { preset in
                        Text(preset.title).tag(preset.ip)
                    }
                }
                .frame(width: 340.0)
                .disabled(DHCPcheck)

                Button {
                    isPresetsViewVisible = true
                } label: {
                    Image(systemName: "gear").foregroundColor(.green)
                }
                .buttonStyle(.plain)
                .help("Edit preset IPs")
            }

            // DHCP Checkbox and IP Textfield
            HStack {
                Toggle("DHCP", isOn: $DHCPcheck)
                    .onChange(of: DHCPcheck) { enabled in
                        if enabled {
                            ipAddress = ""
                            selectedSubnet = "255.255.255.0" // Reset to the default subnet
                        }
                    }
                TextField("Enter IP Address", text: $ipAddress)
                    .frame(width: 200.0)
                    .textFieldStyle(.roundedBorder)
                    .disabled(DHCPcheck)

                if !DHCPcheck && !ipAddress.isEmpty && !isValidIPv4(ipAddress) {
                    Text("Invalid IP Address")
                        .foregroundColor(.red)
                        .font(.caption)
                }
            }

            // Dropdown to select subnet
            Picker("Subnet", selection: $selectedSubnet) {
                ForEach(subnetOptions, id: \.0) { option in
                    Text("\(option.0), \(option.1)").tag(option.1)
                }
            }
            .frame(width: 300.0)
            .disabled(DHCPcheck)

            //Gateway
            HStack {
                // Text box for the last octet of the gateway
                Text("Gateway:")
                TextField("1", text: $gatewayLastOctet)
                    .textFieldStyle(.roundedBorder)
                    .frame(width: 50)
                    .disabled(DHCPcheck)
            }

            Text("Current IP Address: \(selectedInterface.flatMap { addresses[$0.device] } ?? "")")

            HStack {
                Button("Cancel") {
                    NSApplication.shared.terminate(nil)
                }
                Button(showApplied ? "Applied" : "Apply") {
                    apply()
                }
                .buttonStyle(.borderedProminent)
                .tint(showApplied ? .green : .blue)
                .disabled(applying)
            }

            // Pinging is optional, so it sits apart below a divider.
            Divider().frame(width: 420)
            PingSection(typedGateway: typedGateway, service: selectedInterface?.name)

            HStack {
                Button(Updater.current.title) {
                    isUpdateViewVisible = true
                }
                .buttonStyle(.plain)
                .foregroundColor(.green)
                .help("Check for updates")

                Spacer()
                Button {
                    openNetworkPreferencePane()
                } label: {
                    Image(systemName: "gear").foregroundColor(.green)
                }
                .buttonStyle(.plain)
                .help("Open Network Settings")

                Button {
                    runpingGoogleScript()
                } label: {
                    Image(systemName: "network").foregroundColor(.green)
                }
                .buttonStyle(.plain)
                .help("Open Terminal and Ping Google")

                Button {
                    isStatsViewVisible = true
                } label: {
                    Image(systemName: "engine.combustion").foregroundColor(.green)
                }
                .buttonStyle(.plain)
                .help("Stats For Nerds")
            }
        }
        .padding()
        .padding(.top, 10)
        .onAppear { fetchNetworkInterfaces() }
        .onReceive(Self.ticker) { _ in
            let current = activeAddresses()
            if current != addresses { addresses = current }
            // A newly plugged in adapter brings a new service with it.
            if Set(current.keys) != devices {
                devices = Set(current.keys)
                fetchNetworkInterfaces()
            }
        }
        .onChange(of: resetCounters) { _ in
            totalTimesUsed = 0
            keystrokesSaved = 0
            saveStats()
        }
        .alert("Error", isPresented: $showError) {
            Button("OK", role: .cancel) {}
        } message: {
            Text(errorMessage)
        }
        .alert("Address in use", isPresented: Binding(get: { addressInUse != nil }, set: { if !$0 { addressInUse = nil } })) {
            Button("Use anyway", role: .destructive) { apply(evenIfInUse: true) }
            Button("Cancel", role: .cancel) {}
        } message: {
            Text("Another device on this network is already using \(addressInUse ?? "this address").\n\nIf you use it too, both devices may lose their connection.")
        }
        .sheet(isPresented: $isUpdateViewVisible) {
            UpdateView()
        }
        .sheet(isPresented: $isPresetsViewVisible) {
            PresetsView(presets: $presets)
        }
        .sheet(isPresented: $isStatsViewVisible) {
            StatsView(isStatsViewVisible: $isStatsViewVisible, resetCounters: $resetCounters, totalTimesUsed: totalTimesUsed, keystrokesSaved: keystrokesSaved)
        }
    }

    private func title(of service: NetworkService) -> String {
        let name = "\(service.name) (\(service.device))"
        guard let address = addresses[service.device] else { return name }
        return "\(name)   \(address)"
    }

    private func fetchNetworkInterfaces() {
        DispatchQueue.global(qos: .userInitiated).async {
            let found = listNetworkServices()
            DispatchQueue.main.async {
                addresses = activeAddresses()
                services = found
                if let selected = selectedInterface, !found.contains(selected) { selectedInterface = nil }
            }
        }
    }

    private func apply(evenIfInUse: Bool = false) {
        let ip = ipAddress.trimmingCharacters(in: .whitespaces)
        guard let service = selectedInterface, DHCPcheck || isValidIPv4(ip) else {
            show("Please select an interface and provide a valid IP address.")
            return
        }

        let arguments: [String]
        if DHCPcheck {
            arguments = ["-setdhcp", service.name]
        } else {
            let gateway = buildGateway(ip: ip, lastOctet: gatewayLastOctet)
            if !gateway.isEmpty && !isValidIPv4(gateway) {
                show("The gateway's last octet must be between 0 and 255, or blank for no gateway.")
                return
            }
            arguments = ["-setmanual", service.name, ip, selectedSubnet] + (gateway.isEmpty ? [] : [gateway])
        }

        let counts = !DHCPcheck
        applying = true
        showApplied = false
        DispatchQueue.global(qos: .userInitiated).async {
            if counts && !evenIfInUse && isInUse(ip, device: service.device) {
                DispatchQueue.main.async {
                    applying = false
                    addressInUse = ip
                }
                return
            }
            let result = runCommand("/usr/sbin/networksetup", arguments)
            DispatchQueue.main.async {
                applying = false
                if result.status != 0 {
                    show(result.output)
                    return
                }
                confirmApplied()
                if counts {
                    totalTimesUsed += 1
                    keystrokesSaved += 45
                    saveStats()
                }
            }
        }
    }

    // Turns the Apply button green for a moment.
    private func confirmApplied() {
        applied += 1
        showApplied = true
        let current = applied
        DispatchQueue.main.asyncAfter(deadline: .now() + 2.5) {
            if applied == current { showApplied = false }
        }
    }

    private func show(_ message: String) {
        errorMessage = message
        showError = true
    }

    private func saveStats() {
        UserDefaults.standard.set(totalTimesUsed, forKey: "totalTimesUsed")
        UserDefaults.standard.set(keystrokesSaved, forKey: "keystrokesSaved")
    }

    private func runpingGoogleScript() {
        guard let scriptPath = Bundle.main.path(forResource: "pingGoogle.scpt", ofType: nil) else { return }
        DispatchQueue.global().async { runCommand("/usr/bin/osascript", [scriptPath]) }
    }

    private func openNetworkPreferencePane() {
        NSWorkspace.shared.open(URL(fileURLWithPath: "/System/Library/PreferencePanes/Network.prefPane"))
    }
}
