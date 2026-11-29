using System.Drawing;
using System.Drawing.Drawing2D;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

namespace RedrixMirror;

/// <summary>
/// Palette, fonts and the few native calls that make WinForms look like Windows 11, in the shape
/// of Creative Stage Arc: its surfaces, radii and type sizes, in dark or light to match the
/// Windows theme, with the user's own Windows accent colour rather than a fixed one.
///
/// The dark palette is Stage ARC's theme.css converted to solid colours (its translucent
/// "control" and "stroke" layers flattened onto the surface they sit on). The light palette is the
/// Windows 11 light equivalent of each.
///
/// <see cref="Refresh"/> re-reads the Windows theme and accent; the settings window calls it each
/// time it opens and the tray menu each time it opens, so a theme change shows up without a
/// restart. Everything degrades quietly: DWM calls are version-guarded, the framework colour mode
/// is reached by reflection, and the accent falls back to a fixed blue.
/// </summary>
internal static class Theme
{
    /// <summary>True when Windows is set to dark mode for apps.</summary>
    public static bool IsDark { get; private set; } = true;

    // -- Surfaces --
    public static Color Window { get; private set; }       // page background        (--bg)
    public static Color Rail { get; private set; }         // navigation sidebar     (--nav-bg)
    public static Color Card { get; private set; }         // card surface           (--surface)
    public static Color CardHot { get; private set; }      //                        (--surface-2)
    public static Color Control { get; private set; }      // input / button fill    (--control)
    public static Color ControlHot { get; private set; }   //                        (--control-hover)
    public static Color ControlPress { get; private set; } //                        (--control-press)
    public static Color Border { get; private set; }       // hairline               (--stroke)
    public static Color BorderStrong { get; private set; } // input bottom edge      (--stroke-strong)
    public static Color NavHot { get; private set; }       // nav item hover, on the sidebar
    public static Color NavSelected { get; private set; }  // nav item selected, on the sidebar
    public static Color Track { get; private set; }        // slider track (unfilled part)
    public static Color ThumbRing { get; private set; }    // slider thumb ring
    public static Color Disabled { get; private set; }
    public static Color DisabledText { get; private set; }

    // -- Text --
    public static Color Text { get; private set; }         // --text
    public static Color TextDim { get; private set; }      // --text-2
    public static Color TextFaint { get; private set; }    // --text-3

    // -- Status --
    public static Color Good { get; private set; }
    public static Color Bad { get; private set; }
    public static Color Warn { get; private set; }

    /// <summary>System accent colour, adjusted if needed so it reads on the current surface.</summary>
    public static Color Accent { get; private set; } = Color.FromArgb(0x0E, 0xA5, 0xE9);
    public static Color AccentHot { get; private set; } = Color.FromArgb(0x38, 0xB6, 0xEF);
    /// <summary>Text drawn on top of <see cref="Accent"/> - black on a light accent, white on a dark one.</summary>
    public static Color OnAccent { get; private set; } = Color.White;

    /// <summary>The app's own colour, for the badge in the sidebar: the red of the icon.</summary>
    public static readonly Color BrandTop = Color.FromArgb(246, 78, 78);
    public static readonly Color BrandBottom = Color.FromArgb(196, 16, 28);

    public static Font Base { get; private set; } = SystemFonts.MessageBoxFont ?? new Font("Segoe UI", 9f);
    public static Font Strong { get; private set; } = SystemFonts.MessageBoxFont ?? new Font("Segoe UI", 9f);
    public static Font Small { get; private set; } = SystemFonts.MessageBoxFont ?? new Font("Segoe UI", 8f);
    public static Font PageTitle { get; private set; } = SystemFonts.MessageBoxFont ?? new Font("Segoe UI", 16f);
    public static Font Brand { get; private set; } = SystemFonts.MessageBoxFont ?? new Font("Segoe UI", 11f);
    public static Font Mono { get; private set; } = new Font("Consolas", 9f);
    /// <summary>Fluent icon font, or null when neither icon font is installed (then no glyphs are drawn).</summary>
    public static Font? Icons { get; private set; }

    private static bool _init;

    static Theme() { ApplyPalette(); }

    /// <summary>Build fonts and read the Windows theme and accent. Safe to call more than once.</summary>
    public static void Init()
    {
        if (!_init)
        {
            _init = true;
            // Stage ARC's type: 14 px body, 12 px hints, 28 px semibold page titles, 15 px
            // semibold brand. 14 px is 10.5 pt at 96 dpi.
            string ui = PickFont("Segoe UI Variable Text", "Segoe UI");
            string uiSemi = PickFont("Segoe UI Variable Text Semibold", "Segoe UI Semibold", ui);
            string displaySemi = PickFont("Segoe UI Variable Display Semibold", "Segoe UI Semibold", ui);
            try
            {
                Base = new Font(ui, 10.5f, FontStyle.Regular, GraphicsUnit.Point);
                Strong = new Font(uiSemi, 10.5f, uiSemi == ui ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
                Small = new Font(ui, 9f, FontStyle.Regular, GraphicsUnit.Point);
                PageTitle = new Font(displaySemi, 21f, displaySemi == ui ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
                Brand = new Font(displaySemi, 11.25f, displaySemi == ui ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Point);
            }
            catch { /* keep the SystemFonts defaults */ }

            string? iconFont = FindFont("Segoe Fluent Icons", "Segoe MDL2 Assets");
            if (iconFont != null)
            {
                try { Icons = new Font(iconFont, 13f, FontStyle.Regular, GraphicsUnit.Point); } catch { Icons = null; }
            }
        }
        Refresh();
    }

    /// <summary>Re-read the Windows light/dark setting and accent colour.</summary>
    public static void Refresh()
    {
        IsDark = ReadAppsUseDark();
        ApplyPalette();

        var a = ReadAccent();
        if (a.HasValue)
        {
            Accent = Readable(a.Value);
            AccentHot = IsDark ? Lighten(Accent, 0.16f) : Darken(Accent, 0.12f);
        }
        OnAccent = Luminance(Accent) > 0.62 ? Color.FromArgb(0x10, 0x10, 0x10) : Color.White;
    }

    private static void ApplyPalette()
    {
        if (IsDark)
        {
            Window = Hex(0x202020); Rail = Hex(0x1B1B1B); Card = Hex(0x2B2B2B); CardHot = Hex(0x323232);
            Control = Hex(0x383838); ControlHot = Hex(0x3E3E3E); ControlPress = Hex(0x333333);
            Border = Hex(0x3C3C3C); BorderStrong = Hex(0x4D4D4D);
            NavHot = Hex(0x2A2A2A); NavSelected = Hex(0x303030);
            Track = Hex(0x4D4D4D); ThumbRing = Hex(0x454545);
            Disabled = Hex(0x2A2A2A); DisabledText = Hex(0x6A6A6A);
            Text = Hex(0xFFFFFF); TextDim = Hex(0xC9C9C9); TextFaint = Hex(0x8F8F8F);
            Good = Hex(0x6CCB5F); Warn = Hex(0xFCE100); Bad = Hex(0xFF99A4);
        }
        else
        {
            Window = Hex(0xF3F3F3); Rail = Hex(0xEBEBEB); Card = Hex(0xFBFBFB); CardHot = Hex(0xF6F6F6);
            Control = Hex(0xFEFEFE); ControlHot = Hex(0xF5F5F5); ControlPress = Hex(0xEFEFEF);
            Border = Hex(0xE5E5E5); BorderStrong = Hex(0xC8C8C8);
            NavHot = Hex(0xE1E1E1); NavSelected = Hex(0xDCDCDC);
            Track = Hex(0xC4C4C4); ThumbRing = Hex(0xFFFFFF);
            Disabled = Hex(0xF0F0F0); DisabledText = Hex(0xA0A0A0);
            Text = Hex(0x1B1B1B); TextDim = Hex(0x5C5C5C); TextFaint = Hex(0x8A8A8A);
            Good = Hex(0x0F7B0F); Warn = Hex(0x9D5D00); Bad = Hex(0xC42B1C);
        }
    }

    private static Color Hex(int rgb) => Color.FromArgb(0xFF, (rgb >> 16) & 0xFF, (rgb >> 8) & 0xFF, rgb & 0xFF);

    /// <summary>Windows' "app mode": AppsUseLightTheme = 0 means dark. Missing means dark, which
    /// is what this app looked like before it followed the system at all.</summary>
    private static bool ReadAppsUseDark()
    {
        try
        {
            object? v = Registry.GetValue(
                @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                "AppsUseLightTheme", null);
            if (v is int light) return light == 0;
        }
        catch { }
        return true;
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

    /// <summary>A very dark accent disappears against a dark page and a very light one against a
    /// light page, so move it towards readable for whichever is showing.</summary>
    private static Color Readable(Color c)
    {
        int guard = 0;
        if (IsDark) while (Luminance(c) < 0.32 && guard++ < 12) c = Lighten(c, 0.12f);
        else while (Luminance(c) > 0.48 && guard++ < 12) c = Darken(c, 0.12f);
        return c;
    }

    public static Color Lighten(Color c, float amount)
    {
        int R(int v) => Math.Min(255, (int)Math.Round(v + (255 - v) * amount));
        return Color.FromArgb(c.A, R(c.R), R(c.G), R(c.B));
    }

    public static Color Darken(Color c, float amount)
    {
        int R(int v) => Math.Max(0, (int)Math.Round(v * (1 - amount)));
        return Color.FromArgb(c.A, R(c.R), R(c.G), R(c.B));
    }

    public static Color Mix(Color a, Color b, float t)
    {
        int M(int x, int y) => (int)Math.Round(x + (y - x) * t);
        return Color.FromArgb(255, M(a.R, b.R), M(a.G, b.G), M(a.B, b.B));
    }

    // -- Painting helpers ---------------------------------------------------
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

    // -- Native polish: title bar, scroll bars, framework colour mode ------
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_CAPTION_COLOR = 35;
    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)]
    private static extern int SetWindowTheme(IntPtr hwnd, string? subAppName, string? subIdList);

    /// <summary>
    /// Title bar in the window's own colours, as Stage ARC does: dark or light to match, and on
    /// Windows 11 the caption painted the page colour so the title bar and window read as one.
    /// Rounded corners too. All no-ops on older Windows, so each call is ignored on failure.
    /// </summary>
    public static void ApplyWindowChrome(Form form)
    {
        if (!form.IsHandleCreated) return;
        try
        {
            int dark = IsDark ? 1 : 0;
            DwmSetWindowAttribute(form.Handle, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));
            int caption = Window.R | (Window.G << 8) | (Window.B << 16);   // COLORREF is 0x00BBGGRR
            DwmSetWindowAttribute(form.Handle, DWMWA_CAPTION_COLOR, ref caption, sizeof(int));
            int corner = DWMWCP_ROUND;
            DwmSetWindowAttribute(form.Handle, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));
        }
        catch { }
    }

    /// <summary>Scroll bars in the current theme: uxtheme's dark variant in dark mode, the
    /// standard one in light mode. A BackColor alone does not reach them.</summary>
    public static void ThemeScrollBars(Control c)
    {
        if (!c.IsHandleCreated) return;
        try { SetWindowTheme(c.Handle, IsDark ? "DarkMode_Explorer" : "Explorer", null); } catch { }
    }

    /// <summary>
    /// Have the framework follow the Windows theme where the running .NET can (.NET 9 added
    /// Application.SetColorMode, still marked experimental): SystemColorMode.System means dark
    /// when Windows is dark and light when it is light. Reached by reflection on purpose - no
    /// compile-time dependency on an experimental API, and nothing happens on a runtime without
    /// it. It covers the native bits the painted controls cannot: combo box drop-downs, the
    /// numeric spin buttons, scroll bars.
    /// </summary>
    public static void TryFrameworkColorMode()
    {
        try
        {
            var mode = typeof(Application).Assembly.GetType("System.Windows.Forms.SystemColorMode");
            var setter = typeof(Application).GetMethod("SetColorMode", BindingFlags.Public | BindingFlags.Static);
            if (mode == null || setter == null) return;
            setter.Invoke(null, new[] { Enum.Parse(mode, "System") });
        }
        catch { }
    }

    /// <summary>Flat combo box with its drop-down items painted in the theme, because an unstyled
    /// drop-down list keeps the framework's own colours on a runtime without colour modes.</summary>
    public static void StyleCombo(ComboBox c)
    {
        c.FlatStyle = FlatStyle.Flat;
        c.BackColor = Control;
        c.ForeColor = Text;
        c.Font = Base;
        c.DrawMode = DrawMode.OwnerDrawFixed;
        c.ItemHeight = 24;
        c.DrawItem += (_, e) =>
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using var bg = new SolidBrush(sel ? Mix(Control, Accent, IsDark ? 0.45f : 0.22f) : Control);
            e.Graphics.FillRectangle(bg, e.Bounds);
            string text = c.Items[e.Index]?.ToString() ?? "";
            TextRenderer.DrawText(e.Graphics, text, Base,
                new Rectangle(e.Bounds.X + 8, e.Bounds.Y, e.Bounds.Width - 10, e.Bounds.Height),
                Text, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
        };
    }

    /// <summary>Numeric box in the theme. The spin buttons themselves are drawn by Windows and
    /// follow along where the framework colour mode is active.</summary>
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
