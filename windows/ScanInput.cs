using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace IPSetter
{
    // Turns what the user typed into nmap arguments. Only checked values reach the command line.
    public static class ScanInput
    {
        private const int MaxAddresses = 65536;

        // Accepts 192.168.1.5, 192.168.1.0/24, 192.168.1.1-10 and 192.168.1.1-192.168.1.10, separated by commas.
        public static List<string> ParseTargets(string text)
        {
            string tidy = Regex.Replace((text ?? "").Trim(), @"\s*([-/])\s*", "$1");
            List<string> targets = new List<string>();
            long total = 0;

            foreach (string token in Split(tidy))
            {
                string target = token;
                int slash = token.IndexOf('/');
                int dash = token.IndexOf('-');

                if (slash >= 0)
                {
                    int prefix;
                    if (!NetworkConfig.IsValidIPv4(token.Substring(0, slash))
                        || !TryNumber(token.Substring(slash + 1), 16, 32, out prefix))
                        throw new FormatException("Not a valid subnet (use /16 to /32): " + token);
                    total += 1L << (32 - prefix);
                }
                else if (dash >= 0)
                {
                    string start = token.Substring(0, dash), end = token.Substring(dash + 1);
                    if (!NetworkConfig.IsValidIPv4(start)) throw BadTarget(token);

                    int first = int.Parse(start.Substring(start.LastIndexOf('.') + 1));
                    int last;
                    if (NetworkConfig.IsValidIPv4(end))
                    {
                        if (end.Substring(0, end.LastIndexOf('.')) != start.Substring(0, start.LastIndexOf('.')))
                            throw new FormatException("A start-end range must stay within one /24: " + token
                                + "\nFor a larger block, use a subnet such as /23.");
                        last = int.Parse(end.Substring(end.LastIndexOf('.') + 1));
                    }
                    else if (!TryNumber(end, 0, 255, out last)) throw BadTarget(token);

                    if (last < first) throw BadTarget(token);
                    total += last - first + 1;
                    target = start + "-" + last;
                }
                else
                {
                    if (!NetworkConfig.IsValidIPv4(token)) throw BadTarget(token);
                    total++;
                }
                targets.Add(target);
            }

            if (targets.Count == 0) throw new FormatException("Enter an address, range or subnet to scan.");
            if (total > MaxAddresses) throw new FormatException("That is more than 65,536 addresses. Scan a smaller range.");
            return targets;
        }

        // The ports typed in the Ports box, such as "22, 8000-8010".
        public static SortedSet<int> ParsePorts(string text)
        {
            SortedSet<int> ports = new SortedSet<int>();
            foreach (string token in Split(Regex.Replace(text ?? "", @"\s*-\s*", "-")))
            {
                string[] ends = token.Split('-');
                int first, last;
                if (ends.Length > 2
                    || !TryNumber(ends[0], 1, 65535, out first)
                    || !TryNumber(ends[ends.Length - 1], 1, 65535, out last)
                    || last < first)
                    throw new FormatException("Not a valid port or port range: " + token);
                for (int port = first; port <= last; port++) ports.Add(port);
            }
            return ports;
        }

        // Merges the typed ports with 80/443 into nmap's -p format. Empty means no port scan.
        public static string BuildPortList(string text, bool includeWebPorts)
        {
            SortedSet<int> ports = ParsePorts(text);
            if (includeWebPorts)
            {
                ports.Add(80);
                ports.Add(443);
            }

            List<string> ranges = new List<string>();
            int start = -1, previous = -1;
            foreach (int port in ports)
            {
                if (port != previous + 1)
                {
                    if (start >= 0) ranges.Add(Range(start, previous));
                    start = port;
                }
                previous = port;
            }
            if (start >= 0) ranges.Add(Range(start, previous));
            return string.Join(",", ranges.ToArray());
        }

        public static string BuildArguments(string targets, string ports, bool includeWebPorts, IList<string> flags)
        {
            List<string> hosts = ParseTargets(targets);
            string portList = BuildPortList(ports, includeWebPorts);

            // XML to stdout; -v includes hosts that are down.
            List<string> arguments = new List<string> { "-oX", "-", "-v", "--stats-every", "1s" };
            arguments.AddRange(flags);

            if (portList.Length == 0)
            {
                if (flags.Contains("-sV") || flags.Contains("-O"))
                    throw new FormatException("-sV and -O need ports to scan. Tick 80/443 or enter a port.");
                arguments.Add("-sn");
            }
            else
            {
                arguments.Add("-p");
                arguments.Add(portList);
            }

            arguments.AddRange(hosts);
            return string.Join(" ", arguments.ToArray());
        }

        private static string[] Split(string text)
        {
            return text.Split(new[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
        }

        private static bool TryNumber(string text, int min, int max, out int value)
        {
            value = 0;
            if (!Regex.IsMatch(text, @"\A[0-9]{1,5}\z")) return false;
            value = int.Parse(text);
            return value >= min && value <= max;
        }

        private static string Range(int first, int last)
        {
            return first == last ? first.ToString() : first + "-" + last;
        }

        private static FormatException BadTarget(string token)
        {
            return new FormatException("Not a valid address or range: " + token);
        }
    }
}
