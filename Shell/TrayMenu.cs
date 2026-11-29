using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RedrixMirror;

/// <summary>
/// The tray's right-click menu, drawn exactly the way Creative Stage Arc draws its own: always
/// the near-black menu with white text, rounded hover pills, thin separators, a tick for checked
/// items and Windows 11 rounded corners - Stage ARC's DarkMenu, colour for colour. The one
/// difference is the tick, which uses the Windows accent colour instead of Stage ARC's orange.
/// Submenus get the same treatment, so the quick settings look like the rest of the menu.
/// </summary>
internal static class TrayMenu
{
    private static readonly Color Back = Color.FromArgb(32, 32, 32);
    private static readonly Color Hover = Color.FromArgb(56, 56, 56);
    private static readonly Color Border = Color.FromArgb(58, 58, 58);
    private static readonly Color Text = Color.White;
    private static readonly Color TextDisabled = Color.FromArgb(120, 120, 120);

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static ContextMenuStrip Create()
    {
        var menu = new ContextMenuStrip();
        Dress(menu);
        // The accent can change while the app runs; the tick picks it up on the next open.
        menu.Opening += (_, _) => Theme.Refresh();
        return menu;
    }

    /// <summary>A submenu, dressed like the menu itself.</summary>
    public static ToolStripMenuItem Submenu(string text)
    {
        var item = new ToolStripMenuItem(text);
        if (item.DropDown is ToolStripDropDownMenu dd) Dress(dd);
        return item;
    }

    private static void Dress(ToolStripDropDownMenu menu)
    {
        menu.Renderer = new Renderer();
        menu.BackColor = Back;
        menu.ForeColor = Text;
        menu.ShowImageMargin = false;
        menu.ShowCheckMargin = true;
        menu.Font = new Font("Segoe UI", 9.5f);
        menu.Padding = new Padding(2, 4, 2, 4);
        // Rounded corners like native Windows 11 menus (ignored on Windows 10).
        menu.HandleCreated += (_, _) =>
        {
            int round = DWMWCP_ROUND;
            try { DwmSetWindowAttribute(menu.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)); } catch { }
        };
    }

    public static void StyleItems(ToolStrip menu)
    {
        foreach (ToolStripItem item in menu.Items) StyleItem(item);
    }

    public static void StyleItem(ToolStripItem item)
    {
        item.ForeColor = Text;
        item.BackColor = Back;
        if (item is ToolStripMenuItem mi)
        {
            mi.Padding = new Padding(4, 5, 12, 5);
            foreach (ToolStripItem sub in mi.DropDownItems) StyleItem(sub);
        }
    }

    private sealed class Renderer : ToolStripProfessionalRenderer
    {
        public Renderer() : base(new Colors()) { RoundedEdges = false; }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = e.Item?.Enabled == false ? TextDisabled : Text;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Text : TextDisabled;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            var bounds = new Rectangle(4, 1, e.Item.Width - 8, e.Item.Height - 2);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (e.Item.Selected && e.Item.Enabled)
            {
                using var fill = new SolidBrush(Hover);
                using var path = RoundRect(bounds, 4);
                e.Graphics.FillPath(fill, path);
            }
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            // An accent tick instead of the default boxed check.
            var r = e.ImageRectangle;
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using var pen = new Pen(Theme.Accent, 2f)
            {
                StartCap = LineCap.Round,
                EndCap = LineCap.Round,
                LineJoin = LineJoin.Round,
            };
            float cx = r.X + r.Width / 2f, cy = r.Y + r.Height / 2f;
            g.DrawLines(pen, new[]
            {
                new PointF(cx - 5, cy),
                new PointF(cx - 1.5f, cy + 3.5f),
                new PointF(cx + 5, cy - 4),
            });
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using var pen = new Pen(Border);
            e.Graphics.DrawLine(pen, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e)
        {
            using var pen = new Pen(Border);
            e.Graphics.DrawRectangle(pen, 0, 0, e.AffectedBounds.Width - 1, e.AffectedBounds.Height - 1);
        }

        private static GraphicsPath RoundRect(Rectangle r, int radius)
        {
            int d = radius * 2;
            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }

    /// <summary>Colours for the parts the renderer leaves to its colour table.</summary>
    private sealed class Colors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Back;
        public override Color ImageMarginGradientBegin => Back;
        public override Color ImageMarginGradientMiddle => Back;
        public override Color ImageMarginGradientEnd => Back;
        public override Color MenuBorder => Border;
        public override Color MenuItemBorder => Hover;
        public override Color MenuItemSelected => Hover;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Back;
        public override Color CheckBackground => Back;
        public override Color CheckSelectedBackground => Hover;
        public override Color CheckPressedBackground => Hover;
    }
}
