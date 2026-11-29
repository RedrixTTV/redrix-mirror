using Microsoft.Win32;
using System.Drawing;
using System.Windows.Forms;

namespace UCMIROR;

/// <summary>
/// Local settings window - every render parameter the engine reads, in one place.
/// Writes straight into mirror_config.json (the engine picks LIVE keys up immediately);
/// structural changes (monitor / mode / bit depth / window size) need a render restart.
/// App-level settings (autostart, remembered window state) go to app_settings.json.
///
/// Layout is deliberately MANUAL (explicit Location/Size inside a scrolling page), because
/// nested auto-sizing containers (FlowLayout -> GroupBox -> TableLayout) collapsed to height 0.
/// The shape is Creative Stage Arc's: a sidebar with the app badge, the pages and the mirroring
/// status at its foot; a page heading with a one-line description and the mirror's buttons; and
/// each page a stack of rounded cards.
///
/// The look is painted, not themed: see Theme.cs and Controls.cs. It follows the Windows
/// light/dark setting and accent colour. TrackBar and CheckBox are replaced by Slider and
/// ToggleSwitch because the stock controls cannot be made to match.
/// </summary>
public sealed class SettingsForm : Form
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValue = "UCMIROR";          // must match the installer's [Registry] value name

    // Layout metrics (Stage ARC: 248 px sidebar, 28/36 px page padding, 20 px card padding)
    private const int RailW = 248, PageMargin = 36, CardW = 720, CardPad = 20;
    private const int HeadH = 108;

    private readonly MirrorEngine _engine;
    private readonly string _appSettingsPath;
    private readonly AppSettings _app;
    private MirrorConfig _cfg;
    private bool _loading;

    private readonly Panel _rail;
    private readonly Panel _host;
    private readonly Panel _head;
    private readonly Panel _pagesHost;
    private readonly Label _title;
    private readonly Label _desc;
    private readonly List<NavItem> _navItems = new();
    private readonly List<Panel> _navPages = new();
    private readonly List<(string Title, string Desc)> _pageText = new();
    private readonly StatusPill _pill;
    private readonly FlatBtn _startStop;
    private readonly System.Windows.Forms.Timer _tick;

    // Page builder state
    private Panel _page = null!;
    private Card _card = null!;
    private int _py, _cy, _railY;

    // Controls other code has to reach
    private ComboBox _srcCombo = null!, _dstCombo = null!, _modeCombo = null!, _winCombo = null!;
    private ComboBox _audProcCombo = null!, _audOutCombo = null!;
    private List<AudioEndpointInfo> _audOutputs = new();
    private List<DisplayInfo> _displays = new();
    private List<WindowInfo> _windows = new();

    private const StringComparison OIC = StringComparison.OrdinalIgnoreCase;

    public SettingsForm(MirrorEngine engine, string appSettingsPath, AppSettings app)
    {
        _engine = engine; _appSettingsPath = appSettingsPath; _app = app;
        _cfg = MirrorConfig.Load(engine.ConfigPath);
        Theme.Init();   // also re-reads the Windows light/dark setting and accent, every time

        Text = $"{AppInfo.Name} — Settings";
        Icon = AppIcon.Load(small: false);
        BackColor = Theme.Window;
        ForeColor = Theme.Text;
        Font = Theme.Base;
        ClientSize = new Size(1080, 760);
        MinimumSize = new Size(980, 640);
        StartPosition = FormStartPosition.CenterScreen;
        DoubleBuffered = true;
        RestoreWindowState();

        // Never taller than the work area, or the bottom of a page ends up off-screen on a short display.
        var wa = Screen.PrimaryScreen?.WorkingArea;
        if (wa is { } a && Height > a.Height - 16) Height = a.Height - 16;

        _rail = new Panel { Dock = DockStyle.Left, Width = RailW, BackColor = Theme.Rail };
        _host = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Window };
        _head = new Panel { Dock = DockStyle.Top, Height = HeadH, BackColor = Theme.Window };
        _pagesHost = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Window };
        // Fill first, edge-docked second: WinForms docks in reverse order, so the fill takes what
        // the others leave.
        _host.Controls.Add(_pagesHost);
        _host.Controls.Add(_head);
        Controls.Add(_host);
        Controls.Add(_rail);

        // -- Page heading: title and one-line description on the left, the mirror's buttons
        //    on the right, lined up with the right edge of the cards below. --
        _title = new Label
        {
            Font = Theme.PageTitle, ForeColor = Theme.Text, BackColor = Theme.Window,
            AutoSize = false, Location = new Point(PageMargin, 24), Size = new Size(CardW, 40),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _desc = new Label
        {
            Font = Theme.Base, ForeColor = Theme.TextDim, BackColor = Theme.Window,
            AutoSize = false, Location = new Point(PageMargin, 66), Size = new Size(CardW, 22),
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
        };
        _head.Controls.Add(_title);
        _head.Controls.Add(_desc);

        _startStop = new FlatBtn { Text = "Start mirroring", Weight = FlatBtn.Kind.Accent, Width = 140, Height = 32 };
        _startStop.Click += (_, _) => { if (_engine.IsRunning) _engine.Stop(); else StartWithCheck(); UpdateStatus(); };
        var restart = new FlatBtn { Text = "Restart render", Width = 126, Height = 32 };
        restart.Click += (_, _) => { _engine.Stop(); StartWithCheck(); UpdateStatus(); };
        var close = new FlatBtn { Text = "Close", Weight = FlatBtn.Kind.Subtle, Width = 80, Height = 32 };
        close.Click += (_, _) => Close();
        _head.Controls.AddRange(new Control[] { _startStop, restart, close });
        foreach (var btn in new[] { _startStop, restart, close }) btn.BackColor = Theme.Window;

        int right = PageMargin + CardW;
        close.Location = new Point(right - close.Width, 28);
        restart.Location = new Point(close.Left - 8 - restart.Width, 28);
        _startStop.Location = new Point(restart.Left - 8 - _startStop.Width, 28);
        _title.Width = _startStop.Left - PageMargin - 16;

        // -- Sidebar: badge and name, the pages, and the status at the foot --
        _loading = true;
        BuildRailHeader();
        AddPage("Source & target", "", "What gets mirrored, where it goes, and how it is fitted.", BuildSourceTarget);
        AddPage("Image", "", "Tone mapping and picture adjustments. Changes show straight away.", BuildImage);
        AddPage("Sync & frames", "", "Frame rate, pacing, capture limits and threading.", BuildSync);
        AddPage("GPU", "", "Which graphics adapter does the work, and how it shares the GPU.", BuildGpu);
        AddPage("Crop", "", "The part of the source that layout mode crop_region shows.", BuildCrop);
        AddPage("Audio", "", "Send an application's audio to the capture card.", BuildAudio);
        AddPage("About", "", "Version, updates, startup and the log.", BuildAbout);
        _loading = false;

        _pill = new StatusPill { Width = RailW - 24, Height = 64 };
        _rail.Controls.Add(_pill);
        void PlacePill() => _pill.Location = new Point(12, Math.Max(_railY + 8, _rail.ClientSize.Height - _pill.Height - 8));
        _rail.Resize += (_, _) => PlacePill();
        PlacePill();

        // Reopen on the page that was open last, not always the first one.
        ShowPage(Math.Clamp(_app.UiPage, 0, Math.Max(0, _navPages.Count - 1)));

        // The engine runs on its own thread, so the UI polls it rather than being pushed to.
        _tick = new System.Windows.Forms.Timer { Interval = 1000 };
        _tick.Tick += (_, _) => UpdateStatus();
        _tick.Start();
        UpdateStatus();

        FormClosed += (_, _) => { SaveWindowState(); _tick.Dispose(); };
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        Theme.ApplyWindowChrome(this);        // title bar in the window's colours + rounded corners
        // Scroll bars can only be themed once the control has a window handle, which the
        // pages do not have while the constructor is still building them.
        foreach (var page in _navPages) Theme.ThemeScrollBars(page);
    }

    // ── Status ────────────────────────────────────────────────────────────
    private void UpdateStatus()
    {
        bool run = _engine.IsRunning;
        _startStop.Text = run ? "Stop mirroring" : "Start mirroring";

        string text;
        StatusKind kind;
        if (run)
        {
            double fps = _engine.CurrentFps;
            string mode = _cfg.ResolvePresentMode();
            string rate = fps >= 1 ? $"{fps:0} fps" : "idle";
            string sync = mode == "vsync30" ? "vsync 30" : "vsync 60";
            text = $"Mirroring · {rate} · {sync}";
            // Only when audio is actually forwarding: an empty status means it was never
            // asked for, and there is no reason to report the absence of something nobody
            // turned on.
            string audio = _engine.AudioStatus;
            if (audio.Length > 0) text += " · audio " + audio;
            // The dot tells the same story as the tray icon: green once frames are reaching
            // the target, orange while mirroring is on but nothing has been presented yet.
            kind = fps >= 1 ? StatusKind.Running : StatusKind.Starting;
        }
        else
        {
            text = string.IsNullOrEmpty(_engine.LastError) ? "Stopped" : "Stopped · " + _engine.LastError;
            kind = string.IsNullOrEmpty(_engine.LastError) ? StatusKind.Stopped : StatusKind.Error;
        }
        _pill.Set(kind, text);
    }

    // ── Navigation ────────────────────────────────────────────────────────
    private void BuildRailHeader()
    {
        // Stage ARC's brand block: a 36 px badge, the name, and a dim line under it.
        var mark = new BrandMark { Location = new Point(18, 20), BackColor = Theme.Rail };
        var brand = new Label
        {
            Text = AppInfo.Name, Font = Theme.Brand, ForeColor = Theme.Text, BackColor = Theme.Rail,
            AutoSize = false, Location = new Point(66, 18), Size = new Size(RailW - 74, 22),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        // The full name under the short one; the version sits beside the short one, where
        // there is room for it.
        var full = new Label
        {
            Text = AppInfo.FullName, Font = Theme.Small, ForeColor = Theme.TextFaint,
            BackColor = Theme.Rail, AutoSize = false, Location = new Point(66, 40), Size = new Size(RailW - 74, 18),
            TextAlign = ContentAlignment.MiddleLeft, AutoEllipsis = true,
        };
        int nameW = TextRenderer.MeasureText(AppInfo.Name, Theme.Brand, Size.Empty, TextFormatFlags.NoPadding).Width;
        var ver = new Label
        {
            Text = "v" + AppInfo.Version, Font = Theme.Small, ForeColor = Theme.TextFaint,
            BackColor = Theme.Rail, AutoSize = false, Location = new Point(66 + nameW + 8, 20),
            Size = new Size(Math.Max(10, RailW - 8 - (66 + nameW + 8)), 20), TextAlign = ContentAlignment.MiddleLeft,
        };
        brand.Width = nameW + 6;
        _rail.Controls.Add(mark);
        _rail.Controls.Add(brand);
        _rail.Controls.Add(ver);
        _rail.Controls.Add(full);
        _railY = 80;
    }

    private void AddPage(string title, string glyph, string description, Action build)
    {
        var page = new Panel
        {
            Dock = DockStyle.Fill, BackColor = Theme.Window, AutoScroll = true, Visible = false,
        };
        _pagesHost.Controls.Add(page);
        _navPages.Add(page);
        _pageText.Add((title, description));

        _page = page;
        _py = 4;
        build();
        // Room under the last card, so the page doesn't end hard against the window edge.
        page.Controls.Add(new Panel { Location = new Point(PageMargin, _py), Size = new Size(1, 24), BackColor = Theme.Window });

        var item = new NavItem
        {
            Glyph = glyph, Label = title,
            Location = new Point(8, _railY), Width = RailW - 16, Height = 38,
        };
        int index = _navItems.Count;
        item.Click += (_, _) => ShowPage(index);
        _rail.Controls.Add(item);
        _navItems.Add(item);
        _railY += 40;
    }

    private void ShowPage(int index)
    {
        _app.UiPage = index;
        for (int i = 0; i < _navItems.Count; i++)
        {
            _navItems[i].Selected = i == index;
            _navPages[i].Visible = i == index;
        }
        if (index >= 0 && index < _navPages.Count)
        {
            _title.Text = _pageText[index].Title;
            _desc.Text = _pageText[index].Desc;
            _navPages[index].BringToFront();
            Theme.ThemeScrollBars(_navPages[index]);
        }
    }

    /// <summary>
    /// Put the window back where it was, if that is still a sensible place: a saved position is
    /// ignored when no connected screen contains it any more, which is what happens after
    /// unplugging the monitor it was last opened on.
    /// </summary>
    private void RestoreWindowState()
    {
        if (_app.UiWidth >= MinimumSize.Width && _app.UiHeight >= MinimumSize.Height)
            Size = new Size(_app.UiWidth, _app.UiHeight);
        if (_app.UiX == -1 && _app.UiY == -1) return;

        var where = new Rectangle(_app.UiX, _app.UiY, Width, Height);
        foreach (var screen in Screen.AllScreens)
        {
            if (!screen.WorkingArea.IntersectsWith(where)) continue;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(_app.UiX, _app.UiY);
            return;
        }
    }

    /// <summary>Remember size, position and page. Only the restored (not maximised) bounds are
    /// worth keeping, or reopening would hand back a window the size of the whole screen.</summary>
    private void SaveWindowState()
    {
        try
        {
            var b = WindowState == FormWindowState.Normal ? Bounds : RestoreBounds;
            _app.UiX = b.X; _app.UiY = b.Y;
            _app.UiWidth = b.Width; _app.UiHeight = b.Height;
            _app.Save(_appSettingsPath);
        }
        catch { }
    }

    // ── Card / row builders ───────────────────────────────────────────────
    // Each card is a list of setting rows in the Stage ARC arrangement: name and a short hint
    // on the left, the control at the right edge, a hairline between rows. A Note() straight
    // after a row becomes that row's hint; anywhere else it is a block of text of its own.
    // Only position and look live here - every setter, event and save is what it was.

    private const int RowPad = 12, RowMinInner = 32, CtlColW = 260, ColGap = 24;

    private sealed class RowState
    {
        public int Top;
        public Label? Label;
        public int CtlW;
        public readonly List<Control> Ctls = new();
        public readonly List<Label> Hints = new();
    }

    private RowState? _row;       // the row a Note() would join
    private int _rowEnd = -1;     // _cy right after that row - anything else moving _cy closes it
    private int _textTop = -1, _textBottom, _textEnd = -1;  // the same for a block of text
    private int _items;           // rows and text blocks in the current card, for the hairlines

    private Card NewCard(string heading, string sub = "")
    {
        var c = new Card
        {
            Heading = heading, Sub = sub,
            Location = new Point(PageMargin, _py), Width = CardW, Height = 80,
        };
        _page.Controls.Add(c);
        _card = c;
        _cy = c.ContentTop - 8;
        _row = null; _rowEnd = -1; _textEnd = -1; _items = 0;
        return c;
    }

    private void EndCard()
    {
        _card.Height = _cy + 8;
        _py += _card.Height + 12;
        _row = null; _rowEnd = -1; _textEnd = -1;
    }

    /// <summary>Hairline above the next item, unless it is the card's first.</summary>
    private void NextItem()
    {
        if (_items > 0) _card.Dividers.Add(_cy);
        _items++;
        _row = null; _rowEnd = -1; _textEnd = -1;
    }

    private RowState BeginRow(string? label, int ctlW)
    {
        NextItem();
        var r = new RowState { Top = _cy, CtlW = ctlW };
        if (!string.IsNullOrEmpty(label))
        {
            r.Label = new Label
            {
                Text = label, Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Card,
                AutoSize = false, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft,
            };
            _card.Controls.Add(r.Label);
        }
        _row = r;
        return r;
    }

    /// <summary>Put a control in the row. x is measured back from the card's right padding.</summary>
    private T Place<T>(RowState r, T c, int rightInset = 0) where T : Control
    {
        c.Left = CardW - CardPad - rightInset - c.Width;
        r.Ctls.Add(c);
        _card.Controls.Add(c);
        return c;
    }

    private int LeftWidth(RowState r) => CardW - CardPad * 2 - (r.CtlW > 0 ? r.CtlW + ColGap : 0);

    private static int TextHeight(string text, Font f, int width)
        => TextRenderer.MeasureText(text, f, new Size(width, 2000),
               TextFormatFlags.WordBreak | TextFormatFlags.TextBoxControl).Height;

    /// <summary>Centre the row's two columns on each other and move _cy below it.</summary>
    private void LayoutRow(RowState r)
    {
        int lw = LeftWidth(r);
        int leftH = r.Label != null ? 20 : 0;
        foreach (var h in r.Hints) leftH += (leftH > 0 ? 2 : 0) + h.Height;
        int ctlH = 0;
        foreach (var c in r.Ctls) ctlH = Math.Max(ctlH, c.Height);
        int inner = Math.Max(RowMinInner, Math.Max(leftH, ctlH));

        int y = r.Top + RowPad + (inner - leftH) / 2;
        if (r.Label != null) { r.Label.SetBounds(CardPad, y, lw, 20); y += 22; }
        foreach (var h in r.Hints) { h.Left = CardPad; h.Top = y; h.Width = lw; y += h.Height + 2; }
        foreach (var c in r.Ctls) c.Top = r.Top + RowPad + (inner - c.Height) / 2;

        _cy = r.Top + inner + RowPad * 2;
        _rowEnd = _cy;
    }

    private Label SmallText(string text, Color color, int width)
    {
        var l = new Label
        {
            Text = text, Font = Theme.Small, ForeColor = color, BackColor = Theme.Card,
            AutoSize = false, Size = new Size(width, TextHeight(text, Theme.Small, width)),
            TextAlign = ContentAlignment.TopLeft, UseMnemonic = false,
        };
        _card.Controls.Add(l);
        return l;
    }

    /// <summary>A short hint: under the row it follows, or as a line of text on its own.</summary>
    private Label? Note(string text) => AddText(text, Theme.TextFaint);

    private Label Warn(string text) => AddText(text, Theme.Warn)!;

    private Label? AddText(string text, Color color)
    {
        if (string.IsNullOrEmpty(text)) return null;
        if (_row != null && _cy == _rowEnd)
        {
            var h = SmallText(text, color, LeftWidth(_row));
            _row.Hints.Add(h);
            LayoutRow(_row);
            return h;
        }
        int w = CardW - CardPad * 2;
        if (_cy != _textEnd)
        {
            NextItem();
            _textTop = _cy;
            _textBottom = _cy + RowPad;
        }
        var l = SmallText(text, color, w);
        l.Location = new Point(CardPad, _textBottom + (_textBottom > _textTop + RowPad ? 2 : 0));
        _textBottom = l.Bottom;
        _cy = _textBottom + RowPad;
        _textEnd = _cy;
        return l;
    }

    private ComboBox ComboRow(string label, string[] items, string current, Action<string> set)
    {
        var r = BeginRow(label, CtlColW);
        var c = new RoundedCombo
        {
            DropDownStyle = ComboBoxStyle.DropDownList, Width = CtlColW,
        };
        Theme.StyleCombo(c);
        c.DropDownWidth = 360;
        c.Items.AddRange(items);
        c.SelectedItem = items.FirstOrDefault(i => string.Equals(i, current, OIC)) ?? (items.Length > 0 ? items[0] : null);
        c.SelectedIndexChanged += (_, _) => { if (!_loading && c.SelectedItem is string s) { set(s); SaveCfg(); } };
        Place(r, c);
        LayoutRow(r);
        return c;
    }

    /// <summary>Bare combo (no setter) for the monitor/window pickers, which persist identities.</summary>
    private ComboBox PickerRow(string label, string[] items, int selected, Action onRefresh)
    {
        var r = BeginRow(label, CtlColW);
        var c = new RoundedCombo
        {
            DropDownStyle = ComboBoxStyle.DropDownList, Width = CtlColW,
        };
        Theme.StyleCombo(c);
        c.DropDownWidth = 420;
        c.Items.AddRange(items);
        if (selected >= 0 && selected < items.Length) c.SelectedIndex = selected;
        Place(r, c);
        AddRefresh(c, onRefresh);
        return c;
    }

    /// <summary>
    /// A combo that can also be typed into. Used where the list is a convenience rather than
    /// the whole set of valid answers - a process that is not running yet has no entry, but
    /// its name is still the right thing to save.
    /// </summary>
    private ComboBox EditableComboRow(string label, string[] items, string current,
                                      Action<string> set, Action onRefresh)
    {
        var r = BeginRow(label, CtlColW);
        var c = new RoundedCombo
        {
            DropDownStyle = ComboBoxStyle.DropDown, Width = CtlColW,
            Text = current,
        };
        Theme.StyleCombo(c);
        c.DropDownWidth = 360;
        c.Items.AddRange(items);
        // Both events, because typing and picking are different gestures on this control and
        // either one is the user saying what they want.
        c.TextChanged += (_, _) => { if (!_loading) { set(c.Text.Trim()); SaveCfg(); } };
        c.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading && c.SelectedItem is string s) { set(s.Trim()); SaveCfg(); }
        };
        Place(r, c);
        AddRefresh(c, onRefresh);
        return c;
    }

    /// <summary>A rescan button beside a list. The list gives up the room for it, so the row
    /// keeps its right edge.</summary>
    private void AddRefresh(Control after, Action onRefresh)
    {
        after.Width -= 40;
        var b = new FlatBtn
        {
            Text = "↻", Weight = FlatBtn.Kind.Standard,
            Location = new Point(after.Right + 8, after.Top), Width = 32, Height = Math.Max(28, after.Height),
        };
        b.Click += (_, _) => onRefresh();
        _card.Controls.Add(b);
        if (_row != null && _row.Ctls.Contains(after)) { _row.Ctls.Add(b); LayoutRow(_row); }
    }

    /// <summary>Where a toggle's new value is persisted.</summary>
    private enum Persist { Config, App, Nothing }

    /// <summary>Name on the left, switch at the right edge - the Windows 11 arrangement.</summary>
    private ToggleSwitch ToggleRow(string label, bool value, Action<bool> set, Persist persist = Persist.Config)
    {
        var t = new ToggleSwitch();
        var r = BeginRow(label, t.Width);
        t.SetQuiet(value);
        t.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            set(t.Checked);
            if (persist == Persist.App) SaveApp();
            else if (persist == Persist.Config) SaveCfg();
        };
        Place(r, t);
        LayoutRow(r);
        return t;
    }

    private void SliderRow(string label, float min, float max, float value, string fmt, Action<float> set)
    {
        var r = BeginRow(label, CtlColW);
        const int ValW = 52;
        var v = new Label
        {
            Text = value.ToString(fmt), Font = Theme.Base, ForeColor = Theme.TextDim, BackColor = Theme.Card,
            AutoSize = false, Size = new Size(ValW, 20), TextAlign = ContentAlignment.MiddleRight,
        };
        var s = new Slider
        {
            Minimum = min, Maximum = max, Width = CtlColW - ValW - 8, Height = 26,
        };
        s.SetQuiet(value);
        s.ValueChanged += (_, _) =>
        {
            v.Text = s.Value.ToString(fmt);
            if (!_loading) { set(s.Value); SaveCfg(); }
        };
        Place(r, s, ValW + 8);
        Place(r, v);
        LayoutRow(r);
    }

    private NumericUpDown NumRow(string label, decimal min, decimal max, decimal value, decimal step, int dec, Action<decimal> set, bool app = false)
    {
        var r = BeginRow(label, 120);
        var n = new NumericUpDown
        {
            Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max),
            Increment = step, DecimalPlaces = dec,
        };
        Theme.StyleNumeric(n);
        n.ValueChanged += (_, _) => { if (!_loading) { set(n.Value); if (app) SaveApp(); else SaveCfg(); } };
        Place(r, new RoundBox(n) { Width = 120 });
        LayoutRow(r);
        return n;
    }

    private void TextRow(string label, string value, Action<string> set)
    {
        var r = BeginRow(label, 220);
        var t = new TextBox { Text = value };
        Theme.StyleTextBox(t);
        t.TextChanged += (_, _) => { if (!_loading) { set(t.Text.Trim()); SaveApp(); } };
        Place(r, new RoundBox(t) { Width = 220 });
        LayoutRow(r);
    }

    /// <summary>An action row: the button at the right edge, the hint that follows on the left.</summary>
    private FlatBtn CardButton(string text, Action onClick, FlatBtn.Kind kind = FlatBtn.Kind.Standard, int width = 170)
    {
        var b = new FlatBtn { Text = text, Weight = kind, Width = width, Height = 32 };
        var r = BeginRow(null, width);
        b.Click += (_, _) => onClick();
        Place(r, b);
        LayoutRow(r);
        return b;
    }

    // ── Pages ─────────────────────────────────────────────────────────────
    private void BuildSourceTarget()
    {
        NewCard("Capture source", "What gets mirrored. Changing these needs a render restart.");
        _modeCombo = ComboRow("Source mode", new[] { "monitor", "window" }, _cfg.ResolveCaptureMode(),
                              s => _cfg.CaptureMode = s);
        Note("monitor mirrors a whole display. window mirrors one app, so alt-tab stays private.");

        _displays = MirrorEngine.EnumerateDisplays();
        int srcSel = FindByIdentity(_cfg.SourceKey, _cfg.SourceLabel, _cfg.SourceDisplay);
        _srcCombo = PickerRow("Source monitor", DisplayNames(), srcSel, RefreshDisplays);
        _srcCombo.SelectedIndexChanged += (_, _) => { if (!_loading) StoreSelection(_srcCombo, src: true); };
        if (srcSel < 0 && HasIdentity(_cfg.SourceKey, _cfg.SourceLabel))
            Warn($"Saved source \"{LabelOf(_cfg.SourceKey, _cfg.SourceLabel)}\" is not connected right now.");

        _windows = WindowEnum.List();
        int winSel = FindWindowIndex();
        _winCombo = PickerRow("Window", _windows.Select(w => w.DisplayName).ToArray(), winSel, RefreshWindows);
        _winCombo.SelectedIndexChanged += (_, _) => { if (!_loading) StoreWindow(); };
        if (winSel < 0 && HasWindowIdentity())
            Warn($"Saved window \"{WindowLabel()}\" is not open right now (the selection is kept).");
        EndCard();

        NewCard("Output", "Where the mirror is drawn, and how the source is fitted into it.");
        int dstSel = FindByIdentity(_cfg.TargetKey, _cfg.TargetLabel, _cfg.TargetDisplay);
        _dstCombo = PickerRow("Target monitor", DisplayNames(), dstSel, RefreshDisplays);
        _dstCombo.SelectedIndexChanged += (_, _) => { if (!_loading) StoreSelection(_dstCombo, src: false); };
        if (dstSel < 0 && HasIdentity(_cfg.TargetKey, _cfg.TargetLabel))
            Warn($"Saved target \"{LabelOf(_cfg.TargetKey, _cfg.TargetLabel)}\" is not connected right now.");

        ComboRow("Layout mode", new[] { "fit", "stretch", "top_strip", "crop_region" }, _cfg.LayoutMode,
                 s => _cfg.LayoutMode = s);
        Note("fit keeps the aspect, stretch fills, top_strip pins to the top, crop_region uses Crop.");
        Note(LayoutRelevanceNote());
        ToggleRow("Keep the mouse off the target display", _cfg.ResolveCursorBlock(), v =>
        {
            _cfg.CursorBlock = v;
            // Older versions read output_mode instead; keep it saying the same thing.
            _cfg.OutputMode = v ? "fullscreen_block" : "borderless";
        });
        Note("Pushes the mouse back if it strays onto the mirror display. Live.");
        ComboRow("Bit depth", new[] { "8", "10" }, _cfg.OutputBitDepth >= 10 ? "10" : "8",
                 s => _cfg.OutputBitDepth = int.TryParse(s, out var v) ? v : 8);
        Note("8 for a capture card. 10 only helps on a true 10-bit display.");
        var rs = _cfg.ResolveRenderSize();
        NumRow("Render width", 640, 7680, rs.W, 16, 0, v => _cfg.OutputWidth = (int)v);
        NumRow("Render height", 480, 4320, rs.H, 16, 0, v => _cfg.OutputHeight = (int)v);
        Note("1920x1080 suits most capture cards. Applies on Restart render.");
        EndCard();
    }

    private void BuildImage()
    {
        NewCard("Tone mapping", "HDR sources only. SDR passes through untouched.");
        ToggleRow("Tone mapping enabled", _cfg.TonemapEnabled, v => _cfg.TonemapEnabled = v);
        ComboRow("Operator", new[] { "bt2390", "reinhard", "hable", "aces" }, _cfg.Operator, s => _cfg.Operator = s);
        Note("bt2390 keeps the most highlight detail.");
        ComboRow("Applied to", new[] { "luminance", "channel" }, _cfg.ResolveToneMode(),
                 s => _cfg.TonemapMode = s);
        Note("luminance keeps hues true. channel can push bright reds to orange.");
        SliderRow("Highlight desaturation", 0f, 1f, _cfg.ResolveHighlightDesat(), "0.00",
                  v => _cfg.HighlightDesat = v);
        Note("Calms over-bright highlights. 0 keeps full saturation.");
        SliderRow("Paper white (nits)", 80f, 400f, _cfg.TargetPaperwhite, "0", v => _cfg.TargetPaperwhite = v);
        SliderRow("Source peak (nits)", 200f, 4000f, _cfg.SourcePeakNits, "0", v => _cfg.SourcePeakNits = v);
        Note("Paper white and source peak only affect HDR sources.");
        EndCard();

        NewCard("Grading", "Applies to any source, live.");
        SliderRow("Exposure (stops)", -3f, 3f, _cfg.Exposure, "0.00", v => _cfg.Exposure = v);
        SliderRow("Saturation", 0f, 2f, _cfg.Saturation, "0.00", v => _cfg.Saturation = v);
        SliderRow("Contrast", 0f, 2f, _cfg.Contrast, "0.00", v => _cfg.Contrast = v);
        SliderRow("Gamma", 0.3f, 3f, _cfg.Gamma, "0.00", v => _cfg.Gamma = v);
        EndCard();

        NewCard("Output quality", "");
        ToggleRow("Dither the output", _cfg.Dither, v => _cfg.Dither = v);
        Note("Smooths banding in gradients at no cost.");
        EndCard();

        NewCard("While mirroring");
        NumRow("Vertical offset (px)", -2160, 2160, _cfg.ContentOffsetY, 2, 0, v => _cfg.ContentOffsetY = (int)v);
        ToggleRow("Show mouse cursor", _cfg.ShowCursor, v => _cfg.ShowCursor = v);
        ToggleRow("Prevent sleep and display power-off", _cfg.KeepAwake, v => _cfg.KeepAwake = v);
        Note("Stops the capture display sleeping mid-stream.");
        EndCard();
    }

    private void BuildSync()
    {
        NewCard("Present mode", "The rate the mirror is held to. Live - no restart needed.");
        ComboRow("Present mode", new[] { "vsync60", "vsync30" }, _cfg.ResolvePresentMode(),
                 s => { _cfg.PresentMode = s; _cfg.Vsync = true; });
        int hz = TargetRefreshHz();
        Note("Frames above the rate are dropped before they cost any GPU work.");
        Note(hz > 0
            ? $"The display reports {hz} Hz; the rate above is used instead."
            : "The rate above is used, not the display's refresh rate.");
        Note("vsync30 halves the work and is usually enough for a mirror.");
        EndCard();

        NewCard("While mirroring", "What the render loop does between frames.");
        ToggleRow("Skip frames that did not change", _cfg.IdleSkip, v => _cfg.IdleSkip = v);
        Note("A still desktop then costs almost no GPU. Turn off if a device dislikes it.");
        ComboRow("Render thread priority", new[] { "above", "normal", "below", "highest" },
                 (_cfg.RenderPriority ?? "above").Trim().ToLowerInvariant(), s => _cfg.RenderPriority = s);
        Note("Raise to highest if frame times are uneven while the GPU is idle.");
        EndCard();

        NewCard("Capture limit",
                "Window capture on Windows 11 24H2 or later. Live.");
        ToggleRow("Tight capture limit", _cfg.CaptureLimitTight, v => _cfg.CaptureLimitTight = v);
        Note("Off: Windows delivers up to twice the output rate.");
        Note("On: holds it just above the rate, about a third fewer copies at 200+ fps. Falls back at once if frames run short.");
        EndCard();

        NewCard("Threading", "Needs a render restart.");
        ToggleRow("Run capture on its own thread", _cfg.MultiThreaded,
                  v => _cfg.MultiThreaded = v);
        Note("Overlaps capture with the vsync wait. Slightly more CPU, steadier pacing.");
        EndCard();

        NewCard("CPU affinity", "Which cores this process may run on. Needs a render restart.");
        CpuGrid();
        Note($"None ticked = all {Environment.ProcessorCount} CPUs, which is right for most setups.");
        Note("If anything odd happens elsewhere, untick CPU 0 first.");
        EndCard();
    }

    private void BuildGpu()
    {
        var adapters = GpuInfo.Adapters();
        string active = _engine.RenderAdapter;

        NewCard("Graphics adapters", "What this PC has, and what is drawing the mirrored picture.");
        if (adapters.Count == 0)
        Note("No graphics adapter found.");
        foreach (var a in adapters)
            Note($"{a.Index}:  {a.Label}"
               + (active.Length > 0 && string.Equals(active, a.Name, OIC) ? "   <-- rendering the output" : ""));
        if (active.Length == 0)
        Note("Start mirroring to see which adapter renders.");
        else if (adapters.Exists(a => a.IsSoftware && string.Equals(active, a.Name, OIC)))
        {
        Note("A SOFTWARE renderer is drawing the output. Install or repair the graphics driver.");
        }
        EndCard();

        NewCard("GPU priority", "How this app's GPU work is ranked against everything else's.");
        NumRow("GPU priority", -7, 7, _cfg.GpuPriority, 1, 0, v => _cfg.GpuPriority = (int)v);
        Note("-7 to 7. Lower lets the game go first. -7 (default) gives way to everything.");
        EndCard();

        NewCard("Capture format", "What the desktop is duplicated into. Needs a render restart.");
        ComboRow("Capture format", new[] { "auto", "fp16", "rgba8" }, _cfg.ResolveCaptureFormat(),
                 v => _cfg.CaptureFormat = v);
        Note("auto: 8-bit for SDR, FP16 for HDR. Monitor source only.");
        EndCard();

        NewCard("Which GPU renders the output",
                "Window source only. Needs a render restart.");
        var choices = new List<string> { "auto", "high_performance" };
        foreach (var a in adapters) if (!a.IsSoftware) choices.Add(a.Index.ToString());
        ComboRow("Render GPU", choices.ToArray(), _cfg.ResolveRenderGpu(), v => _cfg.RenderGpu = v);
        Note("auto uses the GPU driving the target display. Window source only.");
        EndCard();

        NewCard("Graphics performance preference",
                "Windows' per-app GPU hint. Off unless you ask for it.");
        int pref = GpuInfo.ReadGpuPreference();
        Note(pref switch
        {
            2 => "Windows setting: high performance.",
            1 => "Windows setting: power saving.",
            _ => "Windows setting: not set (Windows decides).",
        });
        ToggleRow("Ask Windows for the high-performance GPU", _cfg.HighPerfGpu,
                  v => _cfg.HighPerfGpu = v);
        Note("Needs Render GPU set to high_performance. Applies from the next launch.");
        EndCard();
    }

    private void BuildCrop()
    {
        NewCard("Crop region", "Used by layout mode crop_region. Values are fractions of the source.");
        SliderRow("X", 0f, 1f, _cfg.CropX, "0.00", v => _cfg.CropX = v);
        SliderRow("Y", 0f, 1f, _cfg.CropY, "0.00", v => _cfg.CropY = v);
        SliderRow("Width", 0.05f, 1f, _cfg.CropW, "0.00", v => _cfg.CropW = v);
        SliderRow("Height", 0.05f, 1f, _cfg.CropH, "0.00", v => _cfg.CropH = v);
        Note("Live: adjust while mirroring and watch the capture card.");
        EndCard();
    }

    private void BuildAudio()
    {
        NewCard("Audio forwarding",
                "Send an app's audio to the capture card too.");

        ToggleRow("Forward audio to the capture card", _cfg.AudioEnabled,
                  v => { _cfg.AudioEnabled = v; });
        Note("Sends the app's own audio, untouched by your DAC. Your speakers keep playing as normal.");

        ComboRow("Audio source", new[] { "process", "device" }, _cfg.ResolveAudioSource(),
                 s => _cfg.AudioSource = s);
        Note("process = one app only. device = everything on your default output.");

        _audProcCombo = EditableComboRow("Application", AudioBridge.ListProcesses().ToArray(),
                                         _cfg.AudioProcess, s => _cfg.AudioProcess = s,
                                         RefreshAudioProcesses);
        Note("Exe name without .exe, or a process ID. You can type one that isn't running yet.");

        ToggleRow("Include the application's child processes", _cfg.AudioIncludeTree,
                  v => _cfg.AudioIncludeTree = v);
        Note("Leave on: many games play audio from a child process.");

        _audOutputs = AudioBridge.ListOutputs();
        _audOutCombo = ComboRow("Play to", AudioOutputNames(), AudioOutputCurrent(),
                                s => _cfg.AudioOutput = s == DefaultOutputLabel ? "" : s);
        AddRefresh(_audOutCombo, RefreshAudioOutputs);
        Note("The capture card's HDMI playback device, not your speakers.");
        if (_cfg.AudioOutput.Length > 0
            && !_audOutputs.Any(d => d.Name.Contains(_cfg.AudioOutput, OIC) || d.Id == _cfg.AudioOutput))
            Warn($"Saved audio output \"{_cfg.AudioOutput}\" is not connected right now.");
        EndCard();

        NewCard("Quality and timing", "Only change these if something sounds wrong.");
        NumRow("Buffer (ms)", 20, 500, _cfg.AudioLatencyMs, 10, 0,
               v => _cfg.AudioLatencyMs = (int)v);
        Note("Raise if you hear clicks, lower if audio lags. 80 ms suits most.");

        ComboRow("Sample format", new[] { "32", "16" }, _cfg.AudioBits.ToString(),
                 s => _cfg.AudioBits = s == "16" ? 16 : 32);
        Note("32-bit float avoids conversion. Use 16 only if the output refuses float.");

        CardButton("Apply audio settings", () =>
        {
            SaveCfg();
            _engine.RestartAudio();
            UpdateStatus();
        }, FlatBtn.Kind.Accent, 180);
        Note("Reconnects audio without restarting the picture.");
        EndCard();
    }

    private const string DefaultOutputLabel = "(default playback device)";

    private string[] AudioOutputNames()
        => new[] { DefaultOutputLabel }.Concat(_audOutputs.Select(d => d.Name)).ToArray();

    private string AudioOutputCurrent()
    {
        if (_cfg.AudioOutput.Length == 0) return DefaultOutputLabel;
        var hit = _audOutputs.FirstOrDefault(
            d => d.Name.Contains(_cfg.AudioOutput, OIC) || d.Id == _cfg.AudioOutput);
        return hit?.Name ?? DefaultOutputLabel;
    }

    private void RefreshAudioProcesses()
    {
        string keep = _audProcCombo.Text;
        _loading = true;
        try
        {
            _audProcCombo.Items.Clear();
            _audProcCombo.Items.AddRange(AudioBridge.ListProcesses().ToArray());
            _audProcCombo.Text = keep;   // a typed name survives a refresh
        }
        finally { _loading = false; }
    }

    private void RefreshAudioOutputs()
    {
        string keep = AudioOutputCurrent();
        _audOutputs = AudioBridge.ListOutputs();
        _loading = true;
        try
        {
            _audOutCombo.Items.Clear();
            _audOutCombo.Items.AddRange(AudioOutputNames());
            _audOutCombo.SelectedItem = AudioOutputNames().FirstOrDefault(n => string.Equals(n, keep, OIC))
                                        ?? DefaultOutputLabel;
        }
        finally { _loading = false; }
    }

    private void BuildAbout()
    {
        NewCard(AppInfo.Name, "Mirror a display or window to a capture card.");
        Note($"Version {AppInfo.Version}");
        Note(AppInfo.Copyright);
        Note($"Based on {AppInfo.UpstreamName} by {AppInfo.UpstreamAuthor}, MIT licensed.");
        _cy += 6;
        CardButton("Check for updates", CheckForUpdatesClicked, FlatBtn.Kind.Standard, 170);
        Note("Checks GitHub for a newer release. Never installs on its own.");
        var repo = new LinkLabel
        {
            Text = AppInfo.RepoUrl.Replace("https://", ""),
            Location = new Point(CardPad, _cy), AutoSize = true,
            BackColor = Theme.Card, LinkColor = Theme.Accent, ActiveLinkColor = Theme.AccentHot,
            VisitedLinkColor = Theme.Accent, Font = Theme.Small,
        };
        repo.LinkClicked += (_, _) => OpenUrl(AppInfo.RepoUrl);
        _card.Controls.Add(repo);
        _cy += 22;
        var upstream = new LinkLabel
        {
            Text = "Original project: " + AppInfo.UpstreamUrl.Replace("https://", ""),
            Location = new Point(CardPad, _cy), AutoSize = true,
            BackColor = Theme.Card, LinkColor = Theme.Accent, ActiveLinkColor = Theme.AccentHot,
            VisitedLinkColor = Theme.Accent, Font = Theme.Small,
        };
        upstream.LinkClicked += (_, _) => OpenUrl(AppInfo.UpstreamUrl);
        _card.Controls.Add(upstream);
        _cy += 26;
        EndCard();

        // Restored here in v1.8.0. These two toggles lived on the "Remote & startup" page,
        // which was deleted with the HTTP agent in v1.5.5 - and they went with it, leaving the
        // app able to start at sign-in with no way to see or change that from inside it.
        NewCard("Startup", "");
        ToggleRow("Start UCMIROR when I sign in", IsLoginAutostart(),
                  SetLoginAutostart, Persist.Nothing);
        Note("Opens quietly in the tray when you sign in.");
        ToggleRow("Start mirroring automatically when the app launches", _app.AutostartMirror,
                  v => _app.AutostartMirror = v, Persist.App);
        Note("Off: waits in the tray until you start it.");
        EndCard();

        NewCard("Diagnostics");
        CardButton("Open the log", OpenLog, FlatBtn.Kind.Standard, 140);
        Note("Every session, mode change and recovery.");
        Note(_engine.LogPath);
        EndCard();
    }

    // ── Start / update ────────────────────────────────────────────────────
    /// <summary>Start with a pre-flight check - a clear message beats silently mirroring the
    /// wrong screen when the configured source or target is missing.</summary>
    private void StartWithCheck()
    {
        var err = _engine.Preflight();
        if (err != null)
        {
            MessageBox.Show(this, err + ".", AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _engine.Start();
    }

    private async void CheckForUpdatesClicked()
    {
        var r = await UpdateCheck.CheckAsync();
        if (r is null)
        {
            MessageBox.Show(this, "Update check failed (are you offline?).", AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        else if (r.UpdateAvailable)
        {
            if (MessageBox.Show(this,
                    $"Version {r.LatestVersion} is available (you have v{AppInfo.Version}).\n\nOpen the download page?",
                    AppInfo.Name + " — Update", MessageBoxButtons.YesNo, MessageBoxIcon.Information) == DialogResult.Yes)
                OpenUrl(r.Url);
        }
        else
        {
            MessageBox.Show(this, $"You have the latest version, v{AppInfo.Version}.", AppInfo.Name,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    /// <summary>Open the render log in Notepad, same as the tray menu - shell-executing a
    /// .log file would prompt for an application on a PC with no handler for it.</summary>
    private void OpenLog()
    {
        try
        {
            if (!File.Exists(_engine.LogPath)) File.WriteAllText(_engine.LogPath, "");
            System.Diagnostics.Process.Start(
                new System.Diagnostics.ProcessStartInfo("notepad.exe", $"\"{_engine.LogPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { _engine.Log("Failed to open log: " + ex.Message); }
    }

    private static void OpenUrl(string url)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { }
    }

    // ── Persistence ───────────────────────────────────────────────────────
    private void SaveCfg() { if (_loading) return; try { _cfg.Save(_engine.ConfigPath); } catch { } }
    private void SaveApp() { if (_loading) return; _app.Save(_appSettingsPath); }

    // ── Displays ──────────────────────────────────────────────────────────
    private string[] DisplayNames() =>
        _displays.Select(d => $"{d.Index}: {d.DisplayName}  {d.Resolution}{(d.RefreshHz > 0 ? $"@{d.RefreshHz}Hz" : "")}{(d.Hdr ? " HDR" : "")}  [{d.Adapter}]").ToArray();

    /// <summary>Refresh rate of the currently selected target monitor (0 = unknown).</summary>
    /// <summary>
    /// A tick box per logical CPU, eight to a row, writing the selection back as the
    /// comma-separated list cpu_affinity already understands. None ticked means "off".
    /// </summary>
    private List<CpuBox> CpuGrid()
    {
        var chosen = new HashSet<int>();
        foreach (var part in (_cfg.CpuAffinity ?? "").Split(new[] { ',', ' ', ';' },
                                                            StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(part, out int c)) chosen.Add(c);

        var boxes = new List<CpuBox>();
        int n = Environment.ProcessorCount;
        const int PerRow = 8, BoxW = 36, BoxH = 32;

        for (int i = 0; i < n; i++)
        {
            var box = new CpuBox
            {
                Cpu = i,
                Location = new Point(CardPad + (i % PerRow) * BoxW, _cy + (i / PerRow) * BoxH),
            };
            box.SetQuiet(chosen.Contains(i));
            box.Click += (_, _) =>
            {
                if (_loading) return;
                var on = new List<int>();
                foreach (var b in boxes) if (b.On) on.Add(b.Cpu);
                _cfg.CpuAffinity = on.Count == 0 ? "off" : string.Join(",", on);
                SaveCfg();
            };
            _card.Controls.Add(box);
            boxes.Add(box);
        }

        _cy += ((n + PerRow - 1) / PerRow) * BoxH + 8;
        return boxes;
    }

    /// <summary>
    /// Whether the layout mode can change anything at all on the current pair of displays.
    ///
    /// Both output modes cover the target display exactly, so the layout mode is not about the
    /// window - it is about what happens when the SOURCE and the TARGET are different shapes.
    /// When they are the same shape, which is the usual case, fit and stretch produce the
    /// identical picture and the setting is decoration. Saying so beats letting someone change
    /// it repeatedly, see no difference, and conclude something is broken.
    /// </summary>
    private string LayoutRelevanceNote()
    {
        int si = FindByIdentity(_cfg.SourceKey, _cfg.SourceLabel, _cfg.SourceDisplay);
        int ti = FindByIdentity(_cfg.TargetKey, _cfg.TargetLabel, _cfg.TargetDisplay);
        if (si < 0 || ti < 0 || si >= _displays.Count || ti >= _displays.Count)
            return "Pick a source and a target first.";
        if (_cfg.ResolveCaptureMode() == "window")
            return "Window sources change shape, so this matters.";

        var s = _displays[si];
        var t = _displays[ti];
        double sa = AspectOf(s), ta = AspectOf(t);
        if (sa <= 0 || ta <= 0) return "";
        if (Math.Abs(sa - ta) / ta < 0.01)
            return $"Source and target are both {Ratio(sa)}, so only crop_region changes anything.";
        return $"Source is {Ratio(sa)}, target is {Ratio(ta)}.";
    }

    private static double AspectOf(DisplayInfo d)
    {
        int w = d.Right - d.Left, h = d.Bottom - d.Top;
        return h > 0 ? (double)w / h : 0;
    }

    /// <summary>"16:9" for the shapes people recognise, else "1.85:1".</summary>
    private static string Ratio(double a)
    {
        foreach (var (w, h) in new[] { (16, 9), (16, 10), (21, 9), (32, 9), (4, 3), (5, 4), (3, 2) })
            if (Math.Abs(a - (double)w / h) / ((double)w / h) < 0.015) return $"{w}:{h}";
        return a.ToString("0.00") + ":1";
    }

    private int TargetRefreshHz()
    {
        int i = FindByIdentity(_cfg.TargetKey, _cfg.TargetLabel, _cfg.TargetDisplay);
        return i >= 0 && i < _displays.Count ? _displays[i].RefreshHz : 0;
    }

    private static bool HasIdentity(string key, string label) =>
        !string.IsNullOrWhiteSpace(key) || !string.IsNullOrWhiteSpace(label);

    private static string LabelOf(string key, string label) =>
        !string.IsNullOrWhiteSpace(label) ? label : key;

    /// <summary>Combo index for a saved selection: exact key -> unique label -> index (only when
    /// no identity was stored). -1 = an identity is stored but no matching display is present.</summary>
    private int FindByIdentity(string key, string label, int index)
    {
        if (HasIdentity(key, label))
        {
            if (!string.IsNullOrWhiteSpace(key))
            {
                int i = _displays.FindIndex(d => string.Equals(d.Key, key, OIC));
                if (i >= 0) return i;
            }
            if (!string.IsNullOrWhiteSpace(label))
            {
                var m = _displays.FindAll(d => string.Equals(d.Friendly, label, OIC));
                if (m.Count == 1) return _displays.IndexOf(m[0]);
            }
            return -1;
        }
        return (index >= 0 && index < _displays.Count) ? index : -1;
    }

    /// <summary>Persist a selection: index (backward compatibility) AND stable identity (key + label).</summary>
    private void StoreSelection(ComboBox combo, bool src)
    {
        int i = combo.SelectedIndex;
        if (i < 0 || i >= _displays.Count) return;
        var d = _displays[i];
        if (src) { _cfg.SourceDisplay = i; _cfg.SourceKey = d.Key; _cfg.SourceLabel = d.Friendly; }
        else { _cfg.TargetDisplay = i; _cfg.TargetKey = d.Key; _cfg.TargetLabel = d.Friendly; }
        SaveCfg();
    }

    private void RefreshDisplays()
    {
        _displays = MirrorEngine.EnumerateDisplays();
        var names = DisplayNames();
        _loading = true;
        _srcCombo.Items.Clear(); _srcCombo.Items.AddRange(names);
        _dstCombo.Items.Clear(); _dstCombo.Items.AddRange(names);
        int s = FindByIdentity(_cfg.SourceKey, _cfg.SourceLabel, _cfg.SourceDisplay);
        int d = FindByIdentity(_cfg.TargetKey, _cfg.TargetLabel, _cfg.TargetDisplay);
        _srcCombo.SelectedIndex = s >= 0 ? s : -1;
        _dstCombo.SelectedIndex = d >= 0 ? d : -1;
        _loading = false;
    }

    // ── Window selection (window capture mode) ────────────────────────────
    private bool HasWindowIdentity() =>
        !string.IsNullOrWhiteSpace(_cfg.WindowExe) || !string.IsNullOrWhiteSpace(_cfg.WindowTitle);

    private string WindowLabel() =>
        string.IsNullOrWhiteSpace(_cfg.WindowExe) ? _cfg.WindowTitle : $"{_cfg.WindowTitle} ({_cfg.WindowExe})";

    /// <summary>Combo index for the saved window identity: same executable and exact title ->
    /// first window of the same executable -> exact title. -1 = not found (window not open).</summary>
    private int FindWindowIndex()
    {
        if (!HasWindowIdentity()) return -1;
        int exact = _windows.FindIndex(w =>
            string.Equals(w.Exe, _cfg.WindowExe, OIC) && string.Equals(w.Title, _cfg.WindowTitle, OIC));
        if (exact >= 0) return exact;
        int byExe = _windows.FindIndex(w => string.Equals(w.Exe, _cfg.WindowExe, OIC));
        if (byExe >= 0) return byExe;
        return _windows.FindIndex(w => string.Equals(w.Title, _cfg.WindowTitle, OIC));
    }

    /// <summary>Persist the window selection (exe + title) and switch the source mode to
    /// "window" as well - picking a window means you want that window mirrored.</summary>
    private void StoreWindow()
    {
        int i = _winCombo.SelectedIndex;
        if (i < 0 || i >= _windows.Count) return;
        var w = _windows[i];
        _cfg.WindowExe = w.Exe;
        _cfg.WindowTitle = w.Title;
        _cfg.CaptureMode = "window";
        _loading = true;
        _modeCombo.SelectedItem = "window";
        _loading = false;
        SaveCfg();
    }

    private void RefreshWindows()
    {
        _windows = WindowEnum.List();
        _loading = true;
        _winCombo.Items.Clear();
        _winCombo.Items.AddRange(_windows.Select(w => w.DisplayName).ToArray());
        int i = FindWindowIndex();
        _winCombo.SelectedIndex = i >= 0 ? i : -1;
        _loading = false;
    }

    // ── Autostart at sign-in (HKCU\...\Run) ───────────────────────────────
    private static bool IsLoginAutostart()
    {
        try { using var k = Registry.CurrentUser.OpenSubKey(RunKey); return k?.GetValue(RunValue) != null; }
        catch { return false; }
    }

    private void SetLoginAutostart(bool on)
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(RunKey, writable: true) ?? Registry.CurrentUser.CreateSubKey(RunKey);
            if (on) k!.SetValue(RunValue, $"\"{Application.ExecutablePath}\"");
            else k!.DeleteValue(RunValue, throwOnMissingValue: false);
        }
        catch (Exception ex) { _engine.Log("Failed to set autostart at sign-in: " + ex.Message); }
    }
}
