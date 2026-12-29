using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace IPSetter
{
    public class AppRelease
    {
        public Version Version;
        public string Url;
        public string Sha256; // as published by GitHub
    }

    // Finds the latest release on GitHub and puts it in place of the running program.
    public static class Updater
    {
        private const string LatestRelease = "https://api.github.com/repos/OtisLehawk/IPSetter/releases/latest";
        private const string Downloads = "https://github.com/OtisLehawk/IPSetter/releases/download/";
        private const string NmapPage = "https://nmap.org/download.html";
        private const string AssetName = "IPSetter-Windows.exe";

        // build.cmd fills this in from the release tag; a build made by hand is 0.0.0.
        public static readonly Version Current = Tidy(Assembly.GetExecutingAssembly().GetName().Version);

        public static string Show(Version version)
        {
            return version == new Version(0, 0, 0) ? "dev" : "v" + version;
        }

        // Always three numbers, because 1.2 and 1.2.0 do not count as equal otherwise.
        private static Version Tidy(Version version)
        {
            return new Version(version.Major, version.Minor, Math.Max(0, version.Build));
        }

        public static AppRelease GetLatest()
        {
            return ParseRelease(System.Text.Encoding.UTF8.GetString(Fetch(LatestRelease)));
        }

        public static AppRelease ParseRelease(string json)
        {
            Dictionary<string, object> release = new JavaScriptSerializer().DeserializeObject(json) as Dictionary<string, object>;
            Version version;
            if (release == null || !Version.TryParse(Text(release, "tag_name").TrimStart('v'), out version))
                throw new InvalidDataException("GitHub's answer was not understood.");

            object assets;
            release.TryGetValue("assets", out assets);
            foreach (Dictionary<string, object> asset in (assets as object[] ?? new object[0]).OfType<Dictionary<string, object>>())
            {
                if (Text(asset, "name") != AssetName) continue;
                string url = Text(asset, "browser_download_url"), digest = Text(asset, "digest");
                if (!url.StartsWith(Downloads, StringComparison.Ordinal) || !digest.StartsWith("sha256:", StringComparison.Ordinal)) break;
                return new AppRelease { Version = Tidy(version), Url = url, Sha256 = digest.Substring(7) };
            }
            throw new InvalidDataException("The latest release has no download for Windows.");
        }

        private static string Text(Dictionary<string, object> values, string name)
        {
            object value;
            return values.TryGetValue(name, out value) ? value as string ?? "" : "";
        }

        // Returns the new program, after checking that it is exactly what GitHub published.
        public static byte[] Download(AppRelease release)
        {
            byte[] program = Fetch(release.Url);
            string actual;
            using (SHA256 sha = SHA256.Create())
                actual = string.Concat(sha.ComputeHash(program).Select(b => b.ToString("x2")).ToArray());
            if (!actual.Equals(release.Sha256, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The download was damaged, so it was not installed. Try again.");
            return program;
        }

        // Windows will not overwrite a running program, but does allow renaming it.
        public static void Install(byte[] program, string path)
        {
            string fresh = path + ".new", old = path + ".old";
            File.WriteAllBytes(fresh, program);
            try
            {
                File.Delete(old);
                File.Move(path, old);
                try { File.Move(fresh, path); }
                catch
                {
                    File.Move(old, path);
                    throw;
                }
            }
            catch
            {
                File.Delete(fresh);
                throw;
            }
        }

        // Removes the previous version once it has closed.
        public static void CleanUp(string path)
        {
            string old = path + ".old";
            if (!File.Exists(old)) return;
            ThreadPool.QueueUserWorkItem(delegate
            {
                for (int attempt = 0; attempt < 20; attempt++)
                {
                    try { File.Delete(old); return; }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { } // still running
                    Thread.Sleep(500);
                }
            });
        }

        // "7.98", or null if nmap.org's page has changed.
        public static Version ParseLatestNmap(string page)
        {
            return Regex.Matches(page, @"nmap-(\d+\.\d+)-setup\.exe").Cast<Match>()
                .Select(m => new Version(m.Groups[1].Value)).OrderByDescending(v => v).FirstOrDefault();
        }

        public static Version GetLatestNmap()
        {
            return ParseLatestNmap(System.Text.Encoding.UTF8.GetString(Fetch(NmapPage)));
        }

        // Null if the program does not say.
        public static Version GetNmapVersion(string program)
        {
            ProcessStartInfo info = new ProcessStartInfo(program, "--version") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
            using (Process process = Process.Start(info))
            {
                Match match = Regex.Match(process.StandardOutput.ReadToEnd(), @"Nmap version (\d+\.\d+)");
                process.WaitForExit();
                return match.Success ? new Version(match.Groups[1].Value) : null;
            }
        }

        private static byte[] Fetch(string address)
        {
            // This version of .NET does not offer TLS 1.2 by itself, and GitHub insists on it.
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            using (WebClient client = new ShortWebClient())
            {
                client.Headers[HttpRequestHeader.UserAgent] = "IPSetter"; // GitHub refuses requests without one
                return client.DownloadData(address);
            }
        }

        private class ShortWebClient : WebClient
        {
            protected override WebRequest GetWebRequest(Uri address)
            {
                WebRequest request = base.GetWebRequest(address);
                request.Timeout = 15000;
                return request;
            }
        }
    }

    // Shows the installed and latest versions of the app and of Nmap, and updates the app.
    public class UpdateForm : Form
    {
        private readonly Label appLatest = Cell("Checking...");
        private readonly Label nmapInstalled = Cell("Checking...");
        private readonly Label nmapLatest = Cell("Checking...");
        private readonly Label status = new Label { AutoSize = true, MaximumSize = new Size(330, 0), Margin = new Padding(3, 12, 3, 12), Text = "Checking for updates..." };
        private readonly Button updateButton = Theme.Button("Update and restart", Theme.Control);
        private readonly Button nmapButton = Theme.Button("Get Nmap", Theme.Control);
        private AppRelease latest;

        public UpdateForm()
        {
            SuspendLayout();
            Theme.Apply(this);
            Text = "Updates";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            TableLayoutPanel versions = new TableLayoutPanel { AutoSize = true, ColumnCount = 3, Margin = new Padding(0) };
            foreach (int width in new[] { 110, 110, 110 }) versions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, width));
            foreach (string heading in new[] { "", "Installed", "Latest" })
            {
                Label label = Cell(heading);
                label.ForeColor = Theme.DimText;
                versions.Controls.Add(label);
            }
            versions.Controls.Add(Cell("IPSetter"));
            versions.Controls.Add(Cell(Updater.Show(Updater.Current)));
            versions.Controls.Add(appLatest);
            versions.Controls.Add(Cell("Nmap"));
            versions.Controls.Add(nmapInstalled);
            versions.Controls.Add(nmapLatest);

            updateButton.Enabled = false;
            updateButton.Click += delegate { StartUpdate(); };
            nmapButton.Visible = false;
            nmapButton.Click += delegate { OpenPage(ScannerPage.DownloadPage); };
            Button close = Theme.Button("Close", Theme.Control);
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;

            FlowLayoutPanel buttons = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.Right, Margin = new Padding(0) };
            buttons.Controls.Add(nmapButton);
            buttons.Controls.Add(close);
            buttons.Controls.Add(updateButton);

            TableLayoutPanel table = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(16, 14, 16, 10) };
            table.Controls.Add(versions);
            table.Controls.Add(status);
            table.Controls.Add(buttons);
            Controls.Add(table);
            ResumeLayout(true);
        }

        private static Label Cell(string text)
        {
            return new Label { Text = text, AutoSize = true, Margin = new Padding(3, 3, 3, 3) };
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // Separate, so that trouble with one does not hold up the other.
            InBackground(() => Updater.GetLatest(), ShowApp);
            InBackground(() =>
            {
                string program = NmapScan.Find();
                return program == null ? null : Updater.GetNmapVersion(program) ?? new Version(0, 0);
            }, ShowInstalledNmap);
        }

        // Does the slow part off the UI thread. The result is dropped if the window has been closed.
        private void InBackground<T>(Func<T> work, Action<T, string> done)
        {
            ThreadPool.QueueUserWorkItem(delegate
            {
                T result = default(T);
                string error = null;
                try { result = work(); }
                catch (WebException ex)
                {
                    error = ex.Response != null ? "The server did not answer as expected. Try again later."
                        : "Could not reach the internet to check. Try again when you are connected.";
                }
                catch (Exception ex) { error = ex.Message; }
                try { BeginInvoke((MethodInvoker)delegate { if (!IsDisposed) done(result, error); }); }
                catch (InvalidOperationException) { } // closed
            });
        }

        public void ShowApp(AppRelease release, string error)
        {
            latest = release;
            appLatest.Text = error == null ? Updater.Show(release.Version) : "Unknown";
            bool newer = error == null && release.Version > Updater.Current;
            if (newer) appLatest.ForeColor = Theme.Green;
            status.Text = error ?? (newer ? "A new version of IPSetter is available." : "IPSetter is up to date.");
            AllowUpdate(newer);
        }

        private void AllowUpdate(bool allow)
        {
            updateButton.Enabled = allow;
            updateButton.BackColor = allow ? Theme.Blue : Theme.Control;
        }

        private void ShowInstalledNmap(Version installed, string error)
        {
            nmapInstalled.Text = error != null || (installed != null && installed.Major == 0) ? "Unknown" : installed == null ? "Not installed" : "v" + installed;
            InBackground(() => Updater.GetLatestNmap(), delegate(Version newest, string problem) { ShowNmap(installed, newest); });
        }

        public void ShowNmap(Version installed, Version newest)
        {
            nmapLatest.Text = newest == null ? "Unknown" : "v" + newest;
            bool outdated = installed != null && installed.Major > 0 && newest != null && newest > installed;
            if (outdated) nmapLatest.ForeColor = Theme.Green;
            nmapButton.Text = outdated ? "Update Nmap" : "Get Nmap";
            nmapButton.Visible = installed == null || outdated;
        }

        private void StartUpdate()
        {
            AllowUpdate(false);
            status.Text = "Downloading " + Updater.Show(latest.Version) + "...";
            InBackground(() => Updater.Download(latest), delegate(byte[] program, string error)
            {
                if (error == null) error = Replace(program);
                if (error == null) return;
                status.Text = error;
                AllowUpdate(true);
            });
        }

        // Returns null on success, otherwise the message to show.
        private static string Replace(byte[] program)
        {
            string path = Application.ExecutablePath;
            try { Updater.Install(program, path); }
            catch (IOException ex) { return "The update could not be installed: " + ex.Message; }
            catch (UnauthorizedAccessException ex) { return "The update could not be installed: " + ex.Message; }

            // Already administrator, so the new version starts without asking again.
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = false }); }
            catch (Win32Exception ex) { return "The update is installed, but could not be started: " + ex.Message; }
            Application.Exit();
            return null;
        }

        private void OpenPage(string address)
        {
            string error = Browser.Open(address);
            if (error != null) DarkDialog.Error(this, error);
        }
    }

    public static class Browser
    {
        // This app runs as administrator. Handing the address to Explorer opens the browser
        // as the normal user, so pages found on the network do not load in an elevated browser.
        // Returns null on success, otherwise the message to show.
        public static string Open(string address)
        {
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            try { Process.Start(new ProcessStartInfo(explorer, "\"" + address + "\"") { UseShellExecute = false }); }
            catch (Win32Exception ex) { return ex.Message; }
            return null;
        }
    }
}
