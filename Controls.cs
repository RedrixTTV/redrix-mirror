using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace RedrixMirror;

/// <summary>
/// The handful of controls WinForms does not provide in a Windows 11 look: a rounded card, a
/// pill toggle, a slider, a navigation item, a flat button and a status pill.
///
/// All of them are painted with GDI+ rather than themed, because the stock controls either cannot
/// be dark at all (TrackBar ignores BackColor outright) or only follow in framework dark mode.
/// Painting them means the window looks the same on Windows 10 and 11 and on any .NET 9 build.
/// </summary>
internal sealed class Card : Panel
{
    public string Heading = "";
    public string Sub = "";
    public int Radius = 8;
    /// <summary>Y coordinate where rows may start, i.e. below the heading block.</summary>
    public int ContentTop => Heading.Length == 0 ? 14 : (Sub.Length == 0 ? 44 : 64);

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
            TextRenderer.DrawText(g, Heading, Theme.Strong, new Point(15, 14), Theme.Text);
        if (Sub.Length > 0)
            TextRenderer.DrawText(g, Sub, Theme.Small, new Point(15, 36), Theme.TextDim);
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

        var r = new Rectangle(0, (Height - 20) / 2, 43, 20);
        int radius = r.Height / 2;
        if (_checked)
        {
            Theme.FillRound(g, r, radius, _hot ? Theme.AccentHot : Theme.Accent, null);
        }
        else
        {
            Theme.FillRound(g, r, radius, _hot ? Theme.ControlHot : Color.FromArgb(0x2D, 0x2D, 0x2D),
                            _hot ? Theme.Text : Theme.TextDim);
        }

        int d = 12;
        int cy = r.Y + (r.Height - d) / 2;
        int cx = _checked ? r.Right - d - 4 : r.X + 4;
        using (var knob = new SolidBrush(_checked ? Theme.OnAccent : Theme.Text))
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
    private const int Pad = 9;                 // half the thumb, so the track ends where it should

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
        Theme.FillRound(g, track, 2, Color.FromArgb(0x4A, 0x4A, 0x4A), null);

        int filled = (int)Math.Round(track.Width * Fraction);
        if (filled > 0)
            Theme.FillRound(g, new Rectangle(track.X, track.Y, filled, track.Height), 2,
                            _hot || _drag ? Theme.AccentHot : Theme.Accent, null);

        // Thumb: dark disc, accent ring, accent core - the Windows 11 shape.
        int tx = track.X + filled;
        int outer = _hot || _drag || Focused ? 18 : 16;
        var disc = new Rectangle(tx - outer / 2, cy - outer / 2, outer, outer);
        using (var b = new SolidBrush(Color.FromArgb(0x2B, 0x2B, 0x2B))) g.FillEllipse(b, disc);
        using (var pen = new Pen(_hot || _drag ? Theme.AccentHot : Theme.Accent, 2f))
            g.DrawEllipse(pen, disc.X + 1, disc.Y + 1, disc.Width - 2, disc.Height - 2);
        int core = _drag ? 6 : 8;
        using (var b = new SolidBrush(_hot || _drag ? Theme.AccentHot : Theme.Accent))
            g.FillEllipse(b, tx - core / 2, cy - core / 2, core, core);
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
        Color fill = !Enabled ? Color.FromArgb(0x26, 0x26, 0x26)
                   : _on     ? Theme.Accent
                   : _hot    ? Color.FromArgb(0x33, 0x33, 0x33)
                             : Color.FromArgb(0x2A, 0x2A, 0x2A);
        Theme.FillRound(g, r, 6, fill, null);

        Color text = !Enabled ? Color.FromArgb(0x60, 0x60, 0x60)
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

        var r = new Rectangle(6, 2, Math.Max(1, Width - 12), Height - 4);
        if (_selected) Theme.FillRound(g, r, 6, Color.FromArgb(0x2F, 0x2F, 0x2F), null);
        else if (_hot) Theme.FillRound(g, r, 6, Color.FromArgb(0x26, 0x26, 0x26), null);

        if (_selected)
        {
            var bar = new Rectangle(r.X + 1, r.Y + (r.Height - 18) / 2, 3, 18);
            Theme.FillRound(g, bar, 2, Theme.Accent, null);
        }

        int x = r.X + 14;
        var icons = Theme.Icons;          // local, so the null check is what the compiler sees
        if (icons != null && Glyph.Length > 0)
        {
            TextRenderer.DrawText(g, Glyph, icons, new Rectangle(x, r.Y, 22, r.Height),
                _selected ? Theme.Text : Theme.TextDim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPadding);
            x += 30;
        }
        TextRenderer.DrawText(g, Label, _selected ? Theme.Strong : Theme.Base,
            new Rectangle(x, r.Y, r.Width - (x - r.X) - 6, r.Height),
            _selected ? Theme.Text : Theme.TextDim,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);

        if (Focused && !_selected)
        {
            using var pen = new Pen(Theme.TextDim) { DashStyle = DashStyle.Dot };
            using var path = Theme.Round(r, 6);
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
                fill = Enabled ? (_hot ? Theme.AccentHot : Theme.Accent) : Theme.Control;
                text = Enabled ? Theme.OnAccent : Theme.TextFaint;
                border = fill;
                break;
            case Kind.Subtle:
                fill = _hot ? Theme.Control : Color.Transparent;
                text = Enabled ? Theme.Text : Theme.TextFaint;
                border = _hot ? Theme.Border : Color.Transparent;
                break;
            default:
                fill = Enabled ? (_hot ? Theme.ControlHot : Theme.Control) : Color.FromArgb(0x2A, 0x2A, 0x2A);
                text = Enabled ? Theme.Text : Theme.TextFaint;
                border = Theme.Border;
                break;
        }

        var r = new Rectangle(0, 0, Width - 1, Height - 1);
        if (fill != Color.Transparent) Theme.FillRound(g, r, Radius, fill, border == Color.Transparent ? null : border);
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

/// <summary>Status pill for the action bar: coloured dot plus a line of text.</summary>
internal sealed class StatusPill : Control
{
    private bool _on;
    private string _text = "";

    public StatusPill()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer
               | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        Size = new Size(240, 28);
        BackColor = Theme.Rail;
        Font = Theme.Base;
    }

    public void Set(bool on, string text)
    {
        if (_on == on && _text == text) return;
        _on = on; _text = text;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var back = new SolidBrush(BackColor)) g.FillRectangle(back, ClientRectangle);

        int cy = Height / 2;
        using (var dot = new SolidBrush(_on ? Theme.Good : Theme.Bad))
            g.FillEllipse(dot, 2, cy - 4, 9, 9);
        if (_on)
        {
            using var halo = new SolidBrush(Color.FromArgb(60, Theme.Good));
            g.FillEllipse(halo, -1, cy - 7, 15, 15);
        }
        TextRenderer.DrawText(g, _text, Font, new Rectangle(18, 0, Width - 20, Height),
            _on ? Theme.Text : Theme.TextDim,
            TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPadding);
    }
}
