using System.Diagnostics;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;

namespace RedrixMirror;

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
        UserData.MigrateFromAppFolder();
        _appSettingsPath = UserData.AppSettings;
        _app = AppSettings.Load(_appSettingsPath);
        _engine = new MirrorEngine(_baseDir);

        _iconRun = AppIcon.LoadStatus(MirrorState.Mirroring);
        _iconWarn = AppIcon.LoadStatus(MirrorState.Starting);
        _iconIdle = AppIcon.LoadStatus(MirrorState.Stopped);
        _ = _marshal.Handle;  // forces handle creation for cross-thread BeginInvoke

        _toggleItem = new ToolStripMenuItem("Start mirroring", null, (_, _) => ToggleMirror());
        var menu = TrayMenu.Create();   // Stage ARC's menu look; the items are unchanged
        menu.Items.Add(_toggleItem);
        menu.Items.Add(new ToolStripMenuItem("Settings…", null, (_, _) => OpenSettings()));
        menu.Items.Add(new ToolStripMenuItem("Open log", null, (_, _) => OpenLog()));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add(new ToolStripMenuItem("Exit", null, (_, _) => Quit()));
        TrayMenu.StyleItems(menu);

        _tray = new NotifyIcon
        {
            Icon = _iconIdle,
            Text = "Redrix Mirror",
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
                _tray.BalloonTipTitle = "Redrix Mirror — Update available";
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
                _tray.ShowBalloonTip(4000, "Redrix Mirror", err + ".", ToolTipIcon.Warning);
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
            ? $"Redrix Mirror — running\n{(fps > 0 ? fps.ToString("0.#") + " fps" : "starting…")}"
            : "Redrix Mirror — idle";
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
