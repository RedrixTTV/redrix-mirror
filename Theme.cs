using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RedrixMirror;

/// <summary>
/// Windows 11 style dark palette, fonts and the few native calls needed to make WinForms look
/// like it belongs on Windows 11: a dark title bar, dark scroll bars, and the framework's own
/// dark mode where the running .NET offers it.
///
/// Everything here degrades quietly. The DWM calls are version-guarded, the framework dark mode
/// is reached by reflection (so this compiles against any SDK and simply does nothing on an older
/// runtime), and the accent colour falls back to a fixed blue when the registry has nothing
/// useful. The painted controls in Controls.cs do the real work, so a failed native call costs
/// polish, never correctness.
/// </summary>
internal static class Theme
{
    // ── Surfaces (Windows 11 dark: a near-black page with slightly lighter cards) ──
    public static readonly Color Window = Color.FromArgb(0x20, 0x20, 0x20);
    public static readonly Color Rail = Color.FromArgb(0x1A, 0x1A, 0x1A);
    public static readonly Color Card = Color.FromArgb(0x2B, 0x2B, 0x2B);
    public static readonly Color CardHot = Color.FromArgb(0x32, 0x32, 0x32);
    public static readonly Color Control = Color.FromArgb(0x38, 0x38, 0x38);
    public static readonly Color ControlHot = Color.FromArgb(0x43, 0x43, 0x43);
    public static readonly Color Border = Color.FromArgb(0x3D, 0x3D, 0x3D);
    public static readonly Color BorderStrong = Color.FromArgb(0x55, 0x55, 0x55);

    // ── Text ──
    public static readonly Color Text = Color.FromArgb(0xF3, 0xF3, 0xF3);
    public static readonly Color TextDim = Color.FromArgb(0x9D, 0x9D, 0x9D);
    public static readonly Color TextFaint = Color.FromArgb(0x7A, 0x7A, 0x7A);

    // ── Status ──
    public static readonly Color Good = Color.FromArgb(0x4C, 0xC7, 0x6B);
    public static readonly Color Bad = Color.FromArgb(0xE8, 0x5C, 0x5C);
    public static readonly Color Warn = Color.FromArgb(0xE4, 0xB3, 0x4E);

    /// <summary>System accent colour, lightened if needed so it reads on a dark surface.</summary>
    public static Color Accent { get; private set; } = Color.FromArgb(0x0E, 0xA5, 0xE9);
    public static Color AccentHot { get; private set; } = Color.FromArgb(0x38, 0xB6, 0xEF);
    /// <summary>Text drawn on top of <see cref="Accent"/> - black on a light accent, white on a dark one.</summary>
    public static Color OnAccent { get; private set; } = Color.White;

    public static Font Base { get; private set; } = SystemFonts.MessageBoxFont ?? new Font("Segoe UI", 9f);
    public static Font Strong { get; private set; } = SystemFonts.MessageBoxFont ?? new Font("Segoe UI", 9f);
    public static Font Small { get; private set; } = SystemFonts.MessageBoxFont ?? new Font("Segoe UI", 8f);
    public static Font PageTitle { get; private set; } = SystemFonts.MessageBoxFont ?? new Font("Segoe UI", 16f);
    public static Font Brand { get; private set; } = SystemFonts.MessageBoxFont ?? new Font("Segoe UI", 11f);
    public static Font Mono { get; private set; } = new Font("Consolas", 9f);
    /// <summary>Fluent icon font, or null when neither icon font is installed (then no glyphs are drawn).</summary>
    public static Font? Icons { get; private set; }

    private static bool _init;

    /// <summary>Build fonts and read the accent colour. Safe to call more than once.</summary>
    public static void Init()
    {
        if (_init) return;
        _init = true;

        string ui = PickFont("Segoe UI Variable Text", "Segoe UI");
        string display = PickFont("Segoe UI Variable Display", "Segoe UI Variable Text", "Segoe UI");
        try
        {
            Base = new Font(ui, 9.75f, FontStyle.Regular, GraphicsUnit.Point);
            Strong = new Font(ui, 9.75f, FontStyle.Bold, GraphicsUnit.Point);
            Small = new Font(ui, 8.25f, FontStyle.Regular, GraphicsUnit.Point);
            PageTitle = new Font(display, 17f, FontStyle.Regular, GraphicsUnit.Point);
            Brand = new Font(display, 11.5f, FontStyle.Bold, GraphicsUnit.Point);
        }
        catch { /* keep the SystemFonts defaults */ }

        string? iconFont = FindFont("Segoe Fluent Icons", "Segoe MDL2 Assets");
        if (iconFont != null)
        {
            try { Icons = new Font(iconFont, 13f, FontStyle.Regular, GraphicsUnit.Point); } catch { Icons = null; }
        }

        var a = ReadAccent();
        if (a.HasValue)
        {
            Accent = Readable(a.Value);
            AccentHot = Lighten(Accent, 0.16f);
        }
        OnAccent = Luminance(Accent) > 0.62 ? Color.FromArgb(0x10, 0x10, 0x10) : Color.White;
    }

    private static string PickFont(params string[] names) => FindFont(names) ?? "Segoe UI";

    private static string? FindFont(params string[] names)
    {
        foreach (var n in names)
        {
            try
            {
                using var f = new Font(n, 9f);
                // WinForms silently substitutes a missing family, so compare what we got back.
                if (string.Equals(f.Name, n, StringComparison.OrdinalIgnoreCase)) return n;
            }
            catch { }
        }
        return null;
    }

    /// <summary>
    /// The user's accent colour. DWM stores AccentColor as 0xAABBGGRR (byte order reversed
    /// against Color.FromArgb), ColorizationColor as the more familiar 0xAARRGGBB.
    /// </summary>
    private static Color? ReadAccent()
    {
        try
        {
            object? v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "AccentColor", null);
            if (v is int abgr)
                return Color.FromArgb(0xFF, abgr & 0xFF, (abgr >> 8) & 0xFF, (abgr >> 16) & 0xFF);
            v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\DWM", "ColorizationColor", null);
            if (v is int argb)
                return Color.FromArgb(0xFF, (argb >> 16) & 0xFF, (argb >> 8) & 0xFF, argb & 0xFF);
        }
        catch { }
        return null;
    }

    private static double Luminance(Color c) => (0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B) / 255.0;

    /// <summary>A very dark accent disappears against the page, so lift it until it reads.</summary>
    private static Color Readable(Color c)
    {
        int guard = 0;
        while (Luminance(c) < 0.32 && guard++ < 12) c = Lighten(c, 0.12f);
        return c;
    }

    public static Color Lighten(Color c, float amount)
    {
        int R(int v) => Math.Min(255, (int)Math.Round(v + (255 - v) * amount));
        return Color.FromArgb(c.A, R(c.R), R(c.G), R(c.B));
    }

    public static Color Mix(Color a, Color b, float t)
    {
        int M(int x, int y) => (int)Math.Round(x + (y - x) * t);
        return Color.FromArgb(255, M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
    }

    // ── Painting helpers ──────────────────────────────────────────────────
    /// <summary>Rounded rectangle path. A radius of 0, or a rectangle too small for the corners,
    /// degrades to a plain rectangle instead of throwing.</summary>
    public static GraphicsPath Round(Rectangle r, int radius)
    {
        var p = new GraphicsPath();
        int d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0 || r.Width <= 0 || r.Height <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    public static void FillRound(Graphics g, Rectangle r, int radius, Color fill, Color? border = null)
    {
        if (r.Width <= 0 || r.Height <= 0) return;
        using var path = Round(r, radius);
        using var b = new SolidBrush(fill);
        g.FillPath(b, path);
        if (border.HasValue)
        {
            using var pen = new Pen(border.Value);
            g.DrawPath(pen, path);
        }
    }

    // ── Native polish: dark title bar, dark scroll bars, framework dark mode ──
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);

    /// <summary>Dark title bar and rounded corners for a window. Both are no-ops before
    /// Windows 10 20H1 / Windows 11, which is why each call is guarded and ignored on failure.</summary>
    public static void ApplyWindowChrome(Form form)
    {
        if (!form.IsHandleCreated) return;
        try
        {
            int on = 1;
            DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref on, sizeof(int));
            int corner = DWMWCP_ROUND;
            DwmSetWindowAttribute(form.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        }
        catch { }
    }

    /// <summary>Ask uxtheme for the dark scroll bars, which a plain dark BackColor does not give.</summary>
    public static void DarkScrollBars(Control c)
    {
        if (!c.IsHandleCreated) return;
        try { SetWindowTheme(c.Handle, "DarkMode_Explorer", null); } catch { }
    }

    /// <summary>
    /// Opt into the framework's own dark mode when the running .NET has it (.NET 9 added
    /// Application.SetColorMode, still marked experimental). Reached by reflection on purpose:
    /// no compile-time dependency on an experimental API, and nothing happens on a runtime
    /// without it. It is what turns the remaining native bits - combo box drop-downs, the
    /// numeric spin buttons, context menus - dark.
    /// </summary>
    public static void TryFrameworkDarkMode()
    {
        try
        {
            var mode = typeof(Application).Assembly.GetType("System.Windows.Forms.SystemColorMode");
            var setter = typeof(Application).GetMethod("SetColorMode", BindingFlags.Public | BindingFlags.Static);
            if (mode == null || setter == null) return;
            setter.Invoke(null, new[] { Enum.Parse(mode, "Dark") });
        }
        catch { }
    }

    /// <summary>Dark-styled combo box: flat, dark, and with its drop-down items painted by us,
    /// because an unstyled drop-down list stays light on a runtime without framework dark mode.</summary>
    public static void StyleCombo(ComboBox c)
    {
        c.FlatStyle = FlatStyle.Flat;
        c.BackColor = Control;
        c.ForeColor = Text;
        c.Font = Base;
        c.DrawMode = DrawMode.OwnerDrawFixed;
        c.ItemHeight = 22;
        c.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using var bg = new SolidBrush(sel ? Mix(Control, Accent, 0.45f) : Control);
            e.Graphics.FillRectangle(bg, e.Bounds);
            string text = c.Items[e.Index]?.ToString() ?? "";
            TextRenderer.DrawText(e.Graphics, text, Base,
                new Rectangle(e.Bounds.X + 6, e.Bounds.Y, e.Bounds.Width - 8, e.Bounds.Height),
                Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
    }

    /// <summary>Dark-styled numeric box. The spin buttons themselves are drawn by Windows and
    /// only follow along when framework dark mode is active.</summary>
    public static void StyleNumeric(NumericUpDown n)
    {
        n.BackColor = Control;
        n.ForeColor = Text;
        n.BorderStyle = BorderStyle.FixedSingle;
        n.Font = Base;
    }

    public static void StyleTextBox(TextBox t)
    {
        t.BackColor = Control;
        t.ForeColor = Text;
        t.BorderStyle = BorderStyle.FixedSingle;
        t.Font = Base;
    }
}
