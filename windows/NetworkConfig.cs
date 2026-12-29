using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Threading;

namespace IPSetter
{
    // Everything that reads or changes the network. Replaces the macOS "networksetup" calls with netsh.
    public static class NetworkConfig
    {
        // Connected adapters first.
        public static List<Adapter> ListInterfaces()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                         && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .Select(n => new Adapter
                {
                    Name = n.Name,
                    Description = n.Description,
                    Connected = n.OperationalStatus == OperationalStatus.Up,
                    Address = n.OperationalStatus != OperationalStatus.Up ? "" : n.GetIPProperties().UnicastAddresses
                        .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                        .Select(a => a.Address.ToString())
                        .FirstOrDefault() ?? ""
                })
                .OrderByDescending(a => a.Connected)
                .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }

        // The gateway Windows is using on this adapter right now, or "".
        public static string GetGateway(string interfaceName)
        {
            NetworkInterface nic = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => n.Name == interfaceName);
            if (nic == null || nic.OperationalStatus != OperationalStatus.Up) return "";

            return nic.GetIPProperties().GatewayAddresses
                .Where(g => g.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(g => g.Address.ToString())
                .FirstOrDefault(a => a != "0.0.0.0") ?? "";
        }

        public static string GetCurrentIPv4(string interfaceName)
        {
            NetworkInterface nic = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => n.Name == interfaceName);
            if (nic == null) return "";
            if (nic.OperationalStatus != OperationalStatus.Up) return "(not connected)";

            return string.Join(", ", nic.GetIPProperties().UnicastAddresses
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                .Select(a => a.Address.ToString())
                .ToArray());
        }

        // This PC's own IPv4 addresses and their MACs, which nmap does not report.
        public static Dictionary<string, string> LocalAddresses()
        {
            Dictionary<string, string> addresses = new Dictionary<string, string>();
            foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                string mac = string.Join(":", nic.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")).ToArray());
                foreach (UnicastIPAddressInformation address in nic.GetIPProperties().UnicastAddresses)
                    if (address.Address.AddressFamily == AddressFamily.InterNetwork)
                        addresses[address.Address.ToString()] = mac;
            }
            return addresses;
        }

        // The subnet of the named adapter (or else the first one with a gateway), as a suggested scan target.
        public static string LocalSubnet(string preferredName)
        {
            NetworkInterface nic = NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .OrderByDescending(n => n.Name == preferredName)
                .ThenByDescending(n => n.GetIPProperties().GatewayAddresses.Count > 0)
                .FirstOrDefault();
            if (nic == null) return "";

            UnicastIPAddressInformation address = nic.GetIPProperties().UnicastAddresses
                .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
            if (address == null || address.IPv4Mask == null) return "";

            byte[] ip = address.Address.GetAddressBytes();
            byte[] mask = address.IPv4Mask.GetAddressBytes();
            int prefix = 0;
            foreach (byte part in mask)
                for (int bit = 7; bit >= 0; bit--)
                    prefix += (part >> bit) & 1;
            // Never suggest more than 254 hosts; larger scans should be typed on purpose.
            if (prefix < 24) { prefix = 24; mask = new byte[] { 255, 255, 255, 0 }; }

            return string.Format("{0}.{1}.{2}.{3}/{4}",
                ip[0] & mask[0], ip[1] & mask[1], ip[2] & mask[2], ip[3] & mask[3], prefix);
        }

        [DllImport("iphlpapi.dll")]
        private static extern int SendARP(uint destination, uint source, byte[] mac, ref int length);

        // Whether another device on this adapter's own network already has the address. ARP also finds
        // devices that block ping. An address outside the current subnet cannot be checked beforehand.
        public static bool IsInUse(string interfaceName, string ipAddress)
        {
            if (LocalAddresses().ContainsKey(ipAddress)) return false; // this PC itself
            uint destination = ToNumber(IPAddress.Parse(ipAddress));
            uint source = 0;
            foreach (UnicastIPAddressInformation own in Addresses(interfaceName))
            {
                uint mask = own.IPv4Mask == null ? 0 : ToNumber(own.IPv4Mask);
                if (mask != 0 && ((ToNumber(own.Address) ^ destination) & mask) == 0) source = ToNumber(own.Address);
            }
            if (source == 0) return false;

            // A device answers within milliseconds; Windows takes about three seconds to give up.
            bool answered = false;
            Thread worker = new Thread(delegate()
            {
                byte[] mac = new byte[6];
                int length = mac.Length;
                answered = SendARP(destination, source, mac, ref length) == 0 && length > 0;
            });
            worker.IsBackground = true;
            worker.Start();
            return worker.Join(1000) && answered;
        }

        // Whether Windows refused the address after it was set, because another device has it.
        public static bool IsDuplicate(string interfaceName, string ipAddress)
        {
            return Addresses(interfaceName).Any(a => a.Address.ToString() == ipAddress
                && a.DuplicateAddressDetectionState == DuplicateAddressDetectionState.Duplicate);
        }

        private static IEnumerable<UnicastIPAddressInformation> Addresses(string interfaceName)
        {
            NetworkInterface nic = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => n.Name == interfaceName && n.OperationalStatus == OperationalStatus.Up);
            if (nic == null) return new UnicastIPAddressInformation[0];
            return nic.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork);
        }

        // In the byte order SendARP wants.
        private static uint ToNumber(IPAddress address)
        {
            return BitConverter.ToUInt32(address.GetAddressBytes(), 0);
        }

        // Exactly four dot-separated numbers, each 0-255.
        public static bool IsValidIPv4(string text)
        {
            string[] parts = (text ?? "").Split('.');
            if (parts.Length != 4) return false;

            foreach (string part in parts)
            {
                if (part.Length < 1 || part.Length > 3) return false;
                if (part.Any(c => c < '0' || c > '9')) return false;
                if (int.Parse(part) > 255) return false;
            }
            return true;
        }

        // First three octets of the IP plus the chosen last octet. A blank last octet means "no gateway".
        public static string BuildGateway(string ipAddress, string lastOctet)
        {
            if (!IsValidIPv4(ipAddress) || string.IsNullOrEmpty(lastOctet)) return "";
            return ipAddress.Substring(0, ipAddress.LastIndexOf('.') + 1) + lastOctet;
        }

        public static string StaticArguments(string interfaceName, string ipAddress, string mask, string gateway)
        {
            return string.Format("interface ipv4 set address name=\"{0}\" source=static address={1} mask={2} gateway={3}",
                interfaceName, ipAddress, mask, gateway.Length == 0 ? "none" : gateway);
        }

        public static string DhcpArguments(string interfaceName)
        {
            return string.Format("interface ipv4 set address name=\"{0}\" source=dhcp", interfaceName);
        }

        // Returns null on success, otherwise the message to show the user.
        public static string RunNetsh(string arguments)
        {
            ProcessStartInfo info = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "netsh.exe"), arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;

            using (Process process = Process.Start(info))
            {
                string output = process.StandardOutput.ReadToEnd().Trim();
                process.WaitForExit();

                if (process.ExitCode == 0) return null;
                // netsh reports a failure when switching an adapter to DHCP that already uses it.
                if (output.IndexOf("DHCP is already enabled", StringComparison.OrdinalIgnoreCase) >= 0) return null;
                return output.Length > 0 ? output : "netsh failed with exit code " + process.ExitCode;
            }
        }
    }
}
