using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace IPSetter
{
    // Dark colours and controls modelled on the macOS app.
    public static class Theme
    {
        public static readonly Color Background = Color.FromArgb(39, 39, 38);
        public static readonly Color Control = Color.FromArgb(92, 92, 91);
        public static readonly Color Field = Color.FromArgb(50, 50, 49);
        public static readonly Color Border = Color.FromArgb(110, 110, 109);
        public static readonly Color Text = Color.FromArgb(225, 225, 225);
        public static readonly Color DimText = Color.FromArgb(125, 125, 124);
        public static readonly Color Blue = Color.FromArgb(62, 62, 255);
        public static readonly Color Red = Color.FromArgb(200, 40, 40);
        public static readonly Color Green = Color.FromArgb(98, 200, 100);
        public static readonly Color DarkGreen = Color.FromArgb(40, 130, 50); // behind white text

        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
        private static extern int SetWindowTheme(IntPtr window, string appName, string idList);

        public static void Apply(Form form)
        {
            form.BackColor = Background;
            form.ForeColor = Text;
            form.Font = new Font("Segoe UI", 9F);
            form.HandleCreated += delegate
            {
                int enabled = 1;
                DwmSetWindowAttribute(form.Handle, 20, ref enabled, sizeof(int)); // dark title bar
            };
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, string lParam);

        // Greyed hint shown while a text box is empty.
        public static void Placeholder(TextBox box, string text)
        {
            const int EmSetCueBanner = 0x1501;
            box.HandleCreated += delegate { SendMessage(box.Handle, EmSetCueBanner, new IntPtr(1), text); };
        }

        // Makes the drop-down list's scrollbar dark.
        public static void DarkScrollBars(Control control)
        {
            control.HandleCreated += delegate { SetWindowTheme(control.Handle, "DarkMode_CFD", null); };
        }

        // The look shared by the scanner results and the preset editor.
        public static void Apply(DataGridView grid)
        {
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            grid.AllowUserToResizeRows = false;
            grid.RowHeadersVisible = false;
            grid.MultiSelect = false;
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
            grid.EditingControlShowing += delegate(object s, DataGridViewEditingControlShowingEventArgs e)
            {
                e.Control.BackColor = Theme.Field;
                e.Control.ForeColor = Theme.Text;
            };
            foreach (Control child in grid.Controls)
            {
                Control bar = child;
                bar.HandleCreated += delegate { SetWindowTheme(bar.Handle, "DarkMode_Explorer", null); };
            }
        }

        public static Button Button(string text, Color color)
        {
            Button button = new FlatButton
            {
                Text = text,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                MinimumSize = new Size(75, 25),
                FlatStyle = FlatStyle.Flat,
                BackColor = color,
                ForeColor = Text,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            return button;
        }
    }

    // A button without the pale outline Windows draws around the default button.
    public class FlatButton : Button
    {
        public override void NotifyDefault(bool value) { base.NotifyDefault(false); }
    }

    public class DarkComboBox : ComboBox
    {
        private const int WmPaint = 0x000F;
        private const int WmPrint = 0x0317;

        public DarkComboBox()
        {
            DropDownStyle = ComboBoxStyle.DropDownList;
            DrawMode = DrawMode.OwnerDrawFixed;
            FlatStyle = FlatStyle.Flat;
            BackColor = Theme.Control;
            ForeColor = Theme.Text;
            Theme.DarkScrollBars(this);
        }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            ItemHeight = Font.Height + 2;
        }

        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            bool highlighted = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush brush = new SolidBrush(highlighted ? Theme.Blue : Theme.Control))
                e.Graphics.FillRectangle(brush, e.Bounds);
            if (e.Index >= 0) DrawContent(e.Graphics, e.Bounds, e.Index, true);
        }

        // Draws one entry, either in the open list or in the closed box.
        protected virtual void DrawContent(Graphics g, Rectangle area, int index, bool inList)
        {
            if (index < 0) return;
            TextRenderer.DrawText(g, GetItemText(Items[index]), Font, area, Enabled ? Theme.Text : Theme.DimText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        // The closed box is painted over, because Windows draws its border and arrow button light.
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg == WmPaint)
                using (Graphics g = Graphics.FromHwnd(Handle)) PaintFace(g);
            else if (m.Msg == WmPrint)
                using (Graphics g = Graphics.FromHdc(m.WParam)) PaintFace(g);
        }

        private void PaintFace(Graphics g)
        {
            Rectangle all = new Rectangle(0, 0, Width, Height);
            using (SolidBrush brush = new SolidBrush(Enabled ? Theme.Control : Theme.Field))
                g.FillRectangle(brush, all);
            using (Pen pen = new Pen(Focused ? Theme.Blue : Theme.Border))
                g.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);

            DrawContent(g, new Rectangle(2, 0, Width - Height - 2, Height), SelectedIndex, false);

            float x = Width - Height / 2f, y = Height / 2f, s = Height / 7f;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (Pen pen = new Pen(Enabled ? Theme.Text : Theme.DimText, 1.5f))
                g.DrawLines(pen, new[] { new PointF(x - s, y - s / 2), new PointF(x, y + s / 2), new PointF(x + s, y - s / 2) });
        }
    }

    public enum Icons { Gear, Globe, Engine }

    // The small green icon buttons in the bottom-right corner.
    public class IconButton : Button
    {
        private readonly Icons icon;
        private bool hover;

        public IconButton(Icons icon, string description)
        {
            this.icon = icon;
            AccessibleName = description;
            Size = new Size(20, 20);
            Margin = new Padding(0);
            Cursor = Cursors.Hand;
        }

        protected override void OnMouseEnter(EventArgs e) { hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { hover = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(hover ? Theme.Field : Theme.Background);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;

            if (icon == Icons.Engine)
            {
                // Drawn by hand: the Windows icon font has no engine symbol. Coordinates are on a 24x24 grid.
                float scale = Width * 12f / 20f / 22f; // 22 grid units wide = 12px at 100% display scale
                g.TranslateTransform(Width / 2f - 12 * scale, Height / 2f - 12.5f * scale);
                g.ScaleTransform(scale, scale);
                using (Pen pen = new Pen(Theme.Green, 1f / scale) { LineJoin = LineJoin.Round })
                    g.DrawPolygon(pen, new[]
                    {
                        new PointF(7, 5), new PointF(15, 5), new PointF(15, 7), new PointF(12, 7), new PointF(12, 8),
                        new PointF(16, 8), new PointF(19, 11), new PointF(20, 11), new PointF(20, 9), new PointF(23, 9),
                        new PointF(23, 19), new PointF(20, 19), new PointF(20, 17), new PointF(19, 17), new PointF(17, 20),
                        new PointF(9, 20), new PointF(6, 17), new PointF(4, 17), new PointF(4, 15), new PointF(3, 15),
                        new PointF(3, 18), new PointF(1, 18), new PointF(1, 10), new PointF(3, 10), new PointF(3, 13),
                        new PointF(4, 13), new PointF(4, 9), new PointF(7, 8), new PointF(10, 8), new PointF(10, 7),
                        new PointF(7, 7)
                    });
                g.ResetTransform();
            }
            else
            {
                // Gear and globe from the icon font included with Windows 10 and 11.
                using (Font font = new Font("Segoe MDL2 Assets", Height * 12f / 20f, GraphicsUnit.Pixel))
                using (SolidBrush brush = new SolidBrush(Theme.Green))
                using (StringFormat format = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center })
                    g.DrawString(icon == Icons.Gear ? "" : "", font, brush, new RectangleF(0, 0, Width, Height), format);
            }

            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, ClientRectangle);
        }
    }

    // Replacement for MessageBox, which cannot be dark themed.
    public class DarkDialog : Form
    {
        // With a confirm text there is a Cancel button too; without one, only OK.
        private DarkDialog(string title, string message, string confirm)
        {
            SuspendLayout();
            Theme.Apply(this);
            Text = title;
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            TableLayoutPanel table = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(20, 16, 20, 12) };
            table.Controls.Add(new Label { Text = message, AutoSize = true, MaximumSize = new Size(380, 0), MinimumSize = new Size(240, 0), Margin = new Padding(3, 3, 3, 14) });

            FlowLayoutPanel buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Right };
            Button ok = Theme.Button(confirm ?? "OK", confirm != null ? Theme.Red : Theme.Blue);
            ok.DialogResult = DialogResult.OK;
            if (confirm != null)
            {
                // Cancel comes first so that it has focus and Enter does not confirm by accident.
                Button cancel = Theme.Button("Cancel", Theme.Control);
                cancel.DialogResult = DialogResult.Cancel;
                buttons.Controls.Add(cancel);
                AcceptButton = cancel;
                CancelButton = cancel;
            }
            else
            {
                AcceptButton = ok;
                CancelButton = ok;
            }
            buttons.Controls.Add(ok);
            table.Controls.Add(buttons);

            Controls.Add(table);
            ResumeLayout(true);
        }

        public static void Error(IWin32Window owner, string message)
        {
            using (DarkDialog dialog = new DarkDialog("Error", message, null)) dialog.ShowDialog(owner);
        }

        public static bool ConfirmReset(IWin32Window owner)
        {
            return Confirm(owner, "Reset Counters", "Are you sure you want to reset the counters?", "Reset");
        }

        public static bool Confirm(IWin32Window owner, string title, string message, string confirm)
        {
            using (DarkDialog dialog = new DarkDialog(title, message, confirm))
                return dialog.ShowDialog(owner) == DialogResult.OK;
        }
    }
}
