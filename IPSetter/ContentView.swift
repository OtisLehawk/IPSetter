//
//  ContentView.swift
//  IPSetter
//
//  Created by Otis Lehawk on 9/17/23.
//

import SwiftUI
import SystemConfiguration
import Foundation


struct NetworkInterface: Identifiable, Hashable {
    var id: String { "\(serviceName) - \(interfaceName)" }
    var serviceName: String
    var interfaceName: String
}


//Stores all the states of each variable
struct ContentView: View {
    @State private var selectedInterface: NetworkInterface? = nil //Used for Int. Dropdown
    @State private var interfaceOptions: [NetworkInterface] = [] //Used for Int. Dropdown
    @State private var isFetchingInterfaces = true // Track if interfaces are being fetched
    @State private var errorMessage = ""
    @State private var ipAddress = ""
    @State private var selectedSubnet: String = "255.255.255.0" // Initialize with a default value
    @State private var gatewayLastOctet: String = "1" // Initialize with "1"
    @State private var fullGateway: String = "" // Store the full gateway
    @State private var DHCPcheck = false // Track the checkbox state
    @State private var currentIpAddress = ""
    @State private var showErrorAlert = false
    @State private var totalTimesUsed = 0
    @State private var keystrokesSaved = 0
    @State private var isStatsViewVisible = false
    @State private var resetCounters = false // New @State property

    
    
    init() {
        let savedTotalTimesUsed = UserDefaults.standard.integer(forKey: "totalTimesUsed")
        let savedKeystrokesSaved = UserDefaults.standard.integer(forKey: "keystrokesSaved")
        _totalTimesUsed = State(initialValue: savedTotalTimesUsed)
        _keystrokesSaved = State(initialValue: savedKeystrokesSaved)
    }



    
    
    // Warns if an incorrect IP Is Used
    struct IPv4Address {
        let address: [Int]
        
        init?(_ addressString: String) {
            // Check if the input contains a subnet mask (e.g., "/24")
            if addressString.contains("/") {
                let parts = addressString.split(separator: "/")
                
                guard parts.count == 2,
                      let ipPart = parts.first,
                      let subnetMask = Int(parts[1]),
                      let ip = IPv4Address(String(ipPart)) else {
                    return nil // Invalid format
                }
                
                // Check if the IP address falls within the "169.254.1.0/24" range
                if subnetMask == 24 && ip.address.prefix(3) == [169, 254, 1] {
                    address = ip.address
                    return
                }
            }
            
            // Perform the regular IP address validation
            let parts = addressString.split(separator: ".").compactMap { Int($0) }
            
            guard parts.count == 4 else {
                return nil // Invalid IPv4 address
            }
            
            for part in parts {
                guard part >= 0 && part <= 255 else {
                    return nil // Invalid IPv4 address
                }
            }
            
            address = parts
        }
    }
    
    // Add your preset IPs here
    let presetIPs = [
        "",
        "192.168.88.250",
        "192.168.11.250",
        "192.168.1.250",
        "192.168.0.250",
        "169.254.1.250"]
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
    
    
    
    //Main App Body
    var body: some View {
        VStack(alignment: .center, spacing: 26.0) {
            //Text("Set IP Settings")
            //.font(.title)
            
            // Dropdown to select network interface/service
            HStack {
                Picker("Select Interface", selection: $selectedInterface) {
                    Text("Select an Interface").tag(nil as NetworkInterface?)
                    ForEach(interfaceOptions, id: \.self) { interface in
                        Text("\(interface.serviceName) \(interface.interfaceName)").tag(interface as NetworkInterface?)
                    }
                }
                
                .frame(width: 400.0)
                .pickerStyle(DefaultPickerStyle())
                .onChange(of: selectedInterface) { newValue in
                    // Update the current IP address when the interface is selected
                    if let selectedInterface = newValue {
                        if let currentIp = getCurrentIpAddress(for: selectedInterface) {
                            currentIpAddress = currentIp
                        }
                    }
                }
                Button(action: {
                    fetchNetworkInterfaces()
                }) {
                    Label("Refresh", systemImage: "arrow.clockwise.circle")
                }
            }
            .padding(.top, 30.0)
            
            
            
            // Dropdown to select preset IPs
            Picker("Preset IPs", selection: $ipAddress) {
                ForEach(presetIPs, id: \.self) { presetIP in
                    Text(presetIP).tag(presetIP)
                }
            }
            .frame(width: 300.0)
            .pickerStyle(DefaultPickerStyle())
            
            
            
            // DHCP Checkbox and IP Textfield
            HStack {
                Toggle("DHCP", isOn: $DHCPcheck)
                    .onChange(of: DHCPcheck) { newValue in
                        if newValue {
                            // When DHCP is enabled, clear the IP address, subnet, and gateway
                            ipAddress = presetIPs.first ?? "" // Set to a default value from presetIPs or an empty string
                            selectedSubnet = "255.255.255.0" // Reset to the default subnet
                            fullGateway = "" // Clear the gateway
                            errorMessage = "" // Clear the error message
                        }
                    }
                // Text box to enter IP address
                TextField("Enter IP Address", text: $ipAddress)
                    .frame(width: 200.0, height: 15.0)
                    .textFieldStyle(RoundedBorderTextFieldStyle())
                    .disabled(DHCPcheck) // Disable if the checkbox is checked
                    .onChange(of: ipAddress) { newValue in
                        if !DHCPcheck { // Only validate the IP address if DHCP is not enabled
                            if !isValidIPv4Address(ipAddress: newValue) {
                                errorMessage = "Invalid IP Address"
                            } else {
                                errorMessage = ""
                            }
                        } else {
                            errorMessage = "" // Clear the error message when DHCP is enabled
                        }
                        calculateFullGateway() // Call the function here
                    }
                // Display the error message if it's not empty and DHCP is not enabled
                if !errorMessage.isEmpty && !DHCPcheck {
                    Text(errorMessage)
                        .foregroundColor(.red)
                        .font(.caption)
                }
            }
            
            // Dropdown to select subnet
            Picker("Subnet", selection: $selectedSubnet) {
                ForEach(subnetOptions, id: \.0) { option in
                    let subnetMask = option.1 // Extract the subnet mask
                    Text("\(option.0), \(subnetMask)").tag(subnetMask) // Use subnetMask as the tag
                        .disabled(DHCPcheck) // Disable if the checkbox is checked
                }
                
            }
            .frame(width: 300.0)
            .pickerStyle(DefaultPickerStyle())
            .disabled(DHCPcheck) // Disable if the checkbox is checked

            
            //Gateway
            HStack {
                // Text box for the last octet of the gateway
                Text("Gateway:")
                TextField("1", text: $gatewayLastOctet)
                    .textFieldStyle(RoundedBorderTextFieldStyle())
                    .frame(width: 50)
                    .disabled(DHCPcheck) // Disable if the checkbox is checked
                    .onChange(of: gatewayLastOctet) { newValue in
                        calculateFullGateway() // Call the function here
                    }
            }
            
            //Current IP Text
            Text("Current IP Address: \(currentIpAddress)")
            
            // Buttons
            
            HStack {
                Button("Cancel") {
                    exit(0) // Close the application
                }
                
                
                // Apply button
                Button("Apply") {

                    if let selectedInterface = selectedInterface {
                        if DHCPcheck {
                            // Execute the DHCP command here
                            executeTerminalDHCPCommand(selectedInterface: selectedInterface)
                        } else if !ipAddress.isEmpty && !selectedSubnet.isEmpty && !fullGateway.isEmpty {
                            // Execute the terminal command
                            executeTerminalApplyCommand(selectedInterface: selectedInterface, ipAddress: ipAddress, selectedSubnet: selectedSubnet, fullGateway: fullGateway)
                            totalTimesUsed += 1
                            keystrokesSaved += 45
                            updateTotalTimesUsed(totalTimesUsed)
                            updateKeystrokesSaved(keystrokesSaved)
                        } else {
                            // Show error alert when necessary fields are not filled
                            showErrorAlert = true
                            return
                        }

                        // Update the current IP address after a 1-second delay
                        DispatchQueue.main.asyncAfter(deadline: .now() + 1) {
                            if let currentIp = getCurrentIpAddress(for: selectedInterface) {
                                currentIpAddress = currentIp
                            }
                        }
                    } else {
                        showErrorAlert = true
                    }
                }
                .background(Color(.displayP3, red: 0.0, green: 0.0, blue: 1.0))
                
                }

            
            Spacer() // Push everything to the top

                        HStack {
                            Spacer() // Push the button to the right
                            Button{
                                openNetworkPreferencePane()
                            } label: {
                                Image(systemName: "gear")
                                    .foregroundColor(.green)
                            }
                            .buttonStyle(PlainButtonStyle())
                            .help ("Open Network Settings")
                            
                            Button{
                                runpingGoogleScript()
                                
                            } label: {
                                Image(systemName: "network")
                                    .foregroundColor(.green)
                            }
                            .buttonStyle(PlainButtonStyle())
                            .help("Open Terminal and Ping Google")
                            Button{
                                isStatsViewVisible = true
                            } label: {
                                Image(systemName: "engine.combustion")
                                    .foregroundColor(.green)
                            }
                            .buttonStyle(PlainButtonStyle())
                            .help("Stats For Nerds")

                            
                        }
                        .padding(.top, -20.0)
                    }
        .padding()
        .onAppear {
            // Fetch network interfaces when the view appears
            fetchNetworkInterfaces()
        }
        .onChange(of: resetCounters) { newValue in
            if newValue {
                // Reset the counters and save the reset values to UserDefaults
                totalTimesUsed = 0
                keystrokesSaved = 0
                UserDefaults.standard.set(totalTimesUsed, forKey: "totalTimesUsed")
                UserDefaults.standard.set(keystrokesSaved, forKey: "keystrokesSaved")
            }
        }
        .alert(isPresented: $showErrorAlert) {
            Alert(
                title: Text("Error"),
                message: Text("Please select an interface and provide a valid IP address."),
                dismissButton: .default(Text("OK"))
            )
        }
        .onChange(of: ipAddress) { newValue in
            if let ip = IPv4Address(newValue) {
                let firstThreeOctets = ip.address.prefix(3).map { String($0) }.joined(separator: ".")
                fullGateway = "\(firstThreeOctets).\(gatewayLastOctet)"
            } else {
                fullGateway = ""
            }
        }
        .sheet(isPresented: $isStatsViewVisible) {
            // Present the StatsView in a separate sheet
            StatsView(isStatsViewVisible: $isStatsViewVisible, resetCounters: $resetCounters, totalTimesUsed: totalTimesUsed, keystrokesSaved: keystrokesSaved)
        }
    }

    
    func runpingGoogleScript() {
        let scriptName = "pingGoogle.scpt"
        let scriptPath = Bundle.main.path(forResource: scriptName, ofType: nil)

        if let scriptPath = scriptPath {
            let process = Process()
            process.launchPath = "/usr/bin/osascript"
            process.arguments = [scriptPath]

            process.launch()
            process.waitUntilExit()
        }
    }
    
    // Update and save the values to UserDefaults when they change
    private func updateTotalTimesUsed(_ newValue: Int) {
        totalTimesUsed = newValue
        UserDefaults.standard.set(totalTimesUsed, forKey: "totalTimesUsed")
    }

    private func updateKeystrokesSaved(_ newValue: Int) {
        keystrokesSaved = newValue
        UserDefaults.standard.set(keystrokesSaved, forKey: "keystrokesSaved")
    }
    
    func openNetworkPreferencePane() {
        let filePath = "/System/Library/PreferencePanes/Network.prefPane"
        let fileURL = URL(fileURLWithPath: filePath)
        
        if FileManager.default.fileExists(atPath: filePath) {
            let workspace = NSWorkspace.shared
            workspace.open(fileURL)
        } else {
            print("File does not exist at path: \(filePath)")
            // You can handle the case where the file does not exist as needed.
        }
    }
    
    //Get Current IP Address
    func getCurrentIpAddress(for interface: NetworkInterface) -> String? {
        let task = Process()
        task.launchPath = "/usr/sbin/networksetup"
        task.arguments = ["-getinfo", interface.serviceName]

        let pipe = Pipe()
        task.standardOutput = pipe
        task.standardError = pipe

        task.launch()
        task.waitUntilExit()

        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        if let output = String(data: data, encoding: .utf8) {
            // Split the output into lines
            let lines = output.components(separatedBy: "\n")

            // Search for the line that starts with "IP address:"
            for line in lines {
                if line.hasPrefix("IP address:") {
                    // Extract the IP address value
                    let ipAddressComponents = line.components(separatedBy: ":")
                    if ipAddressComponents.count >= 2 {
                        let ipAddress = ipAddressComponents[1].trimmingCharacters(in: .whitespaces)
                        return ipAddress
                    }
                }
            }
        }

        return nil
    }

    
    
    func calculateFullGateway() {
        if let ip = IPv4Address(ipAddress) {
            let firstThreeOctets = ip.address.prefix(3).map { String($0) }.joined(separator: ".")
            fullGateway = "\(firstThreeOctets).\(gatewayLastOctet)"
        } else {
            fullGateway = ""
        }
    }
    

    func executeTerminalApplyCommand(selectedInterface: NetworkInterface, ipAddress: String, selectedSubnet: String, fullGateway: String) {
        let task = Process()
        task.launchPath = "/usr/sbin/networksetup"
        task.arguments = ["-setmanual", selectedInterface.serviceName, ipAddress, selectedSubnet, fullGateway]
        //print task
        print("Task arguments: \(task.arguments ?? [])")
        let pipe = Pipe()
        task.standardOutput = pipe
        task.standardError = pipe
        
        task.launch()
        task.waitUntilExit()
        
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        if let output = String(data: data, encoding: .utf8) {
            print(output)
        }
    }
    
    func executeTerminalDHCPCommand(selectedInterface: NetworkInterface) {
        let task = Process()
        task.launchPath = "/usr/sbin/networksetup"
        task.arguments = ["-setdhcp", selectedInterface.serviceName]
        //print task
        print("Task arguments: \(task.arguments ?? [])")
        let pipe = Pipe()
        task.standardOutput = pipe
        task.standardError = pipe
        
        task.launch()
        task.waitUntilExit()
        
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        if let output = String(data: data, encoding: .utf8) {
            print(output)
        }
    }
    
    //Grab the network interfaces
    func fetchNetworkInterfaces() {
        isFetchingInterfaces = true
        
        let task = Process()
        task.launchPath = "/usr/sbin/networksetup"
        task.arguments = ["-listallnetworkservices"]
        
        let pipe = Pipe()
        task.standardOutput = pipe
        task.launch()
        
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        if let output = String(data: data, encoding: .utf8) {
            var interfaces: [NetworkInterface] = []
            
            let lines = output.components(separatedBy: "\n")
            for line in lines {
                let cleanedLine = line.trimmingCharacters(in: .whitespacesAndNewlines)
                
                // Skip the line starting with "An asterisk (*) denotes..."
                if cleanedLine.starts(with: "An asterisk (*) denotes") {
                    continue
                }
                

                
                if !cleanedLine.isEmpty {
                    // Debug print statements to inspect the intermediate results
                    print("Cleaned Line: \(cleanedLine)")
                    
                    let components = cleanedLine.components(separatedBy: " - ")
                    if let serviceName = components.first?.trimmingCharacters(in: .whitespacesAndNewlines) {
                        print("Service Name: \(serviceName)")
                        let interface = NetworkInterface(serviceName: serviceName, interfaceName: "")
                        interfaces.append(interface)
                    }
                }
            }
            interfaceOptions = interfaces
        }
        
        task.waitUntilExit()
        isFetchingInterfaces = false
    }


    
    
    
    func executeTerminalCommand() -> [NetworkInterface] {
        var interfaces: [NetworkInterface] = []
        
        let task = Process()
        task.launchPath = "/usr/sbin/networksetup"
        task.arguments = ["-listallhardwareports"]
        
        let pipe = Pipe()
        task.standardOutput = pipe
        task.launch()
        
        let data = pipe.fileHandleForReading.readDataToEndOfFile()
        if let output = String(data: data, encoding: .utf8) {
            let lines = output.components(separatedBy: "\n")
            for line in lines {
                // Process the output to extract interface data as needed
                // You need to parse the output and create NetworkInterface objects here
                // Example: line format is "Hardware Port: Wi-Fi, Device: en0"
                if let range = line.range(of: "Device: ") {
                    let interfaceName = line[range.upperBound...].trimmingCharacters(in: .whitespaces)
                    let serviceName = line.replacingOccurrences(of: "Device: \(interfaceName)", with:   "").trimmingCharacters(in: .whitespaces)
                    let networkInterface = NetworkInterface(serviceName: serviceName, interfaceName: interfaceName)
                    interfaces.append(networkInterface)
                }
            }
        }
        
        task.waitUntilExit()
        return interfaces
    }
    
    
    //Checks if correct IP is used
    func isValidIPv4Address(ipAddress: String) -> Bool {
        let parts = ipAddress.components(separatedBy: ".")
        
        // An IPv4 address should have exactly 4 parts
        guard parts.count == 4 else { return false }
        
        for part in parts {
            guard let number = Int(part), (0...255).contains(number) else {
                return false
            }
        }
        return true
    }
    
    
    
    struct ContentView_Previews: PreviewProvider {
        static var previews: some View {
            ContentView()
                
        }
    }
    
    struct NetworkInterface: Hashable {
        let serviceName: String
        let interfaceName: String
    }
}


