using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace UCMIROR;

/// <summary>
/// Tray host: the app starts at sign-in and idles in the tray. "Start mirroring" begins
/// rendering, "Stop mirroring" ends it - the app stays in the tray either way. This replaced
/// the earlier session-0 scheduled-task crutch (it runs in the interactive session, so it
/// always has display access).
/// </summary>
public sealed class TrayContext : ApplicationContext
{
    private readonly string _baseDir;
    private readonly string _appSettingsPath;
    private readonly MirrorEngine _engine;
    private readonly AppSettings _app;

    private readonly NotifyIcon _tray;
    private readonly ToolStripMenuItem _toggleItem;
    private readonly ToolStripMenuItem _srcMenu, _winMenu, _dstMenu, _fps60, _fps30, _hdrItem;
    private readonly System.Windows.Forms.Timer _uiTimer;
    private SettingsForm? _settings;

    private readonly Icon _iconRun;      // green  = mirroring, frames reaching the target
    private readonly Icon _iconWarn;     // orange = mirroring on, nothing presented yet
    private readonly Icon _iconIdle;     // red    = stopped
    private MirrorState? _lastState;     // only swap the icon when the state changes

    // Single-Instance: a second instance signals the running instance to show Settings.
    private EventWaitHandle? _showEvent;
    private RegisteredWaitHandle? _showReg;
    private readonly Control _marshal = new();  // UI-Thread-Marshaling (Handle-Anker)

    private string? _pendingUpdateUrl;          // target of the "update available" balloon

    public TrayContext(string[]? args = null)
    {
        _baseDir = AppContext.BaseDirectory;
        // Bring forward anything an older version left beside the executable, before anything
        // reads a default and writes it back over the top.
        UserData.MigrateFromRedrixMirror();   // settings and sign-in start from before the rename
        UserData.MigrateFromAppFolder();
        _appSettingsPath = UserData.AppSettings;
        _app = AppSettings.Load(_appSettingsPath);
        _engine = new MirrorEngine(_baseDir);

        _iconRun = AppIcon.LoadStatus(MirrorState.Mirroring);
        _iconWarn = AppIcon.LoadStatus(MirrorState.Starting);
        _iconIdle = AppIcon.LoadStatus(MirrorState.Stopped);
        _ = _marshal.Handle;  // forces handle creation for cross-thread BeginInvoke

        _toggleItem = new ToolStripMenuItem("Start mirroring", null, (_, _) => ToggleMirror());
        var menu = TrayMenu.Create();   // Stage ARC's menu look
        menu.Items.Add(_toggleItem);
        menu.Items.Add(new ToolStripMenuItem("Settings…", null, (_, _) => OpenSettings()));
        // Quick settings, like Stage ARC's output choices: the same config keys the settings
        // window writes, filled in fresh each time the menu opens.
        menu.Items.Add(new ToolStripSeparator());
        _srcMenu = TrayMenu.Submenu("Source monitor");
        _winMenu = TrayMenu.Submenu("Window");
        _dstMenu = TrayMenu.Submenu("Target monitor");
        menu.Items.Add(_srcMenu);
        menu.Items.Add(_winMenu);
        menu.Items.Add(_dstMenu);
        menu.Items.Add(new ToolStripSeparator());
        _fps60 = new ToolStripMenuItem("60 fps", null, (_, _) => SetPresentMode("vsync60"));
        _fps30 = new ToolStripMenuItem("30 fps", null, (_, _) => SetPresentMode("vsync30"));
        menu.Items.Add(_fps60);
        menu.Items.Add(_fps30);
        menu.Items.Add(new ToolStripSeparator());
        _hdrItem = new ToolStripMenuItem("HDR tone mapping", null, (_, _) => ToggleToneMapping());
        menu.Items.Add(_hdrItem);
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Open log", null, (_, _) => OpenLog()));
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => Quit()));
        menu.Opening += (_, _) => { FillQuickSettings(); TrayMenu.StyleItems(menu); };
        TrayMenu.StyleItems(menu);

        _tray = new NotifyIcon
        {
            Icon = _iconIdle,
            Text = "UCMIROR",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _tray.DoubleClick += (_, _) => OpenSettings();
        _tray.BalloonTipClicked += (_, _) => { if (_pendingUpdateUrl != null) OpenUrl(_pendingUpdateUrl); };

        // Single instance: listen for the "show settings" signal from a second instance.
        try
        {
            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowSettingsEvent);
            _showReg = ThreadPool.RegisterWaitForSingleObject(
                _showEvent, (_, _) => { try { _marshal.BeginInvoke((Action)OpenSettings); } catch { } },
                null, -1, executeOnlyOnce: false);
        }
        catch { /* without the signal the app still runs - the mutex still enforces single instance */ }

        if (_app.AutostartMirror)
        {
            var err = _engine.Preflight();
            if (err == null) _engine.Start();
            else _engine.Log("Automatic mirroring startup skipped: " + err);
        }

        // Menue-/Tooltip-Status aktuell halten
        _uiTimer = new System.Windows.Forms.Timer { Interval = 1000 };
        _uiTimer.Tick += (_, _) => RefreshUi();
        _uiTimer.Start();
        RefreshUi();

        // Open Settings straight away (e.g. a dedicated "Settings" shortcut, or a test run).
        if (args != null && Array.Exists(args, a => string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase)))
            OpenSettings();

        StartUpdateCheck();  // quietly look for a newer version at startup (best effort)
    }

    /// <summary>Best-effort update notice at startup: query the GitHub release and, if a newer
    /// version exists, show a clickable tray balloon. Errors or offline = silently nothing.</summary>
    private async void StartUpdateCheck()
    {
        var r = await UpdateCheck.CheckAsync().ConfigureAwait(false);
        if (r is not { UpdateAvailable: true }) return;
        _pendingUpdateUrl = r.Url;
        try
        {
            _marshal.BeginInvoke((Action)(() =>
            {
                _tray.BalloonTipTitle = "UCMIROR — Update available";
                _tray.BalloonTipText = $"Version {r.LatestVersion} is available. Click to open.";
                _tray.ShowBalloonTip(6000);
            }));
        }
        catch { }
    }

    private static void OpenUrl(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); } catch { }
    }

    private void ToggleMirror()
    {
        if (_engine.IsRunning)
        {
            _engine.Stop();
        }
        else
        {
            var err = _engine.Preflight();
            if (err != null)
            {
                _tray.ShowBalloonTip(4000, "UCMIROR", err + ".", ToolTipIcon.Warning);
                RefreshUi();
                return;
            }
            _engine.Start();
        }
        RefreshUi();
    }

    private void OpenSettings()
    {
        if (_settings is { IsDisposed: false }) { _settings.Activate(); return; }
        _settings = new SettingsForm(_engine, _appSettingsPath, _app);
        _settings.FormClosed += (_, _) => _settings = null;
        _settings.Show();
    }

    // ── Quick settings ────────────────────────────────────────────────────
    // Each one loads the config, changes exactly the keys the settings window changes for the
    // same choice, and saves it the same atomic way. Live keys (present mode, tone mapping) are
    // picked up by the running mirror on its own; a different source, window or target needs
    // the render restarted, so a running mirror is restarted - what Restart render does.

    private void FillQuickSettings()
    {
        if (!MirrorConfig.TryLoad(_engine.ConfigPath, out var cfg)) cfg = MirrorConfig.Load(_engine.ConfigPath);

        List<DisplayInfo> displays;
        try { displays = MirrorEngine.EnumerateDisplays(); } catch { displays = new(); }
        var ids = displays.Select(d => (d.Key, d.Friendly)).ToList();
        bool windowMode = cfg.ResolveCaptureMode() == "window";

        int src = ids.Count > 0
            ? MirrorEngine.ResolveSelection(cfg.SourceKey, cfg.SourceLabel, cfg.SourceDisplay, ids, "Source").idx : -1;
        int dst = ids.Count > 0
            ? MirrorEngine.ResolveSelection(cfg.TargetKey, cfg.TargetLabel, cfg.TargetDisplay, ids, "Target").idx : -1;

        FillDisplays(_srcMenu, displays, windowMode ? -1 : src, i => PickSource(i, displays[i]));
        FillDisplays(_dstMenu, displays, dst, i => PickTarget(i, displays[i]));

        List<WindowInfo> windows;
        try { windows = WindowEnum.List(); } catch { windows = new(); }
        int win = windowMode ? FindWindow(windows, cfg) : -1;
        _winMenu.DropDownItems.Clear();
        for (int i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            _winMenu.DropDownItems.Add(new ToolStripMenuItem(Shorten(w.DisplayName), null, (_, _) => PickWindow(w))
                { Checked = i == win });
        }
        if (windows.Count == 0) _winMenu.DropDownItems.Add(new ToolStripMenuItem("No windows found") { Enabled = false });

        string pm = cfg.ResolvePresentMode();
        _fps60.Checked = pm == "vsync60";
        _fps30.Checked = pm == "vsync30";
        _hdrItem.Checked = cfg.TonemapEnabled;
    }

    private static void FillDisplays(ToolStripMenuItem menu, List<DisplayInfo> displays, int selected, Action<int> pick)
    {
        menu.DropDownItems.Clear();
        for (int i = 0; i < displays.Count; i++)
        {
            var d = displays[i];
            int idx = i;
            string text = $"{d.Index}: {d.DisplayName}  {d.Resolution}{(d.RefreshHz > 0 ? $"@{d.RefreshHz}Hz" : "")}{(d.Hdr ? " HDR" : "")}";
            menu.DropDownItems.Add(new ToolStripMenuItem(text, null, (_, _) => pick(idx)) { Checked = i == selected });
        }
        if (displays.Count == 0) menu.DropDownItems.Add(new ToolStripMenuItem("No displays found") { Enabled = false });
    }

    /// <summary>The settings window's window match: same executable and title, then the first
    /// window of that executable, then the title alone.</summary>
    private static int FindWindow(List<WindowInfo> windows, MirrorConfig cfg)
    {
        const StringComparison OIC = StringComparison.OrdinalIgnoreCase;
        if (string.IsNullOrWhiteSpace(cfg.WindowExe) && string.IsNullOrWhiteSpace(cfg.WindowTitle)) return -1;
        int exact = windows.FindIndex(w => string.Equals(w.Exe, cfg.WindowExe, OIC) && string.Equals(w.Title, cfg.WindowTitle, OIC));
        if (exact >= 0) return exact;
        int byExe = windows.FindIndex(w => string.Equals(w.Exe, cfg.WindowExe, OIC));
        if (byExe >= 0) return byExe;
        return windows.FindIndex(w => string.Equals(w.Title, cfg.WindowTitle, OIC));
    }

    private static string Shorten(string s) => s.Length <= 70 ? s : s.Substring(0, 67) + "…";

    private void PickSource(int i, DisplayInfo d) => ChangeConfig(c =>
    {
        c.SourceDisplay = i; c.SourceKey = d.Key; c.SourceLabel = d.Friendly;
        c.CaptureMode = "monitor";      // picking a monitor here means "mirror this monitor"
    }, structural: true);

    private void PickWindow(WindowInfo w) => ChangeConfig(c =>
    {
        c.WindowExe = w.Exe; c.WindowTitle = w.Title;
        c.CaptureMode = "window";       // as the settings window does when a window is picked
    }, structural: true);

    private void PickTarget(int i, DisplayInfo d) => ChangeConfig(c =>
    {
        c.TargetDisplay = i; c.TargetKey = d.Key; c.TargetLabel = d.Friendly;
    }, structural: true);

    private void SetPresentMode(string mode) => ChangeConfig(c => { c.PresentMode = mode; c.Vsync = true; }, structural: false);

    private void ToggleToneMapping() => ChangeConfig(c => c.TonemapEnabled = !c.TonemapEnabled, structural: false);

    private void ChangeConfig(Action<MirrorConfig> change, bool structural)
    {
        if (!MirrorConfig.TryLoad(_engine.ConfigPath, out var cfg))
        {
            _tray.ShowBalloonTip(4000, "UCMIROR", "The settings file could not be read just now. Try again.", ToolTipIcon.Warning);
            return;
        }
        change(cfg);
        try { cfg.Save(_engine.ConfigPath); }
        catch (Exception ex) { _engine.Log("Tray: saving the config failed: " + ex.Message); return; }

        if (structural && _engine.IsRunning)
        {
            _engine.Stop();
            var err = _engine.Preflight();
            if (err == null) _engine.Start();
            else _tray.ShowBalloonTip(4000, "UCMIROR", err + ".", ToolTipIcon.Warning);
        }

        // An open settings window holds its own copy of the config and would write it back over
        // this change at its next save, so it is reopened on the fresh file (same page and place).
        if (_settings is { IsDisposed: false } open)
        {
            open.Close();
            OpenSettings();
        }
        RefreshUi();
    }

    private void OpenLog()
    {
        try
        {
            if (!File.Exists(_engine.LogPath)) File.WriteAllText(_engine.LogPath, "");
            Process.Start(new ProcessStartInfo("notepad.exe", $"\"{_engine.LogPath}\"") { UseShellExecute = true });
        }
        catch (Exception ex) { _engine.Log("Failed to open log: " + ex.Message); }
    }

    private void RefreshUi()
    {
        bool running = _engine.IsRunning;
        _toggleItem.Text = running ? "Stop mirroring" : "Start mirroring";
        // The tooltip is the only status readout when the Settings window is closed, so it
        // carries the measured present rate rather than a bind address nothing listens on.
        double fps = running ? _engine.CurrentFps : 0;
        _tray.Text = running
            ? $"UCMIROR — running\n{(fps > 0 ? fps.ToString("0.#") + " fps" : "starting…")}"
            : "UCMIROR — idle";
        // Orange is the state worth having: mirroring is switched on but nothing is actually
        // reaching the target - a session still starting up, or one that lost its capture
        // source and is recovering. Previously that looked exactly like a healthy green.
        var state = !running ? MirrorState.Stopped
                  : fps >= 1 ? MirrorState.Mirroring
                             : MirrorState.Starting;
        if (_lastState != state)
        {
            _lastState = state;
            _tray.Icon = state switch
            {
                MirrorState.Mirroring => _iconRun,
                MirrorState.Starting  => _iconWarn,
                _                     => _iconIdle,
            };
        }
    }

    private void Quit()
    {
        _uiTimer.Stop();
        try { _showReg?.Unregister(null); } catch { }
        try { _showEvent?.Dispose(); } catch { }
        try { _engine.Stop(); } catch { }
        _tray.Visible = false;
        _tray.Dispose();
        try { _marshal.Dispose(); } catch { }
        ExitThread();
    }
}
