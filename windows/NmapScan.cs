using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace IPSetter
{
    // Listed best first, which is also the sort order of the Status column.
    public enum HostStatus { Match, Web, Up, Unknown, Down }

    public class ScanHost
    {
        public string Ip = "";
        public string Name = "";
        public string Mac = "";
        public string Vendor = "";
        public string Ports = "";
        public string Os = "";
        public double? Milliseconds;
        public HostStatus Status = HostStatus.Down;

        public readonly SortedSet<int> OpenPorts = new SortedSet<int>();
        public readonly HashSet<int> SecurePorts = new HashSet<int>(); // open ports that expect https
        public readonly Dictionary<int, string> PortStates = new Dictionary<int, string>();
        public string OtherPortState = ""; // state nmap gives for the ports it does not list one by one

        // Filled in by CheckPorts: what happened on the ports the user typed.
        public string Wanted = "";
        public bool WantedOpen;

        public bool HasWeb { get { return OpenPorts.Contains(80) || OpenPorts.Contains(443); } }

        public void CheckPorts(ICollection<int> wanted)
        {
            if (wanted.Count == 0 || Status == HostStatus.Down) return;

            List<int> open = wanted.Where(p => OpenPorts.Contains(p)).ToList();
            WantedOpen = open.Count > 0;
            if (WantedOpen) Status = HostStatus.Match;

            // A few ports are each reported, open ones first. For long lists only the open ones are.
            if (wanted.Count <= 4)
                Wanted = string.Join(", ", wanted.OrderBy(p => OpenPorts.Contains(p) ? 0 : 1).Select(p => p + " " + State(p)).ToArray());
            else if (WantedOpen)
                Wanted = string.Join(", ", open.Select(p => p.ToString()).ToArray()) + " open";
            else
                Wanted = "none of " + wanted.Count + " open";
        }

        private string State(int port)
        {
            string state;
            if (PortStates.TryGetValue(port, out state)) return state;
            return OtherPortState.Length > 0 ? OtherPortState : "not open";
        }

        // Ports that no web browser will talk to.
        private static readonly int[] NotWeb = { 21, 22, 23, 25, 53, 110, 135, 139, 143, 445, 3389 };

        // Addresses worth opening in a browser, best first: the typed ports, then 443, 80 and the rest.
        public List<string> Links(ICollection<int> wanted)
        {
            return OpenPorts.Where(p => !NotWeb.Contains(p))
                .OrderBy(p => wanted.Contains(p) ? 0 : p == 443 ? 1 : p == 80 ? 2 : 3)
                .Select(p => Link(p))
                .ToList();
        }

        private string Link(int port)
        {
            bool secure = SecurePorts.Contains(port) || port == 443 || port == 8443;
            bool standard = port == (secure ? 443 : 80);
            return (secure ? "https://" : "http://") + Ip + (standard ? "" : ":" + port);
        }
    }

    // One run of nmap. Results are handed over host by host while it is still running.
    public class NmapScan
    {
        private readonly string program;
        private readonly string arguments;
        private readonly object gate = new object();
        private Process process;
        private volatile bool stopped;

        public NmapScan(string program, string arguments)
        {
            this.program = program;
            this.arguments = arguments;
        }

        public bool Stopped { get { return stopped; } }

        // Only Program Files is searched: this app runs as administrator, so it must not run
        // whatever "nmap.exe" happens to be first on the PATH.
        public static string Find()
        {
            foreach (Environment.SpecialFolder folder in new[] { Environment.SpecialFolder.ProgramFilesX86, Environment.SpecialFolder.ProgramFiles })
            {
                string path = Path.Combine(Environment.GetFolderPath(folder), "Nmap", "nmap.exe");
                if (File.Exists(path)) return path;
            }
            return null;
        }

        // Blocks until nmap exits. Returns null on success, otherwise the message to show.
        public string Run(Action<ScanHost> found, Action<string> progress)
        {
            ProcessStartInfo info = new ProcessStartInfo(program, arguments);
            info.UseShellExecute = false;
            info.CreateNoWindow = true;
            info.RedirectStandardOutput = true;
            info.RedirectStandardError = true;
            info.StandardOutputEncoding = Encoding.UTF8;

            StringBuilder errors = new StringBuilder();
            lock (gate)
            {
                if (stopped) return null;
                process = Process.Start(info);
            }
            try
            {
                process.ErrorDataReceived += delegate(object sender, DataReceivedEventArgs e)
                {
                    if (e.Data != null) lock (errors) errors.AppendLine(e.Data);
                };
                process.BeginErrorReadLine();
                Read(process.StandardOutput, found, progress);
                process.WaitForExit();

                if (stopped || process.ExitCode == 0) return null;
                lock (errors)
                    return errors.Length > 0 ? errors.ToString().Trim() : "nmap failed with exit code " + process.ExitCode;
            }
            finally
            {
                lock (gate)
                {
                    process.Dispose();
                    process = null;
                }
            }
        }

        public void Stop()
        {
            lock (gate)
            {
                stopped = true;
                try { if (process != null && !process.HasExited) process.Kill(); }
                catch (InvalidOperationException) { } // it had just exited
                catch (System.ComponentModel.Win32Exception) { }
            }
        }

        // Picks complete <host> elements and progress lines out of nmap's XML as it arrives.
        public static void Read(TextReader output, Action<ScanHost> found, Action<string> progress)
        {
            StringBuilder host = null;
            string line;
            while ((line = output.ReadLine()) != null)
            {
                if (host == null)
                {
                    if (line.StartsWith("<host ") || line.StartsWith("<host>")) host = new StringBuilder();
                    else if (line.StartsWith("<taskprogress ")) ReportProgress(line, progress);
                }
                if (host == null) continue;

                host.AppendLine(line);
                if (!line.Contains("</host>")) continue;

                string xml = host.ToString();
                host = null;
                try
                {
                    ScanHost result = ParseHost(xml.Substring(0, xml.IndexOf("</host>") + 7));
                    if (result.Ip.Length > 0) found(result);
                }
                catch (XmlException) { } // cut off because the scan was stopped
            }
        }

        private static void ReportProgress(string line, Action<string> progress)
        {
            try
            {
                XElement task = XElement.Parse(line.Trim());
                progress(Attribute(task, "task") + " " + Attribute(task, "percent") + "%");
            }
            catch (XmlException) { }
        }

        public static ScanHost ParseHost(string xml)
        {
            XElement element = XElement.Parse(xml);
            ScanHost host = new ScanHost();

            foreach (XElement address in element.Elements("address"))
            {
                if (Attribute(address, "addrtype") == "ipv4") host.Ip = Attribute(address, "addr");
                else if (Attribute(address, "addrtype") == "mac")
                {
                    host.Mac = Attribute(address, "addr");
                    host.Vendor = Attribute(address, "vendor");
                }
            }

            XElement name = element.Elements("hostnames").Elements("hostname").FirstOrDefault();
            if (name != null) host.Name = Attribute(name, "name");

            XElement times = element.Element("times");
            int microseconds;
            if (times != null && int.TryParse(Attribute(times, "srtt"), out microseconds) && microseconds >= 0)
                host.Milliseconds = microseconds / 1000.0;

            XElement match = element.Elements("os").Elements("osmatch").FirstOrDefault();
            if (match != null) host.Os = Attribute(match, "name") + " (" + Attribute(match, "accuracy") + "%)";

            List<string> open = new List<string>();
            bool answered = false;
            foreach (XElement port in element.Elements("ports").Elements("port"))
            {
                XElement state = port.Element("state");
                if (state == null) continue;
                string value = Attribute(state, "state");
                if (value == "open" || value == "closed") answered = true;
                string number = Attribute(port, "portid");
                int portNumber;
                if (!int.TryParse(number, out portNumber)) continue;
                host.PortStates[portNumber] = value;
                if (value != "open") continue;

                host.OpenPorts.Add(portNumber);
                XElement service = port.Element("service");
                // product and version are only present after -sV
                string detail = service == null ? "" : (Attribute(service, "product") + " " + Attribute(service, "version")).Trim();
                open.Add(detail.Length > 0 ? number + " (" + detail + ")" : number);
                if (service != null && Attribute(service, "tunnel") == "ssl") host.SecurePorts.Add(portNumber);
            }
            host.Ports = string.Join(", ", open.ToArray());

            List<XElement> others = element.Elements("ports").Elements("extraports").ToList();
            if (others.Count == 1) host.OtherPortState = Attribute(others[0], "state");

            XElement status = element.Element("status");
            if (status == null || Attribute(status, "state") != "up") host.Status = HostStatus.Down;
            else if (host.HasWeb) host.Status = HostStatus.Web;
            // With -Pn nmap calls every address "up"; without any reply we do not actually know.
            else if (Attribute(status, "reason") == "user-set" && host.Mac.Length == 0 && !answered) host.Status = HostStatus.Unknown;
            else host.Status = HostStatus.Up;

            return host;
        }

        private static string Attribute(XElement element, string name)
        {
            XAttribute attribute = element.Attribute(name);
            return attribute == null ? "" : attribute.Value;
        }
    }
}
