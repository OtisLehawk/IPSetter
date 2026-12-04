using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace IPSetter
{
    // Everything that reads or changes the network. Replaces the macOS "networksetup" calls with netsh.
    public static class NetworkConfig
    {
        public static List<string> ListInterfaces()
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                         && n.NetworkInterfaceType != NetworkInterfaceType.Tunnel)
                .Select(n => n.Name)
                .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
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
