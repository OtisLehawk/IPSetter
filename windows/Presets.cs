using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using System.Xml;
using System.Xml.Linq;

namespace IPSetter
{
    // One entry of the Preset IPs list.
    public class Preset
    {
        public readonly string Ip;
        public readonly string Description;

        public Preset(string ip, string description)
        {
            Ip = ip;
            Description = description;
        }

        public override string ToString() { return Description.Length > 0 ? Ip + "  -  " + Description : Ip; }
    }

    // The user's presets, kept in a file beside the scanner comments.
    public class PresetStore
    {
        private readonly string path;

        public PresetStore(string path)
        {
            this.path = path;
        }

        public static string DefaultPath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "IPSetter", "presets.xml");
            }
        }

        // Used until the user saves a list of their own.
        public static List<Preset> Defaults()
        {
            return new List<Preset>
            {
                new Preset("192.168.88.250", "Mikrotik"),
                new Preset("192.168.1.250", "Common/Ubiquiti"),
                new Preset("192.168.0.250", "TP-Link/D-Link"),
                new Preset("169.254.1.250", "Cambium")
            };
        }

        public List<Preset> Load()
        {
            if (!File.Exists(path)) return Defaults();
            try
            {
                return XDocument.Load(path).Root.Elements("preset")
                    .Select(p => new Preset((string)p.Attribute("ip") ?? "", p.Value))
                    .Where(p => NetworkConfig.IsValidIPv4(p.Ip))
                    .ToList();
            }
            catch (XmlException)
            {
                // Keep a copy of the unreadable file so saving does not destroy it.
                File.Copy(path, path + ".damaged", true);
                return Defaults();
            }
        }

        public void Save(IEnumerable<Preset> presets)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            XDocument document = new XDocument(new XElement("presets",
                presets.Select(p => new XElement("preset", new XAttribute("ip", p.Ip), p.Description))));

            // Write beside the old file first, so a crash cannot leave it half written.
            string temporary = path + ".new";
            document.Save(temporary);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
    }

    // Adds, changes and removes presets. Nothing is kept until Save is pressed.
    public class PresetsForm : Form
    {
        private readonly PresetStore store;
        private readonly DataGridView grid = new DataGridView();

        public PresetsForm(PresetStore store, IEnumerable<Preset> presets)
        {
            this.store = store;
            SuspendLayout();
            Theme.Apply(this);
            Text = "Preset IPs";
            AutoScaleDimensions = new SizeF(96F, 96F);
            AutoScaleMode = AutoScaleMode.Dpi;
            ClientSize = new Size(440, 330);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.CenterParent;

            TableLayoutPanel table = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, Padding = new Padding(10) };
            table.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100F));
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            table.RowStyles.Add(new RowStyle(SizeType.Percent, 100F));
            table.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            table.Controls.Add(new Label { Text = "Click a cell to change it. Type in the empty last row to add a preset.", AutoSize = true, Margin = new Padding(3, 0, 3, 8) });

            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "ip", HeaderText = "IP Address", FillWeight = 40, MaxInputLength = 15, SortMode = DataGridViewColumnSortMode.NotSortable });
            grid.Columns.Add(new DataGridViewTextBoxColumn { Name = "description", HeaderText = "Description (optional)", FillWeight = 60, MaxInputLength = 40, SortMode = DataGridViewColumnSortMode.NotSortable });
            Theme.Apply(grid);
            grid.Dock = DockStyle.Fill;
            grid.EditMode = DataGridViewEditMode.EditOnEnter;
            grid.SelectionMode = DataGridViewSelectionMode.CellSelect;
            table.Controls.Add(grid);

            Button remove = Theme.Button("Remove", Theme.Control);
            remove.Click += delegate { RemoveCurrent(); };
            Button restore = Theme.Button("Restore defaults", Theme.Control);
            restore.Click += delegate { ShowPresets(PresetStore.Defaults()); };
            Button cancel = Theme.Button("Cancel", Theme.Control);
            cancel.DialogResult = DialogResult.Cancel;
            CancelButton = cancel;
            Button save = Theme.Button("Save", Theme.Blue);
            save.Click += delegate { Save(); };

            TableLayoutPanel buttons = new TableLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, ColumnCount = 5, Margin = new Padding(0, 8, 0, 0) };
            for (int i = 0; i < 5; i++)
                buttons.ColumnStyles.Add(i == 2 ? new ColumnStyle(SizeType.Percent, 100F) : new ColumnStyle(SizeType.AutoSize));
            buttons.Controls.Add(remove, 0, 0);
            buttons.Controls.Add(restore, 1, 0);
            buttons.Controls.Add(cancel, 3, 0);
            buttons.Controls.Add(save, 4, 0);
            table.Controls.Add(buttons);

            Controls.Add(table);
            ShowPresets(presets);
            ResumeLayout(true);
        }

        // The saved list, once the dialog has closed with OK.
        public List<Preset> Presets { get; private set; }

        protected override void OnFontChanged(EventArgs e)
        {
            base.OnFontChanged(e);
            grid.RowTemplate.Height = Font.Height + 8;
        }

        private void ShowPresets(IEnumerable<Preset> presets)
        {
            grid.CancelEdit();
            grid.Rows.Clear();
            foreach (Preset preset in presets) grid.Rows.Add(preset.Ip, preset.Description);
        }

        private void RemoveCurrent()
        {
            DataGridViewRow row = grid.CurrentRow;
            if (row == null || row.IsNewRow) return;
            grid.EndEdit();
            grid.Rows.Remove(row);
        }

        private void Save()
        {
            grid.EndEdit();
            List<Preset> presets = new List<Preset>();
            foreach (DataGridViewRow row in grid.Rows)
            {
                string ip = CellText(row, "ip"), description = CellText(row, "description");
                if (row.IsNewRow || (ip.Length == 0 && description.Length == 0)) continue;

                string problem = ip.Length == 0 ? "Enter an IP address for \"" + description + "\"."
                    : !NetworkConfig.IsValidIPv4(ip) ? "Not a valid IP address: " + ip
                    : presets.Any(p => p.Ip == ip) ? "This IP address is in the list twice: " + ip
                    : null;
                if (problem != null)
                {
                    DarkDialog.Error(this, problem);
                    grid.CurrentCell = row.Cells["ip"];
                    grid.Focus();
                    return;
                }
                presets.Add(new Preset(ip, description));
            }

            try { store.Save(presets); }
            catch (IOException ex) { DarkDialog.Error(this, "The presets could not be saved: " + ex.Message); return; }
            catch (UnauthorizedAccessException ex) { DarkDialog.Error(this, "The presets could not be saved: " + ex.Message); return; }

            Presets = presets;
            DialogResult = DialogResult.OK;
        }

        private static string CellText(DataGridViewRow row, string column)
        {
            return (Convert.ToString(row.Cells[column].Value) ?? "").Trim();
        }
    }
}
