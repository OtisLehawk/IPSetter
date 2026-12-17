using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IPSetter
{
    public class Adapter
    {
        public string Name = "";
        public string Description = ""; // the hardware name, e.g. "Realtek USB GbE Family Controller"
        public string Address = "";
        public bool Connected;

        public override string ToString() { return Name; }
    }

    // The interface list: a green dot marks connected adapters, with their address and hardware name.
    public class InterfaceBox : DarkComboBox
    {
        protected override void DrawContent(Graphics g, Rectangle area, int index, bool inList)
        {
            Adapter adapter = index >= 0 && index < Items.Count ? Items[index] as Adapter : null;
            if (adapter == null) // the "Select an Interface" placeholder
            {
                base.DrawContent(g, area, index, inList);
                return;
            }

            int size = area.Height / 2 - 1;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (SolidBrush brush = new SolidBrush(adapter.Connected ? Theme.Green : Theme.Border))
                g.FillEllipse(brush, area.X + 3, area.Y + (area.Height - size) / 2, size, size);

            string text = adapter.Name + (adapter.Address.Length > 0 ? "   " + adapter.Address : "");
            if (inList) text += "   -   " + adapter.Description;
            Rectangle rest = new Rectangle(area.X + size + 8, area.Y, area.Width - size - 8, area.Height);
            TextRenderer.DrawText(g, text, Font, rest, Enabled ? Theme.Text : Theme.DimText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }
}
