using System.Drawing;
using System.Windows.Forms;
using Microsoft.Win32;

namespace IPSetter
{
    // Usage counters, kept in the registry (the Windows counterpart of UserDefaults).
    public static class Stats
    {
        private const string KeyPath = @"Software\IPSetter";
        private const int KeystrokesPerUse = 45;

        public static int TotalTimesUsed { get { return Read("totalTimesUsed"); } }
        public static int KeystrokesSaved { get { return Read("keystrokesSaved"); } }

        public static void RecordUse()
        {
            Write(TotalTimesUsed + 1, KeystrokesSaved + KeystrokesPerUse);
        }

        public static void Reset()
        {
            Write(0, 0);
        }

        private static int Read(string name)
        {
            using (RegistryKey key = Registry.CurrentUser.OpenSubKey(KeyPath))
            {
                object value = key == null ? null : key.GetValue(name);
                return value is int ? (int)value : 0;
            }
        }

        private static void Write(int timesUsed, int keystrokes)
        {
            using (RegistryKey key = Registry.CurrentUser.CreateSubKey(KeyPath))
            {
                key.SetValue("totalTimesUsed", timesUsed);
                key.SetValue("keystrokesSaved", keystrokes);
            }
        }
    }

    public class StatsForm : Form
    {
        private readonly Label timesUsed = new Label { AutoSize = true, Anchor = AnchorStyles.None };
        private readonly Label keystrokes = new Label { AutoSize = true, Anchor = AnchorStyles.None };

        public StatsForm()
        {
            SuspendLayout();
            Theme.Apply(this);
            Text = "Stats";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;
            AutoSize = true;
            AutoSizeMode = AutoSizeMode.GrowAndShrink;

            TableLayoutPanel table = new TableLayoutPanel { AutoSize = true, ColumnCount = 1, Padding = new Padding(24, 16, 24, 16) };
            table.Controls.Add(new Label
            {
                Text = "Stats For Nerds!",
                Font = new Font(Font.FontFamily, 16F, FontStyle.Bold),
                ForeColor = Theme.Green,
                AutoSize = true,
                Anchor = AnchorStyles.None,
                Margin = new Padding(3, 3, 3, 12)
            });
            table.Controls.Add(timesUsed);
            table.Controls.Add(keystrokes);

            Button reset = Theme.Button("Reset Counters", Theme.Red);
            reset.Click += delegate
            {
                if (DarkDialog.ConfirmReset(this))
                {
                    Stats.Reset();
                    ShowCounts();
                }
            };
            Button close = Theme.Button("Close", Theme.Blue);
            close.DialogResult = DialogResult.Cancel;
            CancelButton = close;

            FlowLayoutPanel buttons = new FlowLayoutPanel { AutoSize = true, Anchor = AnchorStyles.None, Margin = new Padding(0, 12, 0, 0) };
            buttons.Controls.Add(reset);
            buttons.Controls.Add(close);
            table.Controls.Add(buttons);

            Controls.Add(table);
            ShowCounts();
            ResumeLayout(true);
        }

        private void ShowCounts()
        {
            timesUsed.Text = "Total Times Used: " + Stats.TotalTimesUsed;
            keystrokes.Text = "Keystrokes Saved: " + Stats.KeystrokesSaved;
        }
    }
}
