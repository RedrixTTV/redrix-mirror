using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RedrixMirror;

/// <summary>
/// The tray's right-click menu, drawn the way Creative Stage Arc draws its own: a near-black
/// menu with white text, rounded hover pills, thin separators, an accent tick for checked items
/// and Windows 11 rounded corners. Only the look comes from Stage ARC - the items and what they
/// do are Redrix Mirror's (see TrayContext).
///
/// In dark mode the colours are exactly Stage ARC's; in light mode they are the Windows 11
/// light equivalents, so the menu matches the system theme as the settings window does. The tick
/// uses the Windows accent colour rather than Stage ARC's orange. Colours are read each time the
/// menu opens, so a theme change shows up the next time it is opened.
/// </summary>
internal static class TrayMenu
{
    private static Color Back => Theme.IsDark ? Color.FromArgb(32, 32, 32) : Color.FromArgb(249, 249, 249);
    private static Color Hover => Theme.IsDark ? Color.FromArgb(56, 56, 56) : Color.FromArgb(234, 234, 234);
    private static Color Border => Theme.IsDark ? Color.FromArgb(58, 58, 58) : Color.FromArgb(224, 224, 224);
    private static Color Text => Theme.IsDark ? Color.White : Color.FromArgb(27, 27, 27);
    private static Color TextDisabled => Theme.IsDark ? Color.FromArgb(120, 120, 120) : Color.FromArgb(160, 160, 160);

    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static ContextMenuStrip Create()
    {
        var menu = new ContextMenuStrip
        {
            Renderer = new Renderer(),
            BackColor = Back,
            ForeColor = Text,
            ShowImageMargin = false,
            ShowCheckMargin = true,
            Font = new Font("Segoe UI", 9.5f),
            Padding = new Padding(2, 4, 2, 4),
        };
        // Rounded corners like native Windows 11 menus (ignored on Windows 10).
        menu.HandleCreated += (_, _) =>
        {
            int round = DWMWCP_ROUND;
            try { DwmSetWindowAttribute(menu.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref round, sizeof(int)); } catch { }
        };
        // Follow the Windows theme: re-read it, and recolour, each time the menu opens.
        menu.Opening += (_, _) =>
        {
            Theme.Refresh();
            menu.BackColor = Back;
            menu.ForeColor = Text;
            StyleItems(menu);
        };
        return menu;
    }

    public static void StyleItems(ContextMenuStrip menu)
    {
        foreach (ToolStripItem item in menu.Items)
        {
            item.ForeColor = Text;
            item.BackColor = Back;
            if (item is ToolStripMenuItem) item.Padding = new Padding(4, 5, 12, 5);
        }
    }

    private sealed class Renderer : ToolStripProfessionalRenderer
    {
        public Renderer() : base(new Colors()) { RoundedEdges = false; }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e)
        {
            using var fill = new SolidBrush(Back);
            e.Graphics.FillRectangle(fill, e.AffectedBounds);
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
