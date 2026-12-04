using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace IPSetter
{
    public class MainForm : Form
    {
        // Add your preset IPs here
        private static readonly string[] PresetIPs =
        {
            "",
            "192.168.88.250",
            "192.168.11.250",
            "192.168.1.250",
            "192.168.0.250",
            "169.254.1.250"
        };

        private static readonly string[] SubnetMasks =
        {
            "255.255.255.252", "255.255.255.248", "255.255.255.240", "255.255.255.224", "255.255.255.192",
            "255.255.255.128", "255.255.255.0", "255.255.254.0", "255.255.252.0", "255.255.248.0",
            "255.255.240.0", "255.255.224.0", "255.255.192.0", "255.255.128.0", "255.255.0.0"
        };
        private const int FirstPrefixLength = 30; // prefix of SubnetMasks[0]
        private const int DefaultSubnetIndex = 6; // /24

        private readonly ComboBox interfaceBox = new DarkComboBox { Width = 240 };
        private readonly ComboBox presetBox = new DarkComboBox { Width = 180 };
        private readonly ComboBox subnetBox = new DarkComboBox { Width = 180 };
        private readonly CheckBox dhcpBox = new CheckBox { Text = "DHCP", AutoSize = true, Anchor = AnchorStyles.None };
        private readonly TextBox ipBox = new TextBox { Width = 150, MaxLength = 15, Anchor = AnchorStyles.None, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Field, ForeColor = Theme.Text };
        private readonly TextBox gatewayBox = new TextBox { Width = 40, MaxLength = 3, Text = "1", Anchor = AnchorStyles.None, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Field, ForeColor = Theme.Text };
        private readonly Label ipError = new Label { Text = "Invalid IP Address", ForeColor = Color.Tomato, AutoSize = true, Anchor = AnchorStyles.None, Visible = false };
        private readonly Label currentIpLabel = new Label { AutoSize = true, Anchor = AnchorStyles.None, Margin = new Padding(0, 8, 0, 8) };
        private readonly ToolTip toolTip = new ToolTip();
        private readonly Timer currentIpTimer = new Timer { Interval = 1000 };

        public MainForm()
        {
            SuspendLayout();
            Theme.Apply(this);
            Text = "Lehawk's IPSetter";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(560, 340);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            presetBox.Items.AddRange(PresetIPs);
            presetBox.SelectedIndex = 0;
            for (int i = 0; i < SubnetMasks.Length; i++)
                subnetBox.Items.Add("/" + (FirstPrefixLength - i) + ", " + SubnetMasks[i]);
            subnetBox.SelectedIndex = DefaultSubnetIndex;

            TableLayoutPanel table = new TableLayoutPanel { Dock = DockStyle.Top, Height = 300, ColumnCount = 1, Padding = new Padding(0, 20, 0, 0) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));

            Button refresh = Theme.Button("Refresh", Theme.Control);
            refresh.AutoSize = false;
            refresh.MinimumSize = Size.Empty;
            refresh.Size = new Size(75, 23);
            refresh.Click += delegate { RefreshInterfaces(); };
            table.Controls.Add(Row(Caption("Select Interface"), interfaceBox, refresh));
            table.Controls.Add(Row(Caption("Preset IPs"), presetBox));
            table.Controls.Add(Row(dhcpBox, ipBox, ipError));
            table.Controls.Add(Row(Caption("Subnet"), subnetBox));
            table.Controls.Add(Row(Caption("Gateway:"), gatewayBox));
            table.Controls.Add(currentIpLabel);

            Button cancel = Theme.Button("Cancel", Theme.Control);
            cancel.Click += delegate { Close(); };
            Button apply = Theme.Button("Apply", Theme.Blue);
            apply.Click += delegate { Apply(); };
            AcceptButton = apply;
            CancelButton = cancel;
            table.Controls.Add(Row(cancel, apply));

            FlowLayoutPanel shortcuts = Row(
                Shortcut(Icons.Gear, "Open Network Settings", delegate { Launch("ms-settings:network", ""); }),
                Shortcut(Icons.Globe, "Open a terminal and ping Google", delegate { Launch(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/k ping -t 8.8.8.8"); }),
                Shortcut(Icons.Engine, "Stats For Nerds", delegate { using (StatsForm stats = new StatsForm()) stats.ShowDialog(this); }));
            shortcuts.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            shortcuts.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            shortcuts.Margin = new Padding(0);

            Controls.Add(table);
            Controls.Add(shortcuts);
            shortcuts.Location = new Point(ClientSize.Width - shortcuts.PreferredSize.Width - 10, ClientSize.Height - shortcuts.PreferredSize.Height - 8);

            Theme.Placeholder(ipBox, "Enter IP Address");
            ActiveControl = ipBox;

            presetBox.SelectedIndexChanged += delegate { ipBox.Text = (string)presetBox.SelectedItem; };
            ipBox.TextChanged += delegate { ipError.Visible = ipBox.Text.Length > 0 && !NetworkConfig.IsValidIPv4(ipBox.Text); };
            gatewayBox.KeyPress += delegate(object s, KeyPressEventArgs e) { e.Handled = !char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar); };
            dhcpBox.CheckedChanged += delegate { OnDhcpChanged(); };
            interfaceBox.SelectedIndexChanged += delegate { UpdateCurrentIp(); };

            // Windows can take several seconds to apply a new address, so keep the label live.
            currentIpTimer.Tick += delegate { UpdateCurrentIp(); };
            currentIpTimer.Start();

            RefreshInterfaces();
            ResumeLayout(true);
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
            string selected = interfaceBox.SelectedItem as string;
            interfaceBox.Items.Clear();
            interfaceBox.Items.Add("Select an Interface");
            interfaceBox.Items.AddRange(NetworkConfig.ListInterfaces().ToArray());
            int index = selected == null ? -1 : interfaceBox.Items.IndexOf(selected);
            interfaceBox.SelectedIndex = Math.Max(index, 0);
        }

        // Index 0 is the "Select an Interface" placeholder.
        private string SelectedInterface()
        {
            return interfaceBox.SelectedIndex > 0 ? (string)interfaceBox.SelectedItem : null;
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
            UseWaitCursor = true;
            Cursor.Current = Cursors.WaitCursor;
            try { error = NetworkConfig.RunNetsh(arguments); }
            catch (Exception ex) { error = ex.Message; }
            finally { UseWaitCursor = false; }

            if (error != null) ShowError(error);
            else if (!dhcpBox.Checked) Stats.RecordUse();
            UpdateCurrentIp();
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
            Application.Run(new MainForm());
        }
    }
}
