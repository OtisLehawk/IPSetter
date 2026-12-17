using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Net.NetworkInformation;
using System.Threading;
using System.Windows.Forms;

namespace IPSetter
{
    // Live ping of the gateway, or of an address of the user's choosing: green when it answers, red when not.
    public class PingPanel : FlowLayoutPanel
    {
        private const int TimeoutMilliseconds = 900;
        private const string Help =
            "Pings a device once a second so you can see when it comes up.\n" +
            "Green: it replied, with the reply time. Red: no reply.\n\n" +
            "Gateway: pings the gateway set above. With DHCP, or no IP entered,\n" +
            "it pings the selected adapter's current gateway.\n\n" +
            "Custom IP: type an address to ping that instead,\n" +
            "for example a new Ubiquiti device at 192.168.1.20.\n\n" +
            "Optional: this does not change any settings. Some devices block ping.";

        private readonly CheckBox gatewayCheck = new CheckBox { Text = "Gateway", Checked = true, AutoSize = true, Anchor = AnchorStyles.None };
        private readonly TextBox customBox = new TextBox { Width = 105, MaxLength = 15, Anchor = AnchorStyles.None, BorderStyle = BorderStyle.FixedSingle, BackColor = Theme.Field, ForeColor = Theme.Text };
        private readonly StatusDot dot = new StatusDot { Anchor = AnchorStyles.None };
        // The minimum width stops the row shifting sideways as the reply time changes.
        private readonly Label result = new Label { AutoSize = true, Anchor = AnchorStyles.None, MinimumSize = new Size(100, 0) };
        private readonly ToolTip toolTip = new ToolTip { AutoPopDelay = 30000, InitialDelay = 200 };

        private string gateway = "";
        private string shownTarget; // the address the dot currently describes
        private bool waiting;

        public PingPanel()
        {
            AutoSize = true;
            WrapContents = false;
            Anchor = AnchorStyles.None;
            Margin = new Padding(0, 2, 0, 2);

            HelpMark help = new HelpMark { Anchor = AnchorStyles.None, AccessibleName = "About ping", AccessibleDescription = Help };
            toolTip.SetToolTip(help, Help);

            Controls.Add(new Label { Text = "Ping", AutoSize = true, Anchor = AnchorStyles.None });
            Controls.Add(help);
            Controls.Add(gatewayCheck);
            Controls.Add(customBox);
            Controls.Add(dot);
            Controls.Add(result);

            Theme.Placeholder(customBox, "Custom IP");

            // As with DHCP and the IP box: one or the other.
            gatewayCheck.CheckedChanged += delegate
            {
                if (gatewayCheck.Checked) customBox.Clear();
                Check();
            };
            customBox.TextChanged += delegate
            {
                if (customBox.Text.Length > 0) gatewayCheck.Checked = false;
                Check();
            };
            // Enter in this box must not press Apply and change the adapter's settings.
            customBox.PreviewKeyDown += delegate(object s, PreviewKeyDownEventArgs e) { if (e.KeyCode == Keys.Enter) e.IsInputKey = true; };
            customBox.KeyDown += delegate(object s, KeyEventArgs e) { if (e.KeyCode == Keys.Enter) e.SuppressKeyPress = true; };
            Check();
        }

        // Called every second with the gateway that applies at the moment ("" if none).
        public void SetGateway(string currentGateway)
        {
            gateway = currentGateway;
            Check();
        }

        private string Target
        {
            get
            {
                string address = gatewayCheck.Checked ? gateway : customBox.Text.Trim();
                return NetworkConfig.IsValidIPv4(address) && address != "0.0.0.0" ? address : "";
            }
        }

        private void Check()
        {
            string target = Target;
            string none = gatewayCheck.Checked ? "no gateway" : "enter an address";
            // Never leave the last address's colour showing against a new one.
            if (target != shownTarget || (target.Length == 0 && result.Text != none))
            {
                shownTarget = target;
                Show(Theme.DimText, target.Length > 0 ? "..." : none);
            }
            if (target.Length == 0 || waiting || !IsHandleCreated) return;

            waiting = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                long milliseconds = -1;
                try
                {
                    using (Ping ping = new Ping())
                    {
                        PingReply reply = ping.Send(target, TimeoutMilliseconds);
                        if (reply.Status == IPStatus.Success) milliseconds = reply.RoundtripTime;
                    }
                }
                catch (PingException) { } // for example, no route while the adapter is changing
                catch (InvalidOperationException) { }

                try
                {
                    BeginInvoke((MethodInvoker)delegate
                    {
                        waiting = false;
                        if (target != Target) return;
                        if (milliseconds < 0) Show(Color.FromArgb(225, 80, 80), "no reply");
                        else Show(Theme.Green, (milliseconds < 1 ? "<1" : milliseconds.ToString()) + " ms");
                    });
                }
                catch (InvalidOperationException) { } // the window closed
            });
        }

        private void Show(Color color, string text)
        {
            dot.ForeColor = color;
            result.Text = text;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) toolTip.Dispose();
            base.Dispose(disposing);
        }
    }

    // A dot the same 12px size as the bottom-right icons; the "●" character is much smaller.
    public class StatusDot : Control
    {
        public StatusDot()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(16, 16);
            ForeColor = Theme.DimText;
        }

        protected override void OnForeColorChanged(EventArgs e) { base.OnForeColorChanged(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            float diameter = Width * 12f / 16f;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush brush = new SolidBrush(ForeColor))
                e.Graphics.FillEllipse(brush, (Width - diameter) / 2, (Height - diameter) / 2, diameter, diameter);
        }
    }

    // A circled question mark that explains something when hovered.
    public class HelpMark : Control
    {
        public HelpMark()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            Size = new Size(16, 16);
            Cursor = Cursors.Help;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            float diameter = Width * 13f / 16f;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(Theme.Green))
                e.Graphics.DrawEllipse(pen, (Width - diameter) / 2, (Height - diameter) / 2, diameter, diameter);
            using (Font font = new Font("Segoe UI", Height * 10f / 16f, GraphicsUnit.Pixel))
                TextRenderer.DrawText(e.Graphics, "?", font, ClientRectangle, Theme.Green,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }
    }
}
