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

        private readonly ComboBox interfaceBox = NewDropDown(260);
        private readonly ComboBox presetBox = NewDropDown(180);
        private readonly ComboBox subnetBox = NewDropDown(180);
        private readonly CheckBox dhcpBox = new CheckBox { Text = "DHCP", AutoSize = true, Anchor = AnchorStyles.Left };
        private readonly TextBox ipBox = new TextBox { Width = 180, MaxLength = 15 };
        private readonly TextBox gatewayBox = new TextBox { Width = 50, MaxLength = 3, Text = "1" };
        private readonly Label ipError = new Label { Text = "Invalid IP Address", ForeColor = Color.Red, AutoSize = true, Anchor = AnchorStyles.Left, Visible = false };
        private readonly Label currentIpLabel = new Label { AutoSize = true, Anchor = AnchorStyles.None };
        private readonly ToolTip toolTip = new ToolTip();
        private readonly Timer currentIpTimer = new Timer { Interval = 1000 };

        public MainForm()
        {
            SuspendLayout();
            Text = "IPSetter";
            Font = SystemFonts.MessageBoxFont;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);

            presetBox.Items.AddRange(PresetIPs);
            presetBox.SelectedIndex = 0;
            for (int i = 0; i < SubnetMasks.Length; i++)
                subnetBox.Items.Add("/" + (FirstPrefixLength - i) + ", " + SubnetMasks[i]);
            subnetBox.SelectedIndex = DefaultSubnetIndex;

            TableLayoutPanel table = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Padding = new Padding(16) };

            Button refresh = new Button { Text = "Refresh", AutoSize = true };
            refresh.Click += delegate { RefreshInterfaces(); };
            AddRow(table, "Interface:", Row(interfaceBox, refresh));
            AddRow(table, "Preset IPs:", Row(presetBox));
            AddRow(table, "IP Address:", Row(ipBox, dhcpBox, ipError));
            AddRow(table, "Subnet:", Row(subnetBox));
            AddRow(table, "Gateway (last octet):", Row(gatewayBox));

            table.Controls.Add(currentIpLabel);
            table.SetColumnSpan(currentIpLabel, 2);

            Button cancel = new Button { Text = "Cancel", AutoSize = true };
            cancel.Click += delegate { Close(); };
            Button apply = new Button { Text = "Apply", AutoSize = true };
            apply.Click += delegate { Apply(); };
            AcceptButton = apply;
            CancelButton = cancel;
            FlowLayoutPanel buttons = Row(cancel, apply);
            buttons.Anchor = AnchorStyles.None;
            table.Controls.Add(buttons);
            table.SetColumnSpan(buttons, 2);

            FlowLayoutPanel shortcuts = Row(
                Shortcut("Network Settings", "Open Network Settings", delegate { Launch("ms-settings:network", ""); }),
                Shortcut("Ping Google", "Open a terminal and ping Google", delegate { Launch(Path.Combine(Environment.SystemDirectory, "cmd.exe"), "/k ping -t 8.8.8.8"); }),
                Shortcut("Stats", "Stats For Nerds", delegate { using (StatsForm stats = new StatsForm()) stats.ShowDialog(this); }));
            shortcuts.Anchor = AnchorStyles.Right;
            table.Controls.Add(shortcuts);
            table.SetColumnSpan(shortcuts, 2);

            Controls.Add(table);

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

        private static ComboBox NewDropDown(int width)
        {
            return new ComboBox { Width = width, DropDownStyle = ComboBoxStyle.DropDownList };
        }

        private static FlowLayoutPanel Row(params Control[] controls)
        {
            FlowLayoutPanel panel = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 4, 0, 4) };
            panel.Controls.AddRange(controls);
            return panel;
        }

        private static void AddRow(TableLayoutPanel table, string caption, Control content)
        {
            table.Controls.Add(new Label { Text = caption, AutoSize = true, Anchor = AnchorStyles.Right });
            table.Controls.Add(content);
        }

        private Button Shortcut(string text, string help, EventHandler onClick)
        {
            Button button = new Button { Text = text, AutoSize = true };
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
            MessageBox.Show(this, message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
