using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace IPSetter
{
    public class MainForm : Form
    {
        private static readonly string[] SubnetMasks =
        {
            "255.255.255.252", "255.255.255.248", "255.255.255.240", "255.255.255.224", "255.255.255.192",
            "255.255.255.128", "255.255.255.0", "255.255.254.0", "255.255.252.0", "255.255.248.0",
            "255.255.240.0", "255.255.224.0", "255.255.192.0", "255.255.128.0", "255.255.0.0"
        };
        private const int FirstPrefixLength = 30; // prefix of SubnetMasks[0]
        private const int DefaultSubnetIndex = 6; // /24

        private readonly ComboBox interfaceBox = new InterfaceBox { Width = 270, DropDownWidth = 480 };
        private readonly PingPanel pingPanel = new PingPanel();
        private string adapterSnapshot = ""; // to notice adapters connecting and disconnecting
        private readonly ComboBox presetBox = new DarkComboBox { Width = 220, MaxDropDownItems = 15 };
        private readonly PresetStore presetStore = new PresetStore(PresetStore.DefaultPath);
        private List<Preset> presets;
        private bool showingPresets; // the list is being refilled, not chosen from
        private readonly ComboBox subnetBox = new DarkComboBox { Width = 180 };
        private readonly CheckBox dhcpBox = new CheckBox { Text = "DHCP", AutoSize = true, Anchor = AnchorStyles.None };
        private readonly TextBox ipBox = new TextBox { Width = 150, MaxLength = 15, Anchor = AnchorStyles.None, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Field, ForeColor = Theme.Text };
        private readonly TextBox gatewayBox = new TextBox { Width = 40, MaxLength = 3, Text = "1", Anchor = AnchorStyles.None, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Field, ForeColor = Theme.Text };
        private readonly Label ipError = new Label { Text = "Invalid IP Address", ForeColor = Color.Tomato, AutoSize = true, Anchor = AnchorStyles.None, Visible = false };
        private readonly Label currentIpLabel = new Label { AutoSize = true, Anchor = AnchorStyles.None, Margin = new Padding(0, 8, 0, 8) };
        private readonly ToolTip toolTip = new ToolTip();
        private readonly Timer currentIpTimer = new Timer { Interval = 1000 };

        // Sizes at 100% display scale. The scanner tab gets a larger, resizable window.
        private static readonly Size SetterDesignSize = new Size(560, 375);
        private const int TabStripHeight = 34;

        private readonly Panel setterPage = new Panel { Dock = DockStyle.Fill };
        private readonly ScannerPage scannerPage = new ScannerPage(new CommentStore(CommentStore.DefaultPath)) { Dock = DockStyle.Fill, Visible = false };
        private readonly Button setterTab = Theme.Button("IP Setter", Theme.Blue);
        private readonly Button scannerTab = Theme.Button("IP Scanner", Theme.Control);
        private readonly Button applyButton = Theme.Button("Apply", Theme.Blue);
        private readonly Button cancelButton = Theme.Button("Cancel", Theme.Control);
        private readonly Timer appliedTimer = new Timer { Interval = 2500 };
        private string watchedInterface, watchedIp; // just applied; Windows may yet find it is taken
        private DateTime watchUntil;
        private bool onScanner;
        private Size setterSize;
        private Size scannerSize = Size.Empty; // remembers how the user sized it

        public MainForm()
        {
            SuspendLayout();
            Theme.Apply(this);
            Text = "Lehawk's IPSetter";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(SetterDesignSize.Width, SetterDesignSize.Height + TabStripHeight);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            ShowPresets(presetStore.Load());
            for (int i = 0; i < SubnetMasks.Length; i++)
                subnetBox.Items.Add("/" + (FirstPrefixLength - i) + ", " + SubnetMasks[i]);
            subnetBox.SelectedIndex = DefaultSubnetIndex;

            TableLayoutPanel table = new TableLayoutPanel { Dock = DockStyle.Top, Height = 335, ColumnCount = 1, Padding = new Padding(0, 20, 0, 0) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            Button refresh = Theme.Button("Refresh", Theme.Control);
            refresh.AutoSize = false;
            refresh.MinimumSize = Size.Empty;
            refresh.Size = new Size(75, 23);
            refresh.Click += delegate { RefreshInterfaces(); };
            IconButton editPresets = Shortcut(Icons.Gear, "Edit preset IPs", delegate { EditPresets(); });
            editPresets.Anchor = AnchorStyles.None;
            editPresets.Margin = new Padding(2, 6, 0, 0); // level with the middle of the list
            table.Controls.Add(Row(Caption("Select Interface"), interfaceBox, refresh));
            table.Controls.Add(Row(Caption("Preset IPs"), presetBox, editPresets));
            table.Controls.Add(Row(dhcpBox, ipBox, ipError));
            table.Controls.Add(Row(Caption("Subnet"), subnetBox));
            table.Controls.Add(Row(Caption("Gateway:"), gatewayBox));
            table.Controls.Add(currentIpLabel);

            cancelButton.Click += delegate { Close(); };
            applyButton.Click += delegate { Apply(); };
            appliedTimer.Tick += delegate { ShowApplied(false); };
            AcceptButton = applyButton;
            CancelButton = cancelButton;
            table.Controls.Add(Row(cancelButton, applyButton));

            // Pinging is optional, so it sits apart below a divider.
            table.Controls.Add(new Panel { Size = new Size(400, 1), BackColor = Theme.Border, Anchor = AnchorStyles.None, Margin = new Padding(0, 8, 0, 8) });
            table.Controls.Add(pingPanel);

            FlowLayoutPanel shortcuts = Row(
                Shortcut(Icons.Gear, "Open Network Settings", delegate { Launch("ms-settings:network", ""); }),
                Shortcut(Icons.Globe, "Open a terminal and ping Google", delegate { Launch(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/k ping -t 8.8.8.8"); }),
                Shortcut(Icons.Engine, "Stats For Nerds", delegate { using (StatsForm stats = new StatsForm()) stats.ShowDialog(this); }));
            shortcuts.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            shortcuts.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            shortcuts.Margin = new Padding(0);

            setterPage.Controls.Add(table);
            setterPage.Controls.Add(shortcuts);

            LinkLabel version = new LinkLabel
            {
                Text = Updater.Show(Updater.Current),
                AutoSize = true,
                LinkBehavior = LinkBehavior.HoverUnderline,
                LinkColor = Theme.Green,
                ActiveLinkColor = Theme.Green
            };
            version.LinkClicked += delegate { using (UpdateForm form = new UpdateForm()) form.ShowDialog(this); };
            toolTip.SetToolTip(version, "Check for updates");
            setterPage.Controls.Add(version);
            version.Location = new Point(10, SetterDesignSize.Height - version.PreferredSize.Height - 10);
            shortcuts.Location = new Point(SetterDesignSize.Width - shortcuts.PreferredSize.Width - 10, SetterDesignSize.Height - shortcuts.PreferredSize.Height - 8);

            TableLayoutPanel tabs = new TableLayoutPanel { Dock = DockStyle.Top, Height = TabStripHeight, ColumnCount = 1 };
            tabs.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            setterTab.Margin = new Padding(0);
            scannerTab.Margin = new Padding(1, 0, 0, 0);
            setterTab.Click += delegate { ShowTab(false); };
            scannerTab.Click += delegate { ShowTab(true); };
            tabs.Controls.Add(Row(setterTab, scannerTab));

            // Docked controls are laid out last-added first, so the tab strip goes in last.
            Controls.Add(scannerPage);
            Controls.Add(setterPage);
            Controls.Add(tabs);

            Theme.Placeholder(ipBox, "Enter IP Address");
            ActiveControl = ipBox;

            presetBox.SelectedIndexChanged += delegate { if (!showingPresets) ipBox.Text = ((Preset)presetBox.SelectedItem).Ip; };
            presetBox.DropDown += delegate { FitPresetList(); };
            ipBox.TextChanged += delegate { ipError.Visible = ipBox.Text.Length > 0 && !NetworkConfig.IsValidIPv4(ipBox.Text); };
            gatewayBox.KeyPress += delegate(object s, KeyPressEventArgs e) { e.Handled = !char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar); };
            dhcpBox.CheckedChanged += delegate { OnDhcpChanged(); };
            interfaceBox.SelectedIndexChanged += delegate { UpdateCurrentIp(); };

            // Windows can take several seconds to apply a new address, so keep the label live.
            currentIpTimer.Tick += delegate
            {
                RefreshIfAdaptersChanged();
                UpdateCurrentIp();
                WarnIfRefused();
                pingPanel.SetGateway(GatewayToPing());
            };
            currentIpTimer.Start();

            RefreshInterfaces();
            ResumeLayout(true);
        }

        private void ShowTab(bool scanner)
        {
            if (scanner == onScanner) return;
            onScanner = scanner;
            Point centre = new Point(Left + Width / 2, Top + Height / 2);

            SuspendLayout();
            setterTab.BackColor = scanner ? Theme.Control : Theme.Blue;
            scannerTab.BackColor = scanner ? Theme.Blue : Theme.Control;
            setterPage.Visible = !scanner;
            scannerPage.Visible = scanner;

            if (scanner)
            {
                setterSize = ClientSize;
                float scale = setterSize.Width / (float)SetterDesignSize.Width;
                FormBorderStyle = FormBorderStyle.Sizable;
                MaximizeBox = true;
                ClientSize = scannerSize.IsEmpty ? new Size((int)(1040 * scale), (int)(660 * scale)) : scannerSize;
                MinimumSize = new Size((int)(860 * scale), (int)(500 * scale));
                AcceptButton = scannerPage.ScanButton; // Enter must not apply IP settings from here
                CancelButton = null;
            }
            else
            {
                if (WindowState == FormWindowState.Maximized) WindowState = FormWindowState.Normal;
                scannerSize = ClientSize;
                MinimumSize = Size.Empty;
                FormBorderStyle = FormBorderStyle.FixedSingle;
                MaximizeBox = false;
                ClientSize = setterSize;
                AcceptButton = applyButton;
                CancelButton = cancelButton;
            }
            ResumeLayout(true);

            // Grow and shrink around the same spot, without leaving the screen.
            if (WindowState == FormWindowState.Normal)
            {
                Rectangle area = Screen.FromPoint(centre).WorkingArea;
                Left = Math.Max(area.Left, Math.Min(centre.X - Width / 2, area.Right - Width));
                Top = Math.Max(area.Top, Math.Min(centre.Y - Height / 2, area.Bottom - Height));
            }
            if (scanner) scannerPage.Activate(SelectedInterface());
        }

        // A horizontal group of controls, centred in the window.
        private static FlowLayoutPanel Row(params Control[] controls)
        {
            FlowLayoutPanel panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Anchor = AnchorStyles.None, Margin = new Padding(0, 5, 0, 5) };
            panel.Controls.AddRange(controls);
            return panel;
        }

        private static Label Caption(string text)
        {
            return new Label { Text = text, AutoSize = true, Anchor = AnchorStyles.None, MinimumSize = new Size(0, 23), TextAlign = ContentAlignment.MiddleCenter };
        }

        private IconButton Shortcut(Icons icon, string help, EventHandler onClick)
        {
            IconButton button = new IconButton(icon, help);
            button.Click += onClick;
            toolTip.SetToolTip(button, help);
            return button;
        }

        private void RefreshInterfaces()
        {
            ShowInterfaces(NetworkConfig.ListInterfaces());
        }

        private void RefreshIfAdaptersChanged()
        {
            // Rebuilding the list while it is open would snap it shut.
            if (interfaceBox.DroppedDown) return;
            List<Adapter> adapters = NetworkConfig.ListInterfaces();
            if (Snapshot(adapters) != adapterSnapshot) ShowInterfaces(adapters);
        }

        private static string Snapshot(List<Adapter> adapters)
        {
            return string.Join("|", adapters.Select(a => a.Name + " " + a.Address + " " + a.Connected).ToArray());
        }

        private void ShowInterfaces(List<Adapter> adapters)
        {
            string selected = SelectedInterface();
            adapterSnapshot = Snapshot(adapters);
            interfaceBox.BeginUpdate();
            interfaceBox.Items.Clear();
            interfaceBox.Items.Add("Select an Interface");
            interfaceBox.Items.AddRange(adapters.ToArray());
            interfaceBox.SelectedIndex = 1 + adapters.FindIndex(a => a.Name == selected); // 0 if it has gone
            interfaceBox.EndUpdate();
            interfaceBox.Invalidate();
        }

        // Fills the preset list, keeping the current choice. The IP box is left as it is.
        private void ShowPresets(List<Preset> list)
        {
            Preset selected = presetBox.SelectedItem as Preset;
            presets = list;
            showingPresets = true;
            presetBox.BeginUpdate();
            presetBox.Items.Clear();
            presetBox.Items.Add(new Preset("", "")); // no preset
            presetBox.Items.AddRange(list.ToArray());
            presetBox.SelectedIndex = selected == null ? 0 : 1 + list.FindIndex(p => p.Ip == selected.Ip);
            presetBox.EndUpdate();
            showingPresets = false;
        }

        // Makes the open list wide enough for the longest description.
        private void FitPresetList()
        {
            int widest = presets.Select(p => TextRenderer.MeasureText(p.ToString(), presetBox.Font).Width).DefaultIfEmpty(0).Max();
            presetBox.DropDownWidth = Math.Max(presetBox.Width, widest + SystemInformation.VerticalScrollBarWidth);
        }

        private void EditPresets()
        {
            using (PresetsForm form = new PresetsForm(presetStore, presets))
                if (form.ShowDialog(this) == DialogResult.OK) ShowPresets(form.Presets);
        }

        // The gateway about to be applied; with DHCP or no address typed, the adapter's current one.
        private string GatewayToPing()
        {
            string ip = ipBox.Text.Trim();
            if (!dhcpBox.Checked && NetworkConfig.IsValidIPv4(ip)) return NetworkConfig.BuildGateway(ip, gatewayBox.Text);
            string name = SelectedInterface();
            return name == null ? "" : NetworkConfig.GetGateway(name);
        }

        // Index 0 is the "Select an Interface" placeholder.
        private string SelectedInterface()
        {
            return interfaceBox.SelectedIndex > 0 ? interfaceBox.SelectedItem.ToString() : null;
        }

        private void UpdateCurrentIp()
        {
            string name = SelectedInterface();
            currentIpLabel.Text = "Current IP Address: " + (name == null ? "" : NetworkConfig.GetCurrentIPv4(name));
        }

        private void OnDhcpChanged()
        {
            bool dhcp = dhcpBox.Checked;
            if (dhcp)
            {
                presetBox.SelectedIndex = 0;
                ipBox.Clear();
                subnetBox.SelectedIndex = DefaultSubnetIndex;
            }
            presetBox.Enabled = ipBox.Enabled = subnetBox.Enabled = gatewayBox.Enabled = !dhcp;
        }

        private void Apply()
        {
            string name = SelectedInterface();
            string ip = ipBox.Text.Trim();
            if (name == null || (!dhcpBox.Checked && !NetworkConfig.IsValidIPv4(ip)))
            {
                ShowError("Please select an interface and provide a valid IP address.");
                return;
            }

            string arguments;
            if (dhcpBox.Checked)
            {
                arguments = NetworkConfig.DhcpArguments(name);
            }
            else
            {
                string gateway = NetworkConfig.BuildGateway(ip, gatewayBox.Text);
                if (gateway.Length > 0 && !NetworkConfig.IsValidIPv4(gateway))
                {
                    ShowError("The gateway's last octet must be between 0 and 255, or blank for no gateway.");
                    return;
                }
                arguments = NetworkConfig.StaticArguments(name, ip, SubnetMasks[subnetBox.SelectedIndex], gateway);
            }

            string error;
            ShowApplied(false);
            watchedIp = null;
            UseWaitCursor = true;
            Cursor.Current = Cursors.WaitCursor;
            if (!dhcpBox.Checked && NetworkConfig.IsInUse(name, ip))
            {
                UseWaitCursor = false;
                if (!DarkDialog.Confirm(this, "Address in use", "Another device on this network is already using " + ip
                    + ".\n\nIf you use it too, both devices may lose their connection.", "Use anyway")) return;
                UseWaitCursor = true;
                Cursor.Current = Cursors.WaitCursor;
            }
            try { error = NetworkConfig.RunNetsh(arguments); }
            catch (Exception ex) { error = ex.Message; }
            finally { UseWaitCursor = false; }

            if (error != null) ShowError(error);
            else
            {
                ShowApplied(true);
                if (!dhcpBox.Checked)
                {
                    Stats.RecordUse();
                    watchedInterface = name;
                    watchedIp = ip;
                    watchUntil = DateTime.UtcNow.AddSeconds(15);
                }
            }
            UpdateCurrentIp();
        }

        // Turns the Apply button green for a moment.
        private void ShowApplied(bool applied)
        {
            appliedTimer.Stop();
            applyButton.Text = applied ? "Applied" : "Apply";
            applyButton.BackColor = applied ? Theme.DarkGreen : Theme.Blue;
            if (applied) appliedTimer.Start();
        }

        // Windows checks a new address for itself, which also covers networks we were not on before.
        private void WarnIfRefused()
        {
            if (watchedIp == null) return;
            string ip = watchedIp;
            bool refused = NetworkConfig.IsDuplicate(watchedInterface, ip);
            if (refused || DateTime.UtcNow > watchUntil) watchedIp = null;
            if (refused) ShowError("Another device is already using " + ip + ", so Windows is not using it. Choose a different address.");
        }

        private void Launch(string fileName, string arguments)
        {
            try { Process.Start(new ProcessStartInfo(fileName, arguments) { UseShellExecute = true }); }
            catch (Exception ex) { ShowError(ex.Message); }
        }

        private void ShowError(string message)
        {
            DarkDialog.Error(this, message);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                currentIpTimer.Dispose();
                appliedTimer.Dispose();
                toolTip.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Updater.CleanUp(Application.ExecutablePath);
            Application.Run(new MainForm());
        }
    }
}
