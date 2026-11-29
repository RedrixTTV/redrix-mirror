using Microsoft.Win32;
using System.Drawing;
using System.Windows.Forms;

namespace RedrixMirror;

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
    private const string RunValue = "RedrixMirror";          // must match the installer's [Registry] value name

    // Layout metrics (Stage ARC: 248 px sidebar, 28/36 px page padding, 20 px card padding)
    private const int RailW = 248, PageMargin = 36, CardW = 720, CardPad = 20;
    private const int LabelW = 220, CtlX = 20 + 220 + 16;    // CardPad + LabelW + gap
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
        var ver = new Label
        {
            Text = "Capture card mirror · v" + AppInfo.Version, Font = Theme.Small, ForeColor = Theme.TextFaint,
            BackColor = Theme.Rail, AutoSize = false, Location = new Point(66, 40), Size = new Size(RailW - 74, 18),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _rail.Controls.Add(mark);
        _rail.Controls.Add(brand);
        _rail.Controls.Add(ver);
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
    private Card NewCard(string heading, string sub = "")
    {
        var c = new Card
        {
            Heading = heading, Sub = sub,
            Location = new Point(PageMargin, _py), Width = CardW, Height = 80,
        };
        _page.Controls.Add(c);
        _card = c;
        _cy = c.ContentTop;
        return c;
    }

    private void EndCard()
    {
        _card.Height = _cy + 18;
        _py += _card.Height + 12;
    }

    private Label RowLabel(string text, int y)
    {
        var l = new Label
        {
            Text = text, Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Card,
            AutoSize = false, Location = new Point(CardPad, y + 5), Size = new Size(LabelW, 20),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _card.Controls.Add(l);
        return l;
    }

    /// <summary>Dim one-line explanation under the preceding row.</summary>
    private void Note(string text)
    {
        var l = new Label
        {
            Text = text, Font = Theme.Small, ForeColor = Theme.TextDim, BackColor = Theme.Card,
            AutoSize = false, Location = new Point(CardPad, _cy), Size = new Size(CardW - CardPad * 2, 17),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _card.Controls.Add(l);
        _cy += 19;
    }

    private Label Warn(string text)
    {
        var l = new Label
        {
            Text = text, Font = Theme.Small, ForeColor = Theme.Warn, BackColor = Theme.Card,
            AutoSize = false, Location = new Point(CardPad, _cy), Size = new Size(CardW - CardPad * 2, 17),
            TextAlign = ContentAlignment.MiddleLeft,
        };
        _card.Controls.Add(l);
        _cy += 19;
        return l;
    }

    private ComboBox ComboRow(string label, string[] items, string current, Action<string> set)
    {
        RowLabel(label, _cy);
        var c = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(CtlX, _cy), Width = 360,
        };
        Theme.StyleCombo(c);
        c.Items.AddRange(items);
        c.SelectedItem = items.FirstOrDefault(i => string.Equals(i, current, OIC)) ?? (items.Length > 0 ? items[0] : null);
        c.SelectedIndexChanged += (_, _) => { if (!_loading && c.SelectedItem is string s) { set(s); SaveCfg(); } };
        _card.Controls.Add(c);
        _cy += 34;
        return c;
    }

    /// <summary>Bare combo (no setter) for the monitor/window pickers, which persist identities.</summary>
    private ComboBox PickerRow(string label, string[] items, int selected, Action onRefresh)
    {
        RowLabel(label, _cy);
        var c = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Location = new Point(CtlX, _cy), Width = 320,
        };
        Theme.StyleCombo(c);
        c.Items.AddRange(items);
        if (selected >= 0 && selected < items.Length) c.SelectedIndex = selected;
        _card.Controls.Add(c);
        AddRefresh(c, onRefresh);
        _cy += 34;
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
        RowLabel(label, _cy);
        var c = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDown,
            Location = new Point(CtlX, _cy), Width = 320,
            Text = current,
        };
        Theme.StyleCombo(c);
        c.Items.AddRange(items);
        // Both events, because typing and picking are different gestures on this control and
        // either one is the user saying what they want.
        c.TextChanged += (_, _) => { if (!_loading) { set(c.Text.Trim()); SaveCfg(); } };
        c.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading && c.SelectedItem is string s) { set(s.Trim()); SaveCfg(); }
        };
        _card.Controls.Add(c);
        AddRefresh(c, onRefresh);
        _cy += 34;
        return c;
    }

    private void AddRefresh(Control after, Action onRefresh)
    {
        var b = new FlatBtn
        {
            Text = "↻", Weight = FlatBtn.Kind.Standard,
            Location = new Point(after.Right + 8, after.Top), Width = 32, Height = Math.Max(25, after.Height),
        };
        b.Click += (_, _) => onRefresh();
        _card.Controls.Add(b);
    }

    /// <summary>Where a toggle's new value is persisted.</summary>
    private enum Persist { Config, App, Nothing }

    /// <summary>Label across the row, switch at the right edge - the Windows 11 arrangement,
    /// which also leaves room for a label far longer than the input column allows.</summary>
    private ToggleSwitch ToggleRow(string label, bool value, Action<bool> set, Persist persist = Persist.Config)
    {
        var l = new Label
        {
            Text = label, Font = Theme.Base, ForeColor = Theme.Text, BackColor = Theme.Card,
            AutoSize = false, Location = new Point(CardPad, _cy + 4),
            Size = new Size(CardW - CardPad * 2 - 56, 20), TextAlign = ContentAlignment.MiddleLeft,
        };
        _card.Controls.Add(l);
        var t = new ToggleSwitch { Location = new Point(CardW - CardPad - 44, _cy + 3) };
        t.SetQuiet(value);
        t.CheckedChanged += (_, _) =>
        {
            if (_loading) return;
            set(t.Checked);
            if (persist == Persist.App) SaveApp();
            else if (persist == Persist.Config) SaveCfg();
        };
        _card.Controls.Add(t);
        _cy += 34;
        return t;
    }

    private void SliderRow(string label, float min, float max, float value, string fmt, Action<float> set)
    {
        RowLabel(label, _cy);
        var s = new Slider
        {
            Minimum = min, Maximum = max,
            Location = new Point(CtlX, _cy - 1), Width = 300, Height = 26,
        };
        s.SetQuiet(value);
        var v = new Label
        {
            Text = value.ToString(fmt), Font = Theme.Base, ForeColor = Theme.TextDim, BackColor = Theme.Card,
            AutoSize = false, Location = new Point(CtlX + 308, _cy + 3), Size = new Size(64, 20),
            TextAlign = ContentAlignment.MiddleRight,
        };
        s.ValueChanged += (_, _) =>
        {
            v.Text = s.Value.ToString(fmt);
            if (!_loading) { set(s.Value); SaveCfg(); }
        };
        _card.Controls.Add(s);
        _card.Controls.Add(v);
        _cy += 36;
    }

    private NumericUpDown NumRow(string label, decimal min, decimal max, decimal value, decimal step, int dec, Action<decimal> set, bool app = false)
    {
        RowLabel(label, _cy);
        var n = new NumericUpDown
        {
            Location = new Point(CtlX, _cy), Width = 120,
            Minimum = min, Maximum = max, Value = Math.Clamp(value, min, max),
            Increment = step, DecimalPlaces = dec,
        };
        Theme.StyleNumeric(n);
        n.ValueChanged += (_, _) => { if (!_loading) { set(n.Value); if (app) SaveApp(); else SaveCfg(); } };
        _card.Controls.Add(n);
        _cy += 34;
        return n;
    }

    private void TextRow(string label, string value, Action<string> set)
    {
        RowLabel(label, _cy);
        var t = new TextBox { Location = new Point(CtlX, _cy), Width = 220, Text = value };
        Theme.StyleTextBox(t);
        t.TextChanged += (_, _) => { if (!_loading) { set(t.Text.Trim()); SaveApp(); } };
        _card.Controls.Add(t);
        _cy += 34;
    }

    private FlatBtn CardButton(string text, Action onClick, FlatBtn.Kind kind = FlatBtn.Kind.Standard, int width = 170)
    {
        var b = new FlatBtn
        {
            Text = text, Weight = kind, Width = width, Height = 32,
            Location = new Point(CardPad, _cy),
        };
        b.Click += (_, _) => onClick();
        _card.Controls.Add(b);
        _cy += 40;
        return b;
    }

    // ── Pages ─────────────────────────────────────────────────────────────
    private void BuildSourceTarget()
    {
        NewCard("Capture source", "What gets mirrored. Changing these needs a render restart.");
        _modeCombo = ComboRow("Source mode", new[] { "monitor", "window" }, _cfg.ResolveCaptureMode(),
                              s => _cfg.CaptureMode = s);
        Note("monitor = the whole display   ·   window = one window or full-screen app");
        Note("In window mode the desktop is never shown, so alt-tabbing stays private.");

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
        Note("fit = whole source, aspect kept, bars if the shapes differ   ·   stretch = fill,");
        Note("ignoring aspect   ·   top_strip = source along the top   ·   crop_region = a");
        Note("rectangle of the source, set on the Crop page.");
        Note(LayoutRelevanceNote());
        ToggleRow("Keep the mouse off the target display", _cfg.ResolveCursorBlock(), v =>
        {
            _cfg.CursorBlock = v;
            // Older versions read output_mode instead; keep it saying the same thing.
            _cfg.OutputMode = v ? "fullscreen_block" : "borderless";
        });
        Note("The mirror is a borderless window covering the target display exactly - no border,");
        Note("nothing to scale, nothing above it. With this on, the mouse is pushed back if it");
        Note("strays onto that display, so it cannot be lost into a capture card. Live.");
        Note("It checks 10 times a second while a game has the cursor hidden or locked, and 100");
        Note("times a second when the cursor could actually reach the display.");
        ComboRow("Bit depth", new[] { "8", "10" }, _cfg.OutputBitDepth >= 10 ? "10" : "8",
                 s => _cfg.OutputBitDepth = int.TryParse(s, out var v) ? v : 8);
        Note("8 for a capture card. Its display is 8-bit SDR, so a 10-bit output only gives");
        Note("Windows a conversion to do on every frame - dwm.exe working 60 times a second");
        Note("on the GPU that drives the card - and the card reduces it to 8 bits for USB");
        Note("anyway. 10 is only worth it on a display actually running 10 bits per channel.");
        var rs = _cfg.ResolveRenderSize();
        NumRow("Render width", 640, 7680, rs.W, 16, 0, v => _cfg.OutputWidth = (int)v);
        NumRow("Render height", 480, 4320, rs.H, 16, 0, v => _cfg.OutputHeight = (int)v);
        Note("What the mirror renders at, which need not be the display's own mode. 1920x1080");
        Note("by default: a capture card almost always wants it, and shading a 4K frame to feed");
        Note("a 1080p card is work thrown away - the pixel shader runs once per output pixel of");
        Note("every presented frame. If it differs from the display's mode the swap chain");
        Note("scales on the way out, which the display controller does for free.");
        Note("To render at the display's own resolution, enter that resolution.");
        Note("Structural changes take effect when you press Restart render.");
        EndCard();
    }

    private void BuildImage()
    {
        NewCard("Tone mapping", "Only in effect for an HDR source. An SDR source is passed through 1:1.");
        ToggleRow("Tone mapping enabled", _cfg.TonemapEnabled, v => _cfg.TonemapEnabled = v);
        ComboRow("Operator", new[] { "bt2390", "reinhard", "hable", "aces" }, _cfg.Operator, s => _cfg.Operator = s);
        Note("bt2390 is the broadcast roll-off and keeps the most highlight detail.");
        ComboRow("Applied to", new[] { "luminance", "channel" }, _cfg.ResolveToneMode(),
                 s => _cfg.TonemapMode = s);
        Note("luminance keeps colours' hue and only dims them; channel is the old behaviour,");
        Note("which drifts bright reds towards orange.");
        SliderRow("Highlight desaturation", 0f, 1f, _cfg.ResolveHighlightDesat(), "0.00",
                  v => _cfg.HighlightDesat = v);
        Note("Walks the most compressed highlights towards neutral - a little stops HDR");
        Note("highlights looking like flat neon blobs. 0 keeps saturation exactly.");
        SliderRow("Paper white (nits)", 80f, 400f, _cfg.TargetPaperwhite, "0", v => _cfg.TargetPaperwhite = v);
        SliderRow("Source peak (nits)", 200f, 4000f, _cfg.SourcePeakNits, "0", v => _cfg.SourcePeakNits = v);
        Note("Paper white and source peak do nothing with an SDR source.");
        EndCard();

        NewCard("Grading", "Applies to any source, live.");
        SliderRow("Exposure (stops)", -3f, 3f, _cfg.Exposure, "0.00", v => _cfg.Exposure = v);
        SliderRow("Saturation", 0f, 2f, _cfg.Saturation, "0.00", v => _cfg.Saturation = v);
        SliderRow("Contrast", 0f, 2f, _cfg.Contrast, "0.00", v => _cfg.Contrast = v);
        SliderRow("Gamma", 0.3f, 3f, _cfg.Gamma, "0.00", v => _cfg.Gamma = v);
        EndCard();

        NewCard("Output quality", "How the result is quantised on the way out.");
        Note("The source is resampled with a single bilinear tap, as it was before v1.5.0. The");
        Note("multi-tap modes are gone: 4 taps per pixel downscaling and 9 upscaling was GPU time");
        Note("taken off whatever is running on this PC.");
        ToggleRow("Dither the output", _cfg.Dither, v => _cfg.Dither = v);
        Note("Removes banding in gradients. Costs nothing; leave it on.");
        EndCard();

        NewCard("While mirroring");
        NumRow("Vertical offset (px)", -2160, 2160, _cfg.ContentOffsetY, 2, 0, v => _cfg.ContentOffsetY = (int)v);
        ToggleRow("Show mouse cursor", _cfg.ShowCursor, v => _cfg.ShowCursor = v);
        ToggleRow("Prevent sleep and display power-off", _cfg.KeepAwake, v => _cfg.KeepAwake = v);
        Note("Keeps the capture-card display from dropping out mid-stream, like a video player.");
        EndCard();
    }

    private void BuildSync()
    {
        NewCard("Present mode", "The rate the mirror is held to. Live - no restart needed.");
        ComboRow("Present mode", new[] { "vsync60", "vsync30" }, _cfg.ResolvePresentMode(),
                 s => { _cfg.PresentMode = s; _cfg.Vsync = true; });
        int hz = TargetRefreshHz();
        Note("Both are vsync; the number is the fixed rate. Source frames beyond it are");
        Note("dropped before they are copied, so they cost no GPU work at all.");
        Note(hz > 0
            ? $"The target display reports {hz} Hz, which is no longer used to set the rate."
            : "The target display's own refresh rate is no longer used to set the rate.");
        Note("Following the display was the right idea and did not survive contact with a USB");
        Note("capture card: they report a refresh rate they do not actually pace presents to.");
        Note("60 and 30 are the rates such a device is built around.");
        Note("vsync30 halves the work again, and for a mirror nobody is playing on, 30 is");
        Note("usually enough.");
        Note("The uncapped option is gone. On a fast source it meant several times the copies");
        Note("and the GPU contention, for a rate the capture card could never display anyway.");
        EndCard();

        NewCard("While mirroring", "What the render loop does between frames.");
        ToggleRow("Skip frames that did not change", _cfg.IdleSkip, v => _cfg.IdleSkip = v);
        Note("A mirror of a static desktop then costs almost no GPU. The capture card keeps");
        Note("showing the last frame either way. Turn it off if a device dislikes it.");
        ComboRow("Render thread priority", new[] { "above", "normal", "below", "highest" },
                 (_cfg.RenderPriority ?? "above").Trim().ToLowerInvariant(), s => _cfg.RenderPriority = s);
        Note("The render thread is asleep waiting for a frame almost all the time, so this only");
        Note("decides how promptly Windows wakes it. If frame times are uneven while the GPU is");
        Note("barely busy, that is a scheduling problem, not a GPU one - raise this to highest.");
        Note("below = give way to everything else; the mirror hitches first, the game last.");
        Note("Pinned to a single CPU this is held at normal whatever is chosen here, because on");
        Note("one core a raised priority competes with the system's own work on it.");
        EndCard();

        NewCard("Capture limit",
                "Window capture on Windows 11 24H2 or later. Live - no restart needed.");
        ToggleRow("Tight capture limit", _cfg.CaptureLimitTight, v => _cfg.CaptureLimitTight = v);
        Note("Off: Windows hands over at most twice the output rate - never too few frames,");
        Note("whatever the game does, but up to twice as many as the mirror uses.");
        Note("On: every so often the limit is lifted for a quarter of a second to measure how");
        Note("the game is delivering, and Windows is then held to the fewest frames that still");
        Note("keep 10% above the output rate. Fewer frames copied off the game's GPU - around");
        Note("a third fewer with a game at 200 fps or more. Below that there is nothing to");
        Note("gain and it stays at the safe limit, measuring twice a minute in case that");
        Note("changes. If delivery ever falls short it goes back to the safe limit at once,");
        Note("so a sudden frame rate drop costs at most a repeated frame or two.");
        Note("The log says what it measured and what it chose.");
        EndCard();

        NewCard("Threading", "Whether the capture gets a thread of its own. Needs a render restart.");
        ToggleRow("Run capture on its own thread", _cfg.MultiThreaded,
                  v => _cfg.MultiThreaded = v);
        Note("This does not reduce CPU. The same work is split across two threads plus the");
        Note("handover, so the total goes slightly up. What it buys is overlap: the capture");
        Note("waits on the source while the present is still in flight, instead of afterwards.");
        Note("That helps because the present blocks until the next vsync, in both vsync 60");
        Note("and vsync 30.");
        Note("Can be combined with pinning. On a single pinned core the two threads can only");
        Note("take turns, so it is unlikely to help there - but it is yours to measure.");
        EndCard();

        NewCard("CPU affinity", "Which cores this process may run on. Needs a render restart.");
        CpuGrid();
        Note($"Tick the CPUs this process may run on. None ticked = all {Environment.ProcessorCount}");
        Note("of them, which is the right answer unless you are also keeping the game off a core.");
        Note("Pinning does not make the mirror cheaper - it makes it predictable. Confined to a");
        Note("few cores it can only ever interrupt threads on those, which helps if the game is");
        Note("kept off them (Windows' own affinity or Process Lasso does that part, not this).");
        Note("CPU 0 is selectable again, but it is still where Windows services most device");
        Note("interrupts and the deferred work behind them, the GPU driver's included. If");
        Note("anything odd starts happening elsewhere on the machine, untick it first.");
        Note("Pinning to exactly one CPU also holds the render thread at normal priority.");
        EndCard();
    }

    private void BuildGpu()
    {
        var adapters = GpuInfo.Adapters();
        string active = _engine.RenderAdapter;

        NewCard("Graphics adapters", "What this PC has, and what is drawing the mirrored picture.");
        if (adapters.Count == 0)
            Note("No adapter could be enumerated, which should not happen on a working system.");
        foreach (var a in adapters)
            Note($"{a.Index}:  {a.Label}"
               + (active.Length > 0 && string.Equals(active, a.Name, OIC) ? "   <-- rendering the output" : ""));
        if (active.Length == 0)
            Note("The mirror was not running when this window opened, so nothing is marked above.");
        else if (adapters.Exists(a => a.IsSoftware && string.Equals(active, a.Name, OIC)))
        {
            Note("The output is being drawn by a SOFTWARE renderer: the CPU is doing the work of");
            Note("the GPU, and no setting on this page can make that fast. Install or repair the");
            Note("graphics driver for that adapter.");
        }
        EndCard();

        NewCard("GPU priority", "How this app's GPU work is ranked against everything else's.");
        NumRow("GPU priority", -7, 7, _cfg.GpuPriority, 1, 0, v => _cfg.GpuPriority = (int)v);
        Note("-7 to 7, 0 = the normal priority every application gets. Negative asks the GPU");
        Note("scheduler to prefer other work, which is the point: the mirror shares a GPU with");
        Note("whatever it is mirroring, and when the two contend the mirror should wait.");
        Note("Default -7, the lowest: the mirror gives way to everything. This is the setting");
        Note("aimed at frame-time hitches in a game, because");
        Note("the hitches are not about bandwidth - a 1440p FP16 copy at 60 fps is under 2 GB/s");
        Note("against a card with several hundred - they are two 3D applications taking turns");
        Note("on one GPU. Try -5 or -7 if -2 is not enough; the mirror gives way sooner.");
        Note("The log says whether the driver accepted it.");
        EndCard();

        NewCard("Capture format", "What the desktop is duplicated into. Needs a render restart.");
        ComboRow("Capture format", new[] { "auto", "fp16", "rgba8" }, _cfg.ResolveCaptureFormat(),
                 v => _cfg.CaptureFormat = v);
        Note("auto = 8-bit while the source display is SDR, FP16 when it is HDR. This is the");
        Note("largest cost the mirror puts on this PC: FP16 is twice the memory traffic per");
        Note("frame that the desktop natively needs (66 MB against 33 MB at 4K) and the");
        Note("compositor has to convert into it first - all on the same GPU as the game. The");
        Note("only thing it buys is values above the white point, which only HDR has.");
        Note("fp16 = always, which is what every build before v1.10.0 did.");
        Note("rgba8 = always; an HDR source would be clipped, so this is for testing.");
        Note("Monitor source only - the window source is always FP16 for now.");
        Note("If the picture comes out too bright or too dark after changing this, set fp16 and");
        Note("tell me: that would mean the encoding and the format disagree.");
        EndCard();

        NewCard("Which GPU renders the output",
                "Only applies to the window source - see below. Needs a render restart.");
        var choices = new List<string> { "auto", "high_performance" };
        foreach (var a in adapters) if (!a.IsSoftware) choices.Add(a.Index.ToString());
        ComboRow("Render GPU", choices.ToArray(), _cfg.ResolveRenderGpu(), v => _cfg.RenderGpu = v);
        Note("auto = the adapter that drives the target display, so a finished frame is never");
        Note("copied from one GPU to another on its way out. Right on almost every machine.");
        Note("high_performance = the adapter with the most video memory, i.e. the discrete GPU.");
        Note("With source mode \"monitor\" this changes nothing: Desktop Duplication only works");
        Note("on the adapter that drives the source monitor, so there is nothing to pick.");
        EndCard();

        NewCard("Graphics performance preference",
                "Windows' per-app GPU hint. Off unless you ask for it.");
        int pref = GpuInfo.ReadGpuPreference();
        Note(pref switch
        {
            2 => "Windows currently has this app set to: high performance.",
            1 => "Windows currently has this app set to: power saving.",
            _ => "Windows currently has nothing set for this app (it decides).",
        });
        ToggleRow("Ask Windows for the high-performance GPU", _cfg.HighPerfGpu,
                  v => _cfg.HighPerfGpu = v);
        Note("Only written when Render GPU above is set to high_performance as well - the GPU");
        Note("choice is made in one place, not two. Turning this off clears the entry again.");
        Note("The same entry as Windows Settings > System > Display > Graphics, and it needs no");
        Note("administrator rights. With one graphics card it changes nothing; on a hybrid");
        Note("laptop it is what keeps the app off the integrated GPU.");
        Note("Windows reads it when the app starts, so it applies from the next launch.");
        Note("There is no switch for turning GPU acceleration off altogether: the mirror draws");
        Note("with Direct3D and cannot run without a GPU. What it can do is stop asking for a");
        Note("particular one, which is what this is.");
        EndCard();
    }

    private void BuildCrop()
    {
        NewCard("Crop region", "Only used when layout mode is crop_region. Values are fractions of the source.");
        SliderRow("X", 0f, 1f, _cfg.CropX, "0.00", v => _cfg.CropX = v);
        SliderRow("Y", 0f, 1f, _cfg.CropY, "0.00", v => _cfg.CropY = v);
        SliderRow("Width", 0.05f, 1f, _cfg.CropW, "0.00", v => _cfg.CropW = v);
        SliderRow("Height", 0.05f, 1f, _cfg.CropH, "0.00", v => _cfg.CropH = v);
        Note("Live: drag while the mirror is running and watch the capture card.");
        EndCard();
    }

    private void BuildAudio()
    {
        NewCard("Audio forwarding",
                "Send an application's audio to the capture card as well as to your speakers.");

        ToggleRow("Forward audio to the capture card", _cfg.AudioEnabled,
                  v => { _cfg.AudioEnabled = v; });
        Note("Why this is not the same as Windows' \"Listen to this device\": Listen is a");
        Note("recording feature, so it can only forward an input. Sending your speakers'");
        Note("output back in through a DAC and out again means what gets mirrored is a round");
        Note("trip through that hardware, carrying whatever it did to the signal on the way.");
        Note("This takes the application's audio from inside Windows instead, before any");
        Note("hardware is involved, and plays those same samples to the capture card. The");
        Note("application keeps playing to its usual device, untouched.");

        ComboRow("Audio source", new[] { "process", "device" }, _cfg.ResolveAudioSource(),
                 s => _cfg.AudioSource = s);
        Note("process = one application's own audio, and nothing else   ·   device = the whole");
        Note("mix of your default playback device, notifications and voice chat included.");

        _audProcCombo = EditableComboRow("Application", AudioBridge.ListProcesses().ToArray(),
                                         _cfg.AudioProcess, s => _cfg.AudioProcess = s,
                                         RefreshAudioProcesses);
        Note("The executable's name without .exe, or a process id. The list holds what is");
        Note("running now, but a name can be typed for something not started yet.");

        ToggleRow("Include the application's child processes", _cfg.AudioIncludeTree,
                  v => _cfg.AudioIncludeTree = v);
        Note("Leave this on. Many games, and nearly every launcher, play their audio from a");
        Note("different process than the one holding the window.");

        _audOutputs = AudioBridge.ListOutputs();
        _audOutCombo = ComboRow("Play to", AudioOutputNames(), AudioOutputCurrent(),
                                s => _cfg.AudioOutput = s == DefaultOutputLabel ? "" : s);
        AddRefresh(_audOutCombo, RefreshAudioOutputs);
        Note("The capture card's own playback device - the one whose name matches the card.");
        Note("Not your speakers: this is the HDMI side the capture device listens on.");
        if (_cfg.AudioOutput.Length > 0
            && !_audOutputs.Any(d => d.Name.Contains(_cfg.AudioOutput, OIC) || d.Id == _cfg.AudioOutput))
            Warn($"Saved audio output \"{_cfg.AudioOutput}\" is not connected right now.");
        EndCard();

        NewCard("Quality and timing", "Only change these if something sounds wrong.");
        NumRow("Buffer (ms)", 20, 500, _cfg.AudioLatencyMs, 10, 0,
               v => _cfg.AudioLatencyMs = (int)v);
        Note("The source and the capture card run on separate clocks, and this is the slack");
        Note("between them. Too little and the drift becomes audible as clicks or dropouts;");
        Note("too much and the audio lags the picture. 80 ms suits most setups, and the mirror");
        Note("itself is already a frame or two behind, so a little delay here costs nothing.");

        ComboRow("Sample format", new[] { "32", "16" }, _cfg.AudioBits.ToString(),
                 s => _cfg.AudioBits = s == "16" ? 16 : 32);
        Note("32 = float samples, which is what Windows mixes in, so nothing is converted on");
        Note("the way through. 16 = PCM, for the rare output that refuses float. Only the");
        Note("per-process path chooses; device capture always uses that device's own format.");

        CardButton("Apply audio settings", () =>
        {
            SaveCfg();
            _engine.RestartAudio();
            UpdateStatus();
        }, FlatBtn.Kind.Accent, 180);
        Note("Audio settings apply on their own, without restarting the render - the picture");
        Note("keeps running while audio reconnects.");
        Note("Anything that goes wrong is written to the log and leaves the mirror alone.");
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
        NewCard(AppInfo.Name, "Mirror a display or a single window to a second monitor or capture card.");
        Note($"Version {AppInfo.Version}");
        Note(AppInfo.Copyright);
        Note($"Based on {AppInfo.UpstreamName} by {AppInfo.UpstreamAuthor}, MIT licensed.");
        _cy += 6;
        CardButton("Check for updates", CheckForUpdatesClicked, FlatBtn.Kind.Standard, 170);
        Note("Checks this project's releases on GitHub; it never installs anything on its own.");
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
        NewCard("Startup", "Both are app-level settings, not render settings.");
        ToggleRow("Start Redrix Mirror when I sign in", IsLoginAutostart(),
                  SetLoginAutostart, Persist.Nothing);
        Note("Adds or removes this app's entry under the current user's Run key. The installer");
        Note("offers the same thing; whichever set it, this is where to turn it off.");
        ToggleRow("Start mirroring automatically when the app launches", _app.AutostartMirror,
                  v => _app.AutostartMirror = v, Persist.App);
        Note("Off means the app sits in the tray until you start it.");
        EndCard();

        NewCard("Diagnostics");
        Note("The render log records every session, mode change and recovery.");
        CardButton("Open the log", OpenLog, FlatBtn.Kind.Standard, 140);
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
            return "Pick a source and a target to see whether this setting can do anything.";
        if (_cfg.ResolveCaptureMode() == "window")
            return "Source is a window, whose shape changes with the window - so this matters.";

        var s = _displays[si];
        var t = _displays[ti];
        double sa = AspectOf(s), ta = AspectOf(t);
        if (sa <= 0 || ta <= 0) return "";
        if (Math.Abs(sa - ta) / ta < 0.01)
            return $"Your source and target are both {Ratio(sa)} - so every mode but crop_region "
                 + "gives the same picture here, and this setting has nothing to do.";
        return $"Source is {Ratio(sa)}, target is {Ratio(ta)} - so this setting decides what "
             + "happens to the difference.";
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
