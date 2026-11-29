using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RedrixMirror;

/// <summary>
/// The handful of controls WinForms does not provide in a Windows 11 look: a rounded card, a
/// pill toggle, a slider, a navigation item, a flat button, a status line and the brand badge.
/// Their shapes and sizes follow Creative Stage Arc's (its app.css), and their colours come from
/// <see cref="Theme"/>, so they are right in both the dark and the light Windows theme.
///
/// All of them are painted with GDI+ rather than themed, because the stock controls either cannot
/// be dark at all (TrackBar ignores BackColor outright) or only follow in framework dark mode.
/// Painting them means the window looks the same on Windows 10 and 11 and on any .NET 9 build.
/// Only how they are drawn is theirs to decide: what they do (events, keys, values) is unchanged.
/// </summary>
internal sealed class Card : Panel
{
    public string Heading = "";
    public string Sub = "";
    public int Radius = 10;
    /// <summary>Y positions of the hairlines between setting rows.</summary>
    public readonly List<int> Dividers = new();
    /// <summary>Y coordinate where rows may start, i.e. below the heading block.</summary>
    public int ContentTop => Heading.Length == 0 ? 18 : (Sub.Length == 0 ? 52 : 70);

    public Card()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Theme.Window;      // so the rounded corners blend into the page
        ForeColor = Theme.Text;
        Font = Theme.Base;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.FillRound(g, r, Radius, Theme.Card, Theme.Border);
        if (Heading.Length > 0)
            TextRenderer.DrawText(g, Heading, Theme.Strong, new Point(20, 18), Theme.Text);
        if (Sub.Length > 0)
            TextRenderer.DrawText(g, Sub, Theme.Small, new Point(20, 42), Theme.TextFaint);
        if (Dividers.Count > 0)
        {
            g.SmoothingMode = SmoothingMode.None;
            using var pen = new Pen(Theme.Border);
            foreach (int y in Dividers) g.DrawLine(pen, 20, y, Width - 21, y);
        }
    }
}

/// <summary>Windows 11 pill toggle. Replaces CheckBox, which cannot be made to look dark.</summary>
internal sealed class ToggleSwitch : Control
{
    private bool _checked;
    private bool _hot;
    public event EventHandler? CheckedChanged;

    public ToggleSwitch()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Size = new Size(44, 22);
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = Theme.Card;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Checked
    {
        get => _checked;
        set
        {
            if (_checked == value) return;
            _checked = value;
            Invalidate();
            CheckedChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Set without raising CheckedChanged - for loading saved state into the UI.</summary>
    public void SetQuiet(bool value) { _checked = value; Invalidate(); }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }
    protected override void OnClick(EventArgs e) { Checked = !Checked; base.OnClick(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override bool IsInputKey(Keys keyData) => keyData == Keys.Space || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space) { Checked = !Checked; e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);

        // Track: 40 x 20, fully rounded. Off = outlined in the secondary text colour on the
        // control fill; on = solid accent.
        var r = new Rectangle(0, (Height - 20) / 2, 40, 20);
        int radius = r.Height / 2;
        if (_checked)
            Theme.FillRound(g, r, radius, _hot ? Theme.AccentHot : Theme.Accent, _hot ? Theme.AccentHot : Theme.Accent);
        else
            Theme.FillRound(g, r, radius, Theme.Control, Theme.TextDim);

        // Thumb: 10 px, growing to 12 px under the pointer, as in Stage ARC.
        int d = _hot ? 12 : 10;
        int inset = (r.Height - d) / 2;
        int cy = r.Y + inset;
        int cx = _checked ? r.Right - inset - d : r.X + inset;
        using (var knob = new SolidBrush(_checked ? Theme.OnAccent : Theme.TextDim))
            g.FillEllipse(knob, cx, cy, d, d);

        if (Focused)
        {
            using var pen = new Pen(Theme.Text) { DashStyle = DashStyle.Dot };
            var f = new Rectangle(r.X - 2, r.Y - 2, r.Width + 4, r.Height + 4);
            using var path = Theme.Round(f, radius + 2);
            g.DrawPath(pen, path);
        }
    }
}

/// <summary>
/// Windows 11 style slider. Replaces TrackBar, which always paints its own light background and
/// cannot be themed, and which is why the old settings window could not look dark.
/// </summary>
internal sealed class Slider : Control
{
    private float _min, _max = 1f, _value;
    private bool _drag, _hot;
    private const int Pad = 10;                // half the thumb, so the track ends where it should

    /// <summary>Raised while dragging and on each keyboard step.</summary>
    public event EventHandler? ValueChanged;

    public Slider()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Size = new Size(240, 28);
        TabStop = true;
        Cursor = Cursors.Hand;
        BackColor = Theme.Card;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Minimum { get => _min; set { _min = value; Clamp(); Invalidate(); } }
    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Maximum { get => _max; set { _max = value; Clamp(); Invalidate(); } }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public float Value
    {
        get => _value;
        set
        {
            float v = Math.Clamp(value, _min, _max);
            if (Math.Abs(v - _value) < 0.0000001f) return;
            _value = v;
            Invalidate();
            ValueChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    /// <summary>Set without raising ValueChanged - for loading saved state into the UI.</summary>
    public void SetQuiet(float value) { _value = Math.Clamp(value, _min, _max); Invalidate(); }

    private void Clamp() { _value = Math.Clamp(_value, _min, Math.Max(_min, _max)); }
    private float Fraction => _max > _min ? (_value - _min) / (_max - _min) : 0f;

    private void SetFromX(int x)
    {
        int usable = Math.Max(1, Width - Pad * 2);
        float t = Math.Clamp((x - Pad) / (float)usable, 0f, 1f);
        Value = _min + t * (_max - _min);
    }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left) { _drag = true; Focus(); SetFromX(e.X); }
        base.OnMouseDown(e);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_drag) SetFromX(e.X);
        base.OnMouseMove(e);
    }

    protected override void OnMouseUp(MouseEventArgs e) { _drag = false; base.OnMouseUp(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }

    protected override bool IsInputKey(Keys keyData) => keyData switch
    {
        Keys.Left or Keys.Right or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown => true,
        _ => base.IsInputKey(keyData),
    };

    protected override void OnKeyDown(KeyEventArgs e)
    {
        float span = _max - _min;
        float small = span / 100f, big = span / 10f;
        switch (e.KeyCode)
        {
            case Keys.Left: Value -= small; e.Handled = true; break;
            case Keys.Right: Value += small; e.Handled = true; break;
            case Keys.PageDown: Value -= big; e.Handled = true; break;
            case Keys.PageUp: Value += big; e.Handled = true; break;
            case Keys.Home: Value = _min; e.Handled = true; break;
            case Keys.End: Value = _max; e.Handled = true; break;
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);

        int cy = Height / 2;
        var track = new Rectangle(Pad, cy - 2, Math.Max(1, Width - Pad * 2), 4);
        Theme.FillRound(g, track, 2, Theme.Track, null);

        int filled = (int)Math.Round(track.Width * Fraction);
        if (filled > 0)
            Theme.FillRound(g, new Rectangle(track.X, track.Y, filled, track.Height), 2, Theme.Accent, null);

        // Thumb: a 20 px disc - the ring colour outside, the accent inside. The ring is 5 px at
        // rest, 4 px under the pointer and 6 px while dragging, which is what makes the accent
        // core look like it swells and presses.
        int tx = track.X + filled;
        const int D = 20;
        var disc = new Rectangle(tx - D / 2, cy - D / 2, D, D);
        using (var ring = new SolidBrush(Theme.ThumbRing)) g.FillEllipse(ring, disc);
        using (var edge = new Pen(Color.FromArgb(Theme.IsDark ? 64 : 40, 0, 0, 0)))
            g.DrawEllipse(edge, disc.X, disc.Y, disc.Width - 1, disc.Height - 1);
        int border = _drag ? 6 : _hot ? 4 : 5;
        int core = D - border * 2;
        using (var b = new SolidBrush(Theme.Accent))
            g.FillEllipse(b, tx - core / 2, cy - core / 2, core, core);

        if (Focused)
        {
            using var pen = new Pen(Theme.Text) { DashStyle = DashStyle.Dot };
            g.DrawEllipse(pen, disc.X - 2, disc.Y - 2, disc.Width + 3, disc.Height + 3);
        }
    }
}

/// <summary>Left-rail navigation item: optional Fluent glyph, label, accent bar when selected.</summary>
/// <summary>
/// One logical CPU in the affinity grid: a small square carrying its number, filled when the
/// process is allowed to run on it. Owner-drawn for the same reason the rest of this file is -
/// a WinForms CheckBox cannot be themed dark, and sixteen light checkboxes in a dark card look
/// like a bug.
/// </summary>
internal sealed class CpuBox : Control
{
    private bool _on;
    private bool _hot;

    public int Cpu;

    public CpuBox()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Size = new Size(34, 30);
        Cursor = Cursors.Hand;
        TabStop = true;
        BackColor = Theme.Card;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool On { get => _on; set { if (_on == value) return; _on = value; Invalidate(); } }

    /// <summary>Set without raising Click, for building the grid from the saved value.</summary>
    public void SetQuiet(bool v) { _on = v; Invalidate(); }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override bool IsInputKey(Keys k) => k == Keys.Space || k == Keys.Enter || base.IsInputKey(k);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnClick(EventArgs e)
    {
        if (Enabled) { _on = !_on; Invalidate(); }
        base.OnClick(e);
    }

    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);

        var r = new Rectangle(1, 1, Width - 4, Height - 4);
        Color fill = !Enabled ? Theme.Disabled
                   : _on     ? (_hot ? Theme.AccentHot : Theme.Accent)
                   : _hot    ? Theme.ControlHot
                             : Theme.Control;
        Theme.FillRound(g, r, 4, fill, _on && Enabled ? null : Theme.Border);

        Color text = !Enabled ? Theme.DisabledText
                   : _on     ? Theme.OnAccent
                             : Theme.Text;
        TextRenderer.DrawText(g, Cpu.ToString(), Theme.Small, r, text,
                              TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
    }
}

internal sealed class NavItem : Control
{
    private bool _hot;
    public string Glyph = "";
    public string Label = "";
    private bool _selected;

    public NavItem()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        Height = 38;
        Cursor = Cursors.Hand;
        TabStop = true;
        BackColor = Theme.Rail;
    }

    [Browsable(false)]
    [DesignerSerializationVisibility(DesignerSerializationVisibility.Hidden)]
    public bool Selected { get => _selected; set { _selected = value; Invalidate(); } }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override bool IsInputKey(Keys keyData) => keyData == Keys.Space || keyData == Keys.Enter || base.IsInputKey(keyData);

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);

        var r = new Rectangle(0, 0, Math.Max(1, Width - 1), Height - 1);
        if (_selected) Theme.FillRound(g, r, 4, Theme.NavSelected, null);
        else if (_hot) Theme.FillRound(g, r, 4, Theme.NavHot, null);

        if (_selected)
        {
            var bar = new Rectangle(r.X, r.Y + 11, 3, Math.Max(2, r.Height - 22));
            Theme.FillRound(g, bar, 2, Theme.Accent, null);
        }

        // 12 px in, an 18 px icon, a 12 px gap, then the label - Stage ARC's spacing.
        bool lit = _selected || _hot;
        int x = r.X + 12;
        var icons = Theme.Icons;          // local, so the null check is what the compiler sees
        if (icons != null && Glyph.Length > 0)
        {
            TextRenderer.DrawText(g, Glyph, icons, new Rectangle(x, r.Y, 18, r.Height),
                lit ? Theme.Text : Theme.TextDim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            x += 18 + 12;
        }
        TextRenderer.DrawText(g, Label, Theme.Base,
            new Rectangle(x, r.Y, r.Width - (x - r.X) - 6, r.Height),
            lit ? Theme.Text : Theme.TextDim,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (Focused && !_selected)
        {
            using var pen = new Pen(Theme.TextDim) { DashStyle = DashStyle.Dot };
            using var path = Theme.Round(r, 4);
            g.DrawPath(pen, path);
        }
    }
}

/// <summary>Flat rounded button in three weights: accent, standard and subtle.</summary>
internal sealed class FlatBtn : Button
{
    public enum Kind { Standard, Accent, Subtle }

    private bool _hot;
    public Kind Weight = Kind.Standard;
    public int Radius = 6;

    public FlatBtn()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        FlatStyle = FlatStyle.Flat;
        FlatAppearance.BorderSize = 0;
        BackColor = Theme.Card;
        ForeColor = Theme.Text;
        Font = Theme.Base;
        Height = 32;
        Cursor = Cursors.Hand;
        UseVisualStyleBackColor = false;
    }

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { _hot = false; Invalidate(); base.OnMouseLeave(e); }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(Parent?.BackColor ?? Theme.Window))
            g.FillRectangle(back, ClientRectangle);

        Color fill, text, border;
        switch (Weight)
        {
            case Kind.Accent:
                fill = Enabled ? (_hot ? Theme.AccentHot : Theme.Accent) : Theme.Disabled;
                text = Enabled ? Theme.OnAccent : Theme.DisabledText;
                border = fill;
                break;
            case Kind.Subtle:
                fill = _hot ? Theme.Control : Color.Transparent;
                text = Enabled ? Theme.Text : Theme.DisabledText;
                border = _hot ? Theme.Border : Color.Transparent;
                break;
            default:
                fill = Enabled ? (_hot ? Theme.ControlHot : Theme.Control) : Theme.Disabled;
                text = Enabled ? Theme.Text : Theme.DisabledText;
                border = Theme.Border;
                break;
        }

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        if (fill != Color.Transparent) Theme.FillRound(g, r, Radius, fill, border == Color.Transparent ? null : border);
        // Standard buttons sit on a slightly darker bottom edge, the Windows 11 / Stage ARC way.
        if (Weight == Kind.Standard && Enabled)
        {
            using var pen = new Pen(Theme.BorderStrong);
            g.DrawLine(pen, r.X + Radius, r.Bottom, r.Right - Radius, r.Bottom);
        }
        TextRenderer.DrawText(g, Text, Font, r, text,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);

        if (Focused && Enabled)
        {
            using var pen = new Pen(Theme.Text) { DashStyle = DashStyle.Dot };
            var f = new Rectangle(2, 2, Width - 5, Height - 5);
            using var path = Theme.Round(f, Radius);
            g.DrawPath(pen, path);
        }
    }
}

/// <summary>What the status line's dot shows.</summary>
internal enum StatusKind { Stopped, Error, Starting, Running }

/// <summary>
/// The sidebar's status line (Stage ARC's nav-foot): a coloured dot and the status text, which
/// wraps onto further lines rather than being cut off - the text carries the frame rate, the
/// sync mode, the audio route or the last error, and the sidebar is narrow.
/// </summary>
internal sealed class StatusPill : Control
{
    private StatusKind _kind;
    private string _text = "";

    public StatusPill()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(220, 64);
        BackColor = Theme.Rail;
        Font = Theme.Small;
    }

    public void Set(StatusKind kind, string text)
    {
        if (_kind == kind && _text == text) return;
        _kind = kind; _text = text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);

        Color dot = _kind switch
        {
            StatusKind.Running  => Theme.Good,
            StatusKind.Starting => Theme.Warn,
            StatusKind.Error    => Theme.Bad,
            _                   => Theme.TextFaint,
        };
        // The dot sits on the first line of text; a running mirror gets Stage ARC's soft halo.
        int lineH = TextRenderer.MeasureText("Ag", Font).Height;
        int cy = lineH / 2;
        if (_kind == StatusKind.Running)
        {
            using var halo = new SolidBrush(Color.FromArgb(60, dot));
            g.FillEllipse(halo, 0, cy - 7, 14, 14);
        }
        using (var b = new SolidBrush(dot)) g.FillEllipse(b, 3, cy - 4, 8, 8);

        TextRenderer.DrawText(g, _text, Font, new Rectangle(20, 0, Width - 20, Height),
            _kind == StatusKind.Running ? Theme.TextDim : Theme.TextFaint,
            TextFormatFlags.WordBreak | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }
}

/// <summary>
/// The app badge at the top of the sidebar: the icon's white wireframe TV on its red
/// gradient, drawn rather than shrunk from the .ico so it stays sharp at 36 px.
/// </summary>
internal sealed class BrandMark : Control
{
    public BrandMark()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(36, 36);
        BackColor = Theme.Rail;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);

        float n = Math.Min(Width, Height);
        var box = new Rectangle(0, 0, (int)n - 1, (int)n - 1);
        using (var path = Theme.Round(box, 8))
        using (var grad = new LinearGradientBrush(box, Theme.BrandTop, Theme.BrandBottom, LinearGradientMode.Vertical))
            g.FillPath(grad, path);

        // Same proportions as Assets/make_icon.py: screen outline, antenna V, stand bar.
        float stroke = Math.Max(2f, n * 0.075f);
        using var pen = new Pen(Color.White, stroke) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round };
        var screen = new RectangleF(n * 0.19f + stroke / 2, n * 0.30f + stroke / 2,
                                    n * 0.62f - stroke, n * 0.40f - stroke);
        using (var sp = RoundF(screen, n * 0.06f)) g.DrawPath(pen, sp);
        float top = n * 0.30f + stroke / 2;
        using (var ant = new Pen(Color.White, Math.Max(1.6f, n * 0.06f)) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(ant, n / 2, top, n * 0.34f, n * 0.11f);
            g.DrawLine(ant, n / 2, top, n * 0.66f, n * 0.11f);
        }
        float bh = Math.Max(2f, n * 0.06f);
        using (var bar = RoundF(new RectangleF(n * 0.30f, n * 0.78f, n * 0.40f, bh), bh / 2))
        using (var white = new SolidBrush(Color.White))
            g.FillPath(white, bar);
    }

    private static GraphicsPath RoundF(RectangleF r, float radius)
    {
        var p = new GraphicsPath();
        float d = Math.Min(radius * 2, Math.Min(r.Width, r.Height));
        if (d <= 0) { p.AddRectangle(r); return p; }
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }
}

/// <summary>
/// ComboBox drawn the Stage ARC way: rounded, a hairline border on a slightly darker bottom
/// edge, a thin chevron, and the accent along the bottom while it has the focus. Still a real
/// ComboBox - the list, the keyboard and every event are Windows' own - only the closed face
/// is painted here. An editable one keeps Windows' edit box and gets the frame around it.
/// </summary>
internal sealed class RoundedCombo : ComboBox
{
    public int Radius = 6;
    private bool _hot;

    private const int WM_PAINT = 0x000F;

    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct PAINTSTRUCT
    {
        public IntPtr hdc; public int fErase; public RECT rcPaint; public int fRestore; public int fIncUpdate;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] rgbReserved;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct COMBOBOXINFO
    {
        public int cbSize; public RECT rcItem; public RECT rcButton; public int stateButton;
        public IntPtr hwndCombo, hwndItem, hwndList;
    }

    [DllImport("user32.dll")] private static extern IntPtr BeginPaint(IntPtr hWnd, out PAINTSTRUCT ps);
    [DllImport("user32.dll")] private static extern bool EndPaint(IntPtr hWnd, ref PAINTSTRUCT ps);
    [DllImport("user32.dll")] private static extern bool GetComboBoxInfo(IntPtr hWnd, ref COMBOBOXINFO info);

    protected override void OnMouseEnter(EventArgs e) { _hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e)
    {
        // The edit box of an editable combo is a child window: moving onto it is a "leave".
        if (!ClientRectangle.Contains(PointToClient(Cursor.Position))) { _hot = false; Invalidate(); }
        base.OnMouseLeave(e);
    }
    protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
    protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    protected override void OnDropDownClosed(EventArgs e) { Invalidate(); base.OnDropDownClosed(e); }
    protected override void OnSelectedIndexChanged(EventArgs e) { base.OnSelectedIndexChanged(e); Invalidate(); }
    protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_PAINT && DropDownStyle == ComboBoxStyle.DropDownList)
        {
            BeginPaint(Handle, out var ps);
            try
            {
                using var screen = Graphics.FromHdc(ps.hdc);
                using var buf = BufferedGraphicsManager.Current.Allocate(screen, ClientRectangle);
                PaintFace(buf.Graphics, drawText: true);
                buf.Render(screen);
            }
            catch { /* a failed paint must never take the window down */ }
            finally { EndPaint(Handle, ref ps); }
            m.Result = IntPtr.Zero;
            return;
        }

        base.WndProc(ref m);

        if (m.Msg == WM_PAINT && DropDownStyle != ComboBoxStyle.DropDownList)
        {
            try
            {
                using var g = Graphics.FromHwnd(Handle);
                var info = new COMBOBOXINFO { cbSize = Marshal.SizeOf<COMBOBOXINFO>() };
                if (GetComboBoxInfo(Handle, ref info))
                    g.ExcludeClip(Rectangle.FromLTRB(info.rcItem.Left, info.rcItem.Top,
                                                     info.rcItem.Right, info.rcItem.Bottom));
                PaintFace(g, drawText: false);
            }
            catch { }
        }
    }

    private void PaintFace(Graphics g, bool drawText)
    {
        var back = Parent?.BackColor ?? Theme.Card;
        using (var b = new SolidBrush(back)) g.FillRectangle(b, ClientRectangle);

        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Color fill = !Enabled ? Theme.Disabled : (_hot || DroppedDown) ? Theme.ControlHot : Theme.Control;
        Theme.FillRound(g, r, Radius, fill, Theme.Border);

        g.SmoothingMode = SmoothingMode.None;
        if (Enabled && (Focused || DroppedDown))
        {
            using var pen = new Pen(Theme.Accent, 2f);
            g.DrawLine(pen, r.X + Radius, r.Bottom - 1, r.Right - Radius, r.Bottom - 1);
        }
        else if (Enabled)
        {
            using var pen = new Pen(Theme.BorderStrong);
            g.DrawLine(pen, r.X + Radius, r.Bottom, r.Right - Radius, r.Bottom);
        }

        if (drawText)
            TextRenderer.DrawText(g, Text, Font, new Rectangle(11, 0, Width - 11 - 32, Height),
                Enabled ? Theme.Text : Theme.DisabledText,
                TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis
                | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix);

        // Chevron, like the Stage ARC select arrow.
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int cx = Width - 17, cy = Height / 2;
        using (var pen = new Pen(Enabled ? Theme.TextDim : Theme.DisabledText, 1.4f)
               { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            g.DrawLines(pen, new[] { new PointF(cx - 4, cy - 2), new PointF(cx, cy + 2), new PointF(cx + 4, cy - 2) });
    }
}

/// <summary>Rounded frame for a borderless TextBox or NumericUpDown, matching RoundedCombo.</summary>
internal sealed class RoundBox : Panel
{
    public readonly Control Inner;
    public int Radius = 6;

    public RoundBox(Control inner)
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Inner = inner;
        BackColor = Theme.Card;
        Height = 32;
        if (inner is TextBox t) t.BorderStyle = BorderStyle.None;
        if (inner is NumericUpDown n) n.BorderStyle = BorderStyle.None;
        Controls.Add(inner);
        inner.Enter += (_, _) => Invalidate();
        inner.Leave += (_, _) => Invalidate();
    }

    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        Inner.SetBounds(10, Math.Max(0, (Height - Inner.Height) / 2), Math.Max(10, Width - 14), Inner.Height);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        Theme.FillRound(g, r, Radius, Inner.Enabled ? Theme.Control : Theme.Disabled, Theme.Border);
        g.SmoothingMode = SmoothingMode.None;
        if (Inner.ContainsFocus)
        {
            using var pen = new Pen(Theme.Accent, 2f);
            g.DrawLine(pen, r.X + Radius, r.Bottom - 1, r.Right - Radius, r.Bottom - 1);
        }
        else
        {
            using var pen = new Pen(Theme.BorderStrong);
            g.DrawLine(pen, r.X + Radius, r.Bottom, r.Right - Radius, r.Bottom);
        }
    }
}
