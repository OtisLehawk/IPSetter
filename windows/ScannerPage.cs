using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace IPSetter
{
    // The IP Scanner tab.
    public class ScannerPage : Panel
    {
        private const string DownloadPage = "https://nmap.org/download.html";

        private static readonly Color MatchColor = Color.FromArgb(255, 185, 40);
        private static readonly Color WebColor = Color.FromArgb(80, 165, 255);
        private static readonly Color DownColor = Color.FromArgb(225, 80, 80);
        private static readonly Color UnknownColor = Color.FromArgb(150, 150, 150);

        // Extra nmap options offered before a scan: flag, description, ticked to begin with.
        private static readonly Tuple<string, string, bool>[] Flags =
        {
            Tuple.Create("-T4", "Faster timing. Good on a local network; may miss hosts on slow links.", true),
            Tuple.Create("-Pn", "Don't ping first. Checks ports on hosts that ignore ping. Slower.", false),
            Tuple.Create("-sV", "Identify the software and version on open ports. Slower.", false),
            Tuple.Create("-O", "Guess each host's operating system. Needs ports to scan.", false),
            Tuple.Create("-n", "Skip name lookups. Faster, but the Name column stays empty.", false)
        };

        private readonly TextBox targetBox = NewTextBox(330);
        private readonly TextBox portBox = NewTextBox(330);
        private readonly CheckBox webPortsBox = new CheckBox { Text = "Always check 80/443", Checked = true, AutoSize = true, Anchor = AnchorStyles.None };
        private readonly List<CheckBox> flagBoxes = new List<CheckBox>();
        private readonly Button scanButton = Theme.Button("Scan", Theme.Blue);
        private readonly Button stopButton = Theme.Button("Stop", Theme.Control);
        private readonly Button browseButton = Theme.Button("Open in browser", Theme.Blue);
        private readonly ContextMenuStrip linkMenu = new ContextMenuStrip();
        private readonly Button advancedButton = Theme.Button("", Theme.Control);
        private readonly Label advancedCount = new Label { AutoSize = true, Anchor = AnchorStyles.None, ForeColor = Theme.DimText, MinimumSize = new Size(0, 25), TextAlign = ContentAlignment.MiddleLeft };
        private readonly DataGridView grid = new DataGridView();
        private readonly Label statusLabel = new Label { AutoSize = false, AutoEllipsis = true, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, Text = "Ready" };
        private readonly CheckBox hideDownBox = new CheckBox { Text = "Hide offline", AutoSize = true, Anchor = AnchorStyles.None };
        private readonly FlowLayoutPanel missingPanel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Visible = false };

        private readonly Dictionary<string, DataGridViewRow> rows = new Dictionary<string, DataGridViewRow>();
        private readonly CommentStore comments;
        private Dictionary<string, string> localAddresses = new Dictionary<string, string>();
        private string nmapPath;
        private NmapScan scan;
        private int generation; // results from an earlier scan are ignored
        private bool lookUpNames;
        private SortedSet<int> wantedPorts = new SortedSet<int>(); // as typed for the current scan

        public ScannerPage(CommentStore comments)
        {
            this.comments = comments;
            BackColor = Theme.Background;
            Padding = new Padding(10, 4, 10, 6);

            TableLayoutPanel layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1 };
            layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            Button download = Theme.Button("Get Nmap", Theme.Blue);
            download.Click += delegate { Open(DownloadPage); };
            Button recheck = Theme.Button("Check again", Theme.Control);
            recheck.Click += delegate { CheckForNmap(); };
            missingPanel.Controls.Add(new Label
            {
                Text = "Nmap is needed for scanning. Install it (keep Npcap ticked), then check again.",
                ForeColor = Color.Orange,
                AutoSize = true,
                Anchor = AnchorStyles.None
            });
            missingPanel.Controls.Add(download);
            missingPanel.Controls.Add(recheck);
            AddRow(layout, missingPanel, SizeType.AutoSize);

            scanButton.Click += delegate { StartScan(); };
            stopButton.Click += delegate { StopScan(); };
            stopButton.Enabled = false;
            GreyWhenDisabled(scanButton);
            GreyWhenDisabled(browseButton);
            browseButton.Enabled = false;
            browseButton.Click += delegate { Browse(); };
            AddRow(layout, Line(Caption("Targets"), targetBox, scanButton, stopButton, browseButton), SizeType.AutoSize);
            AddRow(layout, Line(Caption("Ports"), portBox, webPortsBox), SizeType.AutoSize);

            TableLayoutPanel options = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = new Padding(3, 6, 3, 6) };
            foreach (Tuple<string, string, bool> flag in Flags)
            {
                CheckBox box = new CheckBox { Text = flag.Item1 + "   " + flag.Item2, Tag = flag.Item1, Checked = flag.Item3, AutoSize = true, Margin = new Padding(3, 1, 18, 1) };
                flagBoxes.Add(box);
                options.Controls.Add(box);
            }
            options.Visible = false;
            advancedButton.Click += delegate
            {
                options.Visible = !options.Visible;
                ShowAdvancedCaption(options.Visible);
            };
            // The count shows that options are in effect even while they are folded away.
            foreach (CheckBox box in flagBoxes) box.CheckedChanged += delegate { ShowAdvancedCaption(options.Visible); };
            ShowAdvancedCaption(false);
            AddRow(layout, Line(advancedButton, advancedCount), SizeType.AutoSize);
            AddRow(layout, options, SizeType.AutoSize);

            BuildGrid();
            AddRow(layout, grid, SizeType.Percent);

            TableLayoutPanel footer = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 2 };
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            footer.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            footer.Controls.Add(statusLabel);
            footer.Controls.Add(Line(
                Legend("\u25CF Custom Port Open", MatchColor),
                Legend("● Web (80/443)", WebColor),
                Legend("● Up", Theme.Green),
                Legend("● Down", DownColor),
                Legend("● Unknown", UnknownColor),
                hideDownBox));
            AddRow(layout, footer, SizeType.AutoSize);

            Controls.Add(layout);

            hideDownBox.CheckedChanged += delegate { ApplyFilter(); };
            Theme.Placeholder(targetBox, "192.168.1.0/24  or  192.168.1.1-10");
            Theme.Placeholder(portBox, "Extra ports, e.g. 22, 8000-8100");
        }

        public Button ScanButton { get { return scanButton; } }

        // Called each time the tab is opened.
        public void Activate(string preferredInterface)
        {
            CheckForNmap();
            if (targetBox.Text.Length == 0) targetBox.Text = NetworkConfig.LocalSubnet(preferredInterface);
            targetBox.Focus();
        }

        private void CheckForNmap()
        {
            nmapPath = NmapScan.Find();
            missingPanel.Visible = nmapPath == null;
            scanButton.Enabled = nmapPath != null && scan == null;
        }

        private void StartScan()
        {
            if (scan != null || nmapPath == null) return;

            List<string> flags = flagBoxes.Where(b => b.Checked).Select(b => (string)b.Tag).ToList();
            string arguments;
            try { arguments = ScanInput.BuildArguments(targetBox.Text, portBox.Text, webPortsBox.Checked, flags); }
            catch (FormatException ex)
            {
                DarkDialog.Error(FindForm(), ex.Message);
                return;
            }

            grid.Rows.Clear();
            rows.Clear();
            grid.Columns["os"].Visible = flags.Contains("-O");
            wantedPorts = ScanInput.ParsePorts(portBox.Text);
            grid.Columns["wanted"].Visible = wantedPorts.Count > 0;
            localAddresses = NetworkConfig.LocalAddresses();
            lookUpNames = !flags.Contains("-n");

            int current = ++generation;
            NmapScan running = new NmapScan(nmapPath, arguments);
            scan = running;
            scanButton.Enabled = false;
            stopButton.Enabled = true;
            statusLabel.Text = "Starting scan...";

            Thread worker = new Thread(delegate()
            {
                string error;
                try
                {
                    error = running.Run(
                        host => Post(current, delegate { AddHost(host); }),
                        text => Post(current, delegate { statusLabel.Text = "Scanning: " + text + "   " + Summary(); }));
                }
                catch (Win32Exception ex) { error = ex.Message; }
                catch (IOException ex) { error = ex.Message; }
                Post(current, delegate { ScanFinished(running.Stopped, error); });
            });
            worker.IsBackground = true;
            worker.Start();
        }

        public void StopScan()
        {
            if (scan != null) scan.Stop();
        }

        private void ScanFinished(bool stopped, string error)
        {
            scan = null;
            stopButton.Enabled = false;
            scanButton.Enabled = nmapPath != null;
            statusLabel.Text = (stopped ? "Stopped. " : error != null ? "Scan failed. " : "Done. ") + Summary();

            if (error != null)
            {
                // nmap can be long winded; the last lines say what went wrong.
                string[] lines = error.Split('\n');
                DarkDialog.Error(FindForm(), string.Join("\n", lines.Skip(Math.Max(0, lines.Length - 8)).ToArray()));
            }
        }

        // Runs an action on the UI thread, unless it belongs to an old scan or the window has gone.
        private void Post(int scanGeneration, MethodInvoker action)
        {
            try
            {
                if (IsHandleCreated)
                    BeginInvoke((MethodInvoker)delegate { if (scanGeneration == generation && !IsDisposed) action(); });
            }
            catch (InvalidOperationException) { } // closing
        }

        private void AddHost(ScanHost host)
        {
            string mac;
            if (localAddresses.TryGetValue(host.Ip, out mac))
            {
                if (host.Mac.Length == 0) host.Mac = mac;
                if (host.Name.Length == 0) host.Name = Environment.MachineName;
                host.Name += " (this PC)";
            }

            host.CheckPorts(wantedPorts);

            DataGridViewRow row;
            if (!rows.TryGetValue(host.Ip, out row))
            {
                row = grid.Rows[grid.Rows.Add()];
                rows[host.Ip] = row;
            }
            row.Tag = host;
            ShowHost(row);
            row.Visible = !(hideDownBox.Checked && host.Status == HostStatus.Down);
            Resort();
            UpdateBrowseButton();

            if (lookUpNames && host.Name.Length == 0 && host.Status != HostStatus.Down) LookUpName(host);
        }

        // Windows can often name devices (NetBIOS, mDNS) that nmap's DNS lookup cannot.
        private void LookUpName(ScanHost host)
        {
            int current = generation;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string name;
                try { name = Dns.GetHostEntry(host.Ip).HostName; }
                catch (SocketException) { return; }
                catch (ArgumentException) { return; }
                if (name == host.Ip) return;

                Post(current, delegate
                {
                    DataGridViewRow row;
                    if (!rows.TryGetValue(host.Ip, out row) || row.Tag != host) return;
                    host.Name = name;
                    row.Cells["name"].Value = name;
                });
            });
        }

        private static string CommentKey(ScanHost host)
        {
            return host.Mac.Length > 0 ? host.Mac : host.Ip;
        }

        private void ShowHost(DataGridViewRow row)
        {
            ScanHost host = (ScanHost)row.Tag;
            row.Cells["status"].Value = StatusText(host.Status);
            row.Cells["name"].Value = host.Name;
            row.Cells["ip"].Value = host.Ip;
            row.Cells["response"].Value = host.Milliseconds.HasValue ? host.Milliseconds.Value.ToString("0.0") : "";
            row.Cells["vendor"].Value = host.Vendor;
            row.Cells["mac"].Value = host.Mac;
            row.Cells["wanted"].Value = host.Wanted;
            row.Cells["ports"].Value = host.Ports;
            row.Cells["os"].Value = host.Os;
            row.Cells["comment"].Value = comments.Get(CommentKey(host));
        }

        private static string StatusText(HostStatus status)
        {
            return status == HostStatus.Match ? "Port open" : status.ToString();
        }

        private string Summary()
        {
            int up = rows.Values.Count(r => ((ScanHost)r.Tag).Status <= HostStatus.Up);
            int web = rows.Values.Count(r => ((ScanHost)r.Tag).HasWeb);
            string text = string.Format("{0} up, {1} with 80/443, {2} listed", up, web, rows.Count);
            if (wantedPorts.Count == 0) return text;

            int matches = rows.Values.Count(r => ((ScanHost)r.Tag).WantedOpen);
            string what = wantedPorts.Count == 1 ? "Port " + wantedPorts.Min : "Your ports";
            string where = matches == 0 ? "not open on any host" : "open on " + matches + (matches == 1 ? " host" : " hosts");
            return what + (wantedPorts.Count == 1 || matches > 0 ? " " : " are ") + where + ".  " + text;
        }

        private void ApplyFilter()
        {
            grid.CurrentCell = null;
            foreach (DataGridViewRow row in rows.Values)
                row.Visible = !(hideDownBox.Checked && ((ScanHost)row.Tag).Status == HostStatus.Down);
            UpdateBrowseButton();
        }

        private void BuildGrid()
        {
            AddColumn("status", "Status", 85);
            AddColumn("name", "Name", 125);
            AddColumn("ip", "IP", 95);
            AddColumn("response", "Ping (ms)", 62);
            AddColumn("vendor", "Manufacturer", 115);
            AddColumn("mac", "MAC Address", 112);
            AddColumn("wanted", "Your Ports", 105);
            AddColumn("ports", "Open Ports", 105);
            AddColumn("os", "OS", 110);
            AddColumn("comment", "Comments", 130);
            grid.Columns["os"].Visible = false;
            grid.Columns["wanted"].Visible = false;
            grid.Columns["wanted"].ToolTipText = "The ports you typed. Closed: the device refused. Filtered: no reply, often a firewall.";
            grid.Columns["comment"].ReadOnly = false;
            grid.Columns["response"].ToolTipText = "Round-trip time measured by nmap. Click to sort fastest first.";
            grid.Columns["mac"].ToolTipText = "MAC and manufacturer are only visible for devices on your own subnet.";
            grid.Columns["comment"].ToolTipText = "Click to type a note. It is saved and follows the device's MAC address.";

            grid.Dock = DockStyle.Fill;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.BorderStyle = BorderStyle.None;
            grid.BackgroundColor = Theme.Field;
            grid.GridColor = Color.FromArgb(70, 70, 69);
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single;
            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.Control;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.Text;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.Control;
            grid.DefaultCellStyle.BackColor = Theme.Background;
            grid.DefaultCellStyle.ForeColor = Theme.Text;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(58, 58, 105);
            grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            // Stops the list flickering while results arrive.
            typeof(DataGridView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(grid, true, null);
            foreach (Control child in grid.Controls) DarkScrollBar(child);

            grid.CellPainting += PaintStatus;
            grid.SortCompare += CompareRows;
            grid.CellClick += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex >= 0 && e.ColumnIndex >= 0 && grid.Columns[e.ColumnIndex].Name == "comment") grid.BeginEdit(false);
            };
            grid.CellEndEdit += SaveComment;
            grid.CellDoubleClick += delegate(object s, DataGridViewCellEventArgs e)
            {
                if (e.RowIndex < 0 || e.ColumnIndex < 0 || grid.Columns[e.ColumnIndex].Name == "comment") return;
                ScanHost host = (ScanHost)grid.Rows[e.RowIndex].Tag;
                List<string> links = host.Links(wantedPorts);
                if (links.Count > 0) Open(links[0]);
            };
            grid.SelectionChanged += delegate { UpdateBrowseButton(); };
            grid.EditingControlShowing += delegate(object s, DataGridViewEditingControlShowingEventArgs e)
            {
                e.Control.BackColor = Theme.Field;
                e.Control.ForeColor = Theme.Text;
            };
            grid.CellMouseDown += delegate(object s, DataGridViewCellMouseEventArgs e)
            {
                if (e.Button == MouseButtons.Right && e.RowIndex >= 0 && e.ColumnIndex >= 0 && !grid.IsCurrentCellInEditMode)
                    grid.CurrentCell = grid.Rows[e.RowIndex].Cells[e.ColumnIndex];
            };
            grid.ContextMenuStrip = BuildMenu();
        }

        private void AddColumn(string name, string header, int weight)
        {
            grid.Columns.Add(new DataGridViewTextBoxColumn
            {
                Name = name,
                HeaderText = header,
                FillWeight = weight,
                MinimumWidth = 50,
                ReadOnly = true,
                SortMode = DataGridViewColumnSortMode.Automatic
            });
        }

        private ContextMenuStrip BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            ToolStripItem browse = menu.Items.Add("Open in browser", null, delegate { Browse(); });
            menu.Items.Add("Copy IP", null, delegate { Copy(Selected().Ip); });
            ToolStripItem mac = menu.Items.Add("Copy MAC address", null, delegate { Copy(Selected().Mac); });
            menu.Opening += delegate(object s, CancelEventArgs e)
            {
                ScanHost host = Selected();
                e.Cancel = host == null;
                if (host == null) return;
                browse.Enabled = host.Status != HostStatus.Down;
                mac.Enabled = host.Mac.Length > 0;
            };
            return menu;
        }

        private ScanHost Selected()
        {
            return grid.CurrentRow == null ? null : (ScanHost)grid.CurrentRow.Tag;
        }

        // Opens the selected host; with several open ports, asks which one.
        private void Browse()
        {
            ScanHost host = Selected();
            if (host == null) return;

            List<string> links = host.Links(wantedPorts);
            if (links.Count == 0) Open("http://" + host.Ip); // no open port known, so try the usual one
            else if (links.Count == 1) Open(links[0]);
            else
            {
                linkMenu.Items.Clear();
                foreach (string link in links)
                {
                    string address = link;
                    linkMenu.Items.Add(address, null, delegate { Open(address); });
                }
                linkMenu.Show(browseButton, new Point(0, browseButton.Height));
            }
        }

        private void UpdateBrowseButton()
        {
            ScanHost host = Selected();
            browseButton.Enabled = host != null && host.Status != HostStatus.Down && grid.CurrentRow.Visible;
        }

        private void ShowAdvancedCaption(bool open)
        {
            int on = flagBoxes.Count(b => b.Checked);
            advancedButton.Text = (open ? "\u25BE" : "\u25B8") + " Advanced options";
            advancedCount.Text = on > 0 ? on + " on" : "";
        }

        private static void GreyWhenDisabled(Button button)
        {
            button.EnabledChanged += delegate { button.BackColor = button.Enabled ? Theme.Blue : Theme.Control; };
        }

        private void Copy(string text)
        {
            try { Clipboard.SetText(text); }
            catch (ExternalException) { DarkDialog.Error(FindForm(), "The clipboard is in use by another program. Try again."); }
        }

        private void Open(string address)
        {
            // This app runs as administrator. Handing the address to Explorer opens the browser
            // as the normal user, so pages found on the network do not load in an elevated browser.
            string explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            try { Process.Start(new ProcessStartInfo(explorer, "\"" + address + "\"") { UseShellExecute = false }); }
            catch (Win32Exception ex) { DarkDialog.Error(FindForm(), ex.Message); }
        }

        private void SaveComment(object sender, DataGridViewCellEventArgs e)
        {
            if (grid.Columns[e.ColumnIndex].Name != "comment") return;
            ScanHost host = (ScanHost)grid.Rows[e.RowIndex].Tag;
            string text = (Convert.ToString(grid.Rows[e.RowIndex].Cells[e.ColumnIndex].Value) ?? "").Trim();
            if (text == comments.Get(CommentKey(host))) return;

            try { comments.Set(CommentKey(host), text); }
            catch (IOException ex) { DarkDialog.Error(FindForm(), "The comment could not be saved: " + ex.Message); }
            catch (UnauthorizedAccessException ex) { DarkDialog.Error(FindForm(), "The comment could not be saved: " + ex.Message); }
        }

        private void Resort()
        {
            // Re-sorting while a comment is being typed would pull the row away.
            if (grid.IsCurrentCellInEditMode) return;
            DataGridViewColumn column = grid.SortedColumn ?? grid.Columns["ip"];
            grid.Sort(column, grid.SortOrder == SortOrder.Descending ? ListSortDirection.Descending : ListSortDirection.Ascending);
        }

        // Sorts by value rather than by the displayed text, always keeping blanks at the bottom.
        private void CompareRows(object sender, DataGridViewSortCompareEventArgs e)
        {
            ScanHost a = (ScanHost)grid.Rows[e.RowIndex1].Tag;
            ScanHost b = (ScanHost)grid.Rows[e.RowIndex2].Tag;
            if (a == null || b == null) return;

            IComparable first = SortValue(a, e.Column.Name, e.CellValue1);
            IComparable second = SortValue(b, e.Column.Name, e.CellValue2);
            if (first == null || second == null)
            {
                e.SortResult = first == second ? 0 : first == null ? 1 : -1;
                if (grid.SortOrder == SortOrder.Descending) e.SortResult = -e.SortResult;
            }
            else e.SortResult = first.CompareTo(second);

            if (e.SortResult == 0) e.SortResult = Address(a.Ip).CompareTo(Address(b.Ip));
            e.Handled = true;
        }

        private static IComparable SortValue(ScanHost host, string column, object cell)
        {
            if (column == "status") return (int)host.Status;
            if (column == "wanted") return host.Wanted.Length == 0 ? null : (IComparable)(host.WantedOpen ? 0 : 1);
            if (column == "ip") return Address(host.Ip);
            if (column == "response") return host.Milliseconds.HasValue ? (IComparable)host.Milliseconds.Value : null;
            string text = Convert.ToString(cell);
            return string.IsNullOrEmpty(text) ? null : text.ToUpperInvariant();
        }

        private static uint Address(string ip)
        {
            return ip.Split('.').Aggregate(0u, (total, part) => (total << 8) | uint.Parse(part));
        }

        private void PaintStatus(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0 || grid.Columns[e.ColumnIndex].Name != "status") return;
            ScanHost host = (ScanHost)grid.Rows[e.RowIndex].Tag;
            if (host == null) return;

            Color color = host.Status == HostStatus.Match ? MatchColor
                        : host.Status == HostStatus.Web ? WebColor
                        : host.Status == HostStatus.Up ? Theme.Green
                        : host.Status == HostStatus.Down ? DownColor : UnknownColor;

            e.PaintBackground(e.CellBounds, true);
            float size = e.CellBounds.Height * 0.45f;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush brush = new SolidBrush(color))
                e.Graphics.FillEllipse(brush, e.CellBounds.X + 6, e.CellBounds.Y + (e.CellBounds.Height - size) / 2, size, size);
            TextRenderer.DrawText(e.Graphics, StatusText(host.Status), e.CellStyle.Font,
                new Rectangle(e.CellBounds.X + (int)size + 9, e.CellBounds.Y, e.CellBounds.Width - (int)size - 9, e.CellBounds.Height),
                Theme.Text, TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            e.Handled = true;
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            grid.RowTemplate.Height = Font.Height + 8;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) StopScan();
            base.Dispose(disposing);
        }

        private static void DarkScrollBar(Control control)
        {
            control.HandleCreated += delegate { NativeTheme(control.Handle, "DarkMode_Explorer", null); };
        }

        [DllImport("uxtheme.dll", EntryPoint = "SetWindowTheme", CharSet = CharSet.Unicode)]
        private static extern int NativeTheme(IntPtr window, string appName, string idList);

        private static TextBox NewTextBox(int width)
        {
            return new TextBox { Width = width, Anchor = AnchorStyles.None, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Field, ForeColor = Theme.Text };
        }

        private static Label Caption(string text)
        {
            return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.None, MinimumSize = new Size(55, 23), TextAlign = ContentAlignment.MiddleLeft };
        }

        private static Label Legend(string text, Color color)
        {
            return new Label { Text = text, ForeColor = color, AutoSize = true, Anchor = AnchorStyles.None };
        }

        private static FlowLayoutPanel Line(params Control[] controls)
        {
            FlowLayoutPanel panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
            panel.Controls.AddRange(controls);
            return panel;
        }

        private static void AddRow(TableLayoutPanel table, Control control, SizeType sizing)
        {
            table.RowStyles.Add(sizing == SizeType.Percent ? new RowStyle(SizeType.Percent, 100F) : new RowStyle(sizing));
            table.Controls.Add(control, 0, table.RowStyles.Count - 1);
        }
    }
}
