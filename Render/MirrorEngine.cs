using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.Direct3D11.D3D11;
using static Vortice.DXGI.DXGI;

namespace RedrixMirror;

/// <summary>One enumerated display (for the GUI drop-downs).</summary>
public sealed class DisplayInfo
{
    public int Index { get; set; }
    public string Name { get; set; } = "";        // GDI name, e.g. \\.\DISPLAY2
    public string Friendly { get; set; } = "";     // EDID name, e.g. "LG ULTRAGEAR" (empty = unknown)
    public string Key { get; set; } = "";          // stable identity (monitorDevicePath, else a fallback)
    public string Resolution { get; set; } = "";
    public int RefreshHz { get; set; }             // current refresh rate (0 = unknown)
    public bool Hdr { get; set; }
    public string Adapter { get; set; } = "";
    public int Left { get; set; }
    public int Top { get; set; }
    public int Right { get; set; }
    public int Bottom { get; set; }

    /// <summary>Display name: the friendly name if there is one, otherwise the GDI name.</summary>
    public string DisplayName => string.IsNullOrWhiteSpace(Friendly) ? Name : Friendly;
}

/// <summary>
/// Controllable render engine: starts and stops the mirror on its own thread (its own Win32
/// window + message pump + D3D loop). This used to be the body of Program.Run(); now it can be
/// started on demand from the tray menu or the Settings window.
///
/// Configuration comes from mirror_config.json and is reloaded live inside the loop (LIVE
/// keys). Structural changes (display, resolution, output_mode) need Restart().
/// </summary>
public sealed class MirrorEngine
{
    public string ConfigPath { get; }
    public string LogPath { get; }

    private readonly object _gate = new();

    /// <summary>
    /// Audio forwarding, which rides alongside the mirror and is never allowed to affect it.
    /// Every call into it here is wrapped: a failure to forward audio is a line in the log,
    /// not a reason the picture stops.
    /// </summary>
    private readonly AudioBridge _audio;
    private Thread? _thread;
    private volatile bool _stop;
    public string LastError { get; private set; } = "";

    // Runtime telemetry for the GUI (the render thread writes, other threads read).
    // The rate is kept as milli-fps in a long so reads and writes are atomic (a double would not
    // be a legal volatile field).
    private long _fpsMilli;
    private long _lastPresentTick;

    /// <summary>
    /// Name of the adapter the running session renders the output on ("" = stopped). Written
    /// once per session by the render thread when the device is created; a string reference is
    /// read and written atomically, so no lock is needed for a readout.
    /// </summary>
    public string RenderAdapter { get; private set; } = "";

    // CPU affinity outlives a render session, so the original set is remembered in order to be
    // able to put it back when the setting is turned off again.
    // A render thread that outlived its Stop(). It still owns the capture, so Start() has to
    // refuse rather than fail obscurely eight times over.
    private Thread? _abandoned;

    private IntPtr? _originalAffinity;
    private bool _affinityNarrowed;

    /// <summary>
    /// Measured present rate of the running session in fps (0 = stopped, or idle because the
    /// source is static and nothing has been presented for over a second).
    /// </summary>
    public double CurrentFps
    {
        get
        {
            long last = Interlocked.Read(ref _lastPresentTick);
            if (last == 0 || Environment.TickCount64 - last > 1200) return 0;
            return Interlocked.Read(ref _fpsMilli) / 1000.0;
        }
    }

    public MirrorEngine(string baseDir)
    {
        // baseDir is kept for callers that still pass it, but the settings and the log live in
        // the user's profile now - see UserData for why.
        _ = baseDir;
        ConfigPath = UserData.Config;
        LogPath = UserData.Log;
        _audio = new AudioBridge(Log);
    }

    public bool IsRunning => _thread is { IsAlive: true };

    /// <summary>What the audio bridge is doing, for the status line. "" = not forwarding.</summary>
    public string AudioStatus => _audio.Status;

    public void Log(string msg)
    {
        var line = $"[{DateTime.Now:HH:mm:ss}] {msg}";
        Console.WriteLine(line);
        try { File.AppendAllText(LogPath, line + Environment.NewLine); } catch { }
    }

    // -- Control -----------------------------------------------------------
    public void Start()
    {
        lock (_gate)
        {
            if (IsRunning) return;

            // A previous render thread that would not stop still owns the Desktop Duplication
            // for its source output, and DXGI allows one per output per process. Starting
            // another on top of it does not work: every attempt fails with E_INVALIDARG, the
            // supervisor burns its eight retries on something that cannot succeed, and the
            // log fills with a stack trace that names the symptom and not the cause. Say what
            // is actually wrong instead.
            if (_abandoned is { IsAlive: true })
            {
                LastError = "A previous render thread has not shut down yet and still holds the "
                          + "screen capture. Mirroring cannot start until it does - if this "
                          + "persists, the app has to be restarted.";
                Log("Start refused: " + LastError);
                return;
            }
            _abandoned = null;

            _stop = false;
            LastError = "";
            _thread = new Thread(RenderThreadMain) { IsBackground = true, Name = "MirrorRender" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
        }

        // After the render thread, and outside the lock: audio is the passenger.
        StartAudio();
    }

    public void Stop()
    {
        try { _audio.Stop(); } catch (Exception ex) { Log("Audio: stop failed - " + ex.Message); }

        Thread? t;
        lock (_gate) { _stop = true; t = _thread; }

        // Longer than it should ever need: the loop's own waits are bounded well under a
        // second, so anything approaching this is a thread stuck in a driver call.
        bool ended = true;
        if (t != null && t.IsAlive && Thread.CurrentThread != t)
            ended = t.Join(8000);

        lock (_gate)
        {
            _thread = null;
            // A thread cannot be killed safely, so an abandoned one is remembered rather than
            // forgotten. It is still holding the capture; Start() checks this and says so.
            _abandoned = (!ended && t is { IsAlive: true }) ? t : null;
        }

        if (_abandoned != null)
            Log("WARNING: the render thread did not shut down within 8 seconds and has been "
              + "left running. It still holds the screen capture, so mirroring cannot be "
              + "started again until it exits. This is a bug - the log above should show what "
              + "it was doing.");
    }

    public void Restart() { Stop(); Start(); }

    /// <summary>
    /// Start audio forwarding if the config asks for it. Separate from the render thread in
    /// every way that matters: it has its own thread, its own failure path and its own log
    /// lines, and nothing it does can stop the mirror.
    /// </summary>
    private void StartAudio()
    {
        try
        {
            var cfg = MirrorConfig.Load(ConfigPath);
            if (!cfg.AudioEnabled) return;
            _audio.Start(cfg);
        }
        catch (Exception ex)
        {
            Log("Audio: could not start - " + ex.Message + " (the mirror is unaffected).");
        }
    }

    /// <summary>
    /// Re-read the audio settings and apply them, leaving the picture alone. This is what the
    /// Audio page's button calls, so changing an audio setting never costs a render restart.
    /// </summary>
    public void RestartAudio()
    {
        try { _audio.Stop(); } catch { }
        StartAudio();
    }

    // -- Stable monitor identity -------------------------------------------
    /// <summary>Stable key for a monitor: the CCD device path if available, else the EDID name,
    /// else the GDI name. Stored in the config as source_key/target_key.</summary>
    public static string MakeKey(string devicePath, string friendly, string gdiName)
    {
        if (!string.IsNullOrWhiteSpace(devicePath)) return "path:" + devicePath;
        if (!string.IsNullOrWhiteSpace(friendly)) return "edid:" + friendly;
        return "gdi:" + gdiName;
    }

    /// <summary>
    /// Resolve a saved monitor selection against the displays present right now.
    /// Order: exact key (device path) -> unique label (EDID name) -> (only when NO identity was
    /// saved) the old index as a backward-compatibility fallback. If an identity is set but no
    /// monitor matches, the result is idx=-1 plus a plain-text error, so the wrong screen is NOT
    /// silently mirrored.
    /// </summary>
    public static (int idx, string error) ResolveSelection(
        string key, string label, int index,
        IReadOnlyList<(string Key, string Label)> displays, string role)
    {
        if (displays.Count == 0) return (-1, "No displays found");
        bool hasIdentity = !string.IsNullOrWhiteSpace(key) || !string.IsNullOrWhiteSpace(label);
        if (hasIdentity)
        {
            if (!string.IsNullOrWhiteSpace(key))
                for (int i = 0; i < displays.Count; i++)
                    if (string.Equals(displays[i].Key, key, StringComparison.OrdinalIgnoreCase)) return (i, "");
            if (!string.IsNullOrWhiteSpace(label))
            {
                int found = -1, count = 0;
                for (int i = 0; i < displays.Count; i++)
                    if (string.Equals(displays[i].Label, label, StringComparison.OrdinalIgnoreCase)) { found = i; count++; }
                if (count == 1) return (found, "");
            }
            string name = string.IsNullOrWhiteSpace(label) ? key : label;
            return (-1, $"{role}-Monitor '{name}' not connected");
        }
        return (Math.Clamp(index, 0, displays.Count - 1), ""); // old config without an identity
    }

    /// <summary>Pre-flight check (tray/GUI): are the configured source and target resolvable
    /// right now? null = fine, otherwise a plain-text error. Starts nothing.</summary>
    public string? Preflight()
    {
        var displays = EnumerateDisplays();
        if (displays.Count == 0) return "No displays found";
        var cfg = MirrorConfig.Load(ConfigPath);
        var ids = displays.Select(d => (Key: d.Key, Label: d.Friendly)).ToList();
        var (_, se) = ResolveSelection(cfg.SourceKey, cfg.SourceLabel, cfg.SourceDisplay, ids, "Source");
        if (se.Length != 0) return se;
        var (_, de) = ResolveSelection(cfg.TargetKey, cfg.TargetLabel, cfg.TargetDisplay, ids, "Target");
        if (de.Length != 0) return de;
        return null;
    }

    // -- Render thread -----------------------------------------------------
    /// <summary>Outcome of a render session: stopped cleanly, lost transiently (reinit), or
    /// fatal (a config/selection error, where a reinit would change nothing).</summary>
    private enum SessionResult { Stopped, Lost, Fatal }

    // A session that has rendered this many frames cleanly counts as "it was healthy", so a loss
    // after that is transient and resets the reinit budget (only tight chains of failures count
    // towards the abort limit). About 5 s at 60 fps.
    private const long HealthyFrameThreshold = 300;
    private const int MaxConsecutiveReinit = 8;

    private void RenderThreadMain()
    {
        int consecutive = 0;
        string lastCause = "";
        while (!_stop)
        {
            SessionResult result;
            long frames = 0;
            try
            {
                (result, frames) = RunSession();
            }
            catch (Exception ex)
            {
                // A hard failure while setting up (device/capture creation, say) is treated like
                // a loss and retried with backoff, rather than killing the thread.
                LastError = ex.Message;
                lastCause = ex.Message.Replace("\r", " ").Replace("\n", " ").Trim();
                Log("ERROR (render session): " + ex);
                result = SessionResult.Lost;
            }

            if (_stop || result == SessionResult.Stopped || result == SessionResult.Fatal)
                break;

            // If the session ran healthily for long enough, the loss was transient -> reset the budget.
            if (frames >= HealthyFrameThreshold) consecutive = 0;
            consecutive++;
            if (consecutive > MaxConsecutiveReinit)
            {
                // Keep the underlying reason in the message. "Could not be restored" on its own
                // tells the settings window nothing it can show and the user nothing they can act
                // on; the cause is what was worth reading all along.
                LastError = lastCause.Length > 0
                    ? "Stopped after " + MaxConsecutiveReinit + " failed attempts. Last cause: " + lastCause
                    : "Mirroring could not be restored after multiple attempts — stopped.";
                Log("GIVING UP: " + LastError);
                break;
            }

            // Exponential backoff (250 ms -> 5 s max), interruptible by Stop().
            int backoffMs = Math.Min(5000, 250 * (1 << Math.Min(consecutive - 1, 4)));
            Log($"Mirroring lost — full reinitialization in {backoffMs} ms (attempt {consecutive}/{MaxConsecutiveReinit}).");
            InterruptibleSleep(backoffMs);
        }
        Log("Render thread stopped.");
        // Do not leave a dead Thread in the field: Start() checks IsRunning, and a stale
        // reference is one accident away from the engine looking busy when it is not.
        lock (_gate) { if (ReferenceEquals(_thread, Thread.CurrentThread)) _thread = null; }
    }

    /// <summary>A sleep that aborts immediately on Stop() (50 ms granularity), so a backoff
    /// does not delay the engine stop by seconds.</summary>
    private void InterruptibleSleep(int ms)
    {
        for (int slept = 0; slept < ms && !_stop; slept += 50)
            Thread.Sleep(Math.Min(50, ms - slept));
    }

    /// <summary>Quick attempt to bring the source back after a loss (ACCESS_LOST / frame pool
    /// error) WITHOUT a full reinit - this covers the common transient case (a resolution or mode
    /// change at the source, a full-screen app, the UAC secure desktop). false = not recovered,
    /// so the caller ends the session and the supervisor rebuilds the whole chain.</summary>
    private bool TryRecoverCapture(ICaptureSource capture)
    {
        for (int attempt = 0; attempt < 5 && !_stop; attempt++)
        {
            if (capture.Recover()) { Log("Capture source restored."); return true; }
            InterruptibleSleep(120);
        }
        return false;
    }

    /// <summary>Map the configured name onto a thread priority.</summary>
    private static ThreadPriority ResolveThreadPriority(string? name) =>
        (name ?? "").Trim().ToLowerInvariant() switch
        {
            "below" => ThreadPriority.BelowNormal,
            "normal" => ThreadPriority.Normal,
            "highest" => ThreadPriority.Highest,
            _ => ThreadPriority.AboveNormal,
        };

    /// <summary>
    /// Keep Windows' per-app graphics preference in step with the settings, in both
    /// directions. It is only asked for when high_perf_gpu is on AND render_gpu actually says
    /// high_performance - otherwise the entry is cleared, so nothing is left forced on behind
    /// the user's back by a setting they have since changed.
    ///
    /// Windows reads this when the PROCESS starts, so writing it mid-session changes nothing
    /// until the app is restarted. Said plainly in the log rather than left to be discovered.
    /// </summary>
    private void ApplyGpuPreference(MirrorConfig cfg)
    {
        bool want = cfg.HighPerfGpu && cfg.ResolveRenderGpu() == "high_performance";
        int current = GpuInfo.ReadGpuPreference();
        int target = want ? 2 : 0;
        if (current == target) return;

        if (!GpuInfo.WriteGpuPreference(target))
        {
            Log("Windows' per-app graphics preference could not be written (it can be set by "
              + "hand in Settings > System > Display > Graphics).");
            return;
        }
        Log(want
            ? "Windows' per-app graphics preference set to high performance; it takes effect "
            + "the next time the app starts."
            : "Windows' per-app graphics preference cleared (back to letting Windows decide).");
    }

    /// <summary>
    /// Confine the whole process to the logical CPUs named in cpu_affinity ("off" = all of
    /// them, and restores the original set if it was previously narrowed).
    ///
    /// What this is for: the mirror's render thread runs at above-normal priority on the same
    /// CPU as the game, and every time it wakes it preempts whatever was running. Confining it
    /// to one core does not make it cheaper, it makes it predictable - it can then only ever
    /// interrupt threads on that one core, which is worth something if the game is kept off it
    /// (which is a job for Windows' own affinity settings or a tool like Process Lasso, not for
    /// this app).
    /// </summary>
    /// <returns>How many logical CPUs the process may now run on.</returns>
    private int ApplyCpuAffinity(string? spec)
    {
        var s = (spec ?? "").Trim();
        bool off = s.Length == 0
                || s.Equals("off", StringComparison.OrdinalIgnoreCase)
                || s.Equals("all", StringComparison.OrdinalIgnoreCase)
                || s.Equals("auto", StringComparison.OrdinalIgnoreCase);

        using var proc = System.Diagnostics.Process.GetCurrentProcess();
        _originalAffinity ??= proc.ProcessorAffinity;

        if (off)
        {
            // Only act if a previous session narrowed it: affinity outlives the render session,
            // so switching the setting back to "off" has to actually undo it.
            if (_affinityNarrowed)
            {
                try { proc.ProcessorAffinity = _originalAffinity.Value; _affinityNarrowed = false; Log("CPU affinity cleared: all CPUs again."); }
                catch (Exception ex) { Log("CPU affinity could not be cleared: " + ex.Message); }
            }
            return Environment.ProcessorCount;
        }

        int cpus = Environment.ProcessorCount;
        long mask = 0;
        bool warnedCpu0 = false;
        var named = new List<int>();
        foreach (var part in s.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (!int.TryParse(part, out int cpu))
            {
                Log($"cpu_affinity: \"{part}\" is not a CPU number - ignored.");
                continue;
            }
            if (cpu < 0 || cpu >= cpus)
            {
                Log($"cpu_affinity: CPU {cpu} does not exist on this PC (it has {cpus}) - ignored.");
                continue;
            }
            // CPU 0 was refused outright in v1.10.0 on the theory that it was behind a
            // bugcheck; it was tested and ruled out, so it is accepted again. The warning
            // stays, because the reasoning behind it has not changed: that core services most
            // device interrupts and the deferred work behind them, the GPU driver's included.
            if (cpu == 0) warnedCpu0 = true;
            mask |= 1L << cpu;
            named.Add(cpu);
        }

        if (mask == 0)
        {
            Log("cpu_affinity: nothing usable in the setting - leaving the process on all CPUs.");
            return Environment.ProcessorCount;
        }

        try
        {
            proc.ProcessorAffinity = (IntPtr)mask;
            _affinityNarrowed = true;
            Log($"CPU affinity: this process is confined to CPU {string.Join(", ", named)} (of {cpus}).");
            if (warnedCpu0)
                Log("  Note: CPU 0 services most of Windows' device interrupts and the deferred "
                  + "work behind them, the GPU driver's included. Sharing it is worth unticking "
                  + "first if anything odd starts happening elsewhere on the machine.");
            return named.Count;
        }
        catch (Exception ex)
        {
            Log("cpu_affinity could not be applied: " + ex.Message);
        }
        return Environment.ProcessorCount;
    }

    /// <summary>
    /// Which adapter the render device is created on, for the window source only (Desktop
    /// Duplication leaves no choice). Anything that cannot be honoured falls back to the
    /// default - the target's own adapter - and says so in the log, because a mirror that
    /// starts on the wrong GPU is better than one that refuses to start.
    /// </summary>
    private static (IDXGIAdapter1 Adapter, string Why) PickRenderAdapter(
        List<IDXGIAdapter1> adapters, IDXGIAdapter1 target, string want)
    {
        if (want == "auto" || adapters.Count < 2) return (target, "the target display's own adapter");

        if (want == "high_performance")
        {
            IDXGIAdapter1? best = null;
            ulong mostVram = 0;
            foreach (var a in adapters)
            {
                var d = a.Description1;
                if (GpuInfo.IsSoftwareAdapter((uint)d.VendorId, d.Description)) continue;
                ulong vram = (ulong)d.DedicatedVideoMemory;
                if (best is null || vram > mostVram) { best = a; mostVram = vram; }
            }
            return best is not null
                ? (best, "render_gpu=high_performance")
                : (target, "render_gpu=high_performance, but no hardware adapter was found");
        }

        if (int.TryParse(want, out int idx) && idx >= 0 && idx < adapters.Count)
            return (adapters[idx], $"render_gpu={idx}");
        return (target, $"render_gpu={want} is not an adapter this PC has");
    }

    /// <summary>
    /// Record and log the adapter the output is rendered on. A software renderer is called out
    /// loudly: it means the CPU is drawing every pixel, which looks exactly like a GPU that is
    /// "barely being used" and cannot be fixed by any setting in this app.
    /// </summary>
    private void LogRenderAdapter(IDXGIAdapter1 adapter, string why)
    {
        try
        {
            var d = adapter.Description1;
            string name = d.Description;
            if (string.IsNullOrWhiteSpace(name)) name = "unknown adapter";
            double gb = (ulong)d.DedicatedVideoMemory / 1073741824.0;
            RenderAdapter = name;
            Log($"Output rendered by: {name}{(gb >= 0.5 ? $" ({gb:0.#} GB)" : "")}  [{why}]");
            if (GpuInfo.IsSoftwareAdapter((uint)d.VendorId, d.Description))
                Log("  WARNING: that is a SOFTWARE renderer - the CPU is drawing every pixel. "
                  + "Install or repair the graphics driver; no setting in this app can make up for it.");
        }
        catch { /* the log line is a nicety; never let it take the session down */ }
    }

    private (SessionResult result, long frames) RunSession()
    {
        LastError = "";  // optimistic: a successful reinit should not leave a stale message behind
        var cfg = MirrorConfig.Load(ConfigPath);

        // The render thread is a timing-critical consumer that is BLOCKED almost all of the time
        // - waiting for a frame in AcquireNextFrame, or waiting on the present. What matters is
        // being woken on time, not how much CPU it gets. At normal priority, on a machine whose
        // CPU a game has saturated, it gets woken late; every late wake is a dropped or doubled
        // frame, and that is the stutter. It is also why raising the priority from outside
        // (Process Lasso and the like) makes the stutter vanish while the GPU sits almost idle:
        // the bottleneck was never the GPU.
        // Affinity BEFORE priority: how many cores are left decides what priority is safe.
        int cores = ApplyCpuAffinity(cfg.CpuAffinity);
        try
        {
            var want = ResolveThreadPriority(cfg.RenderPriority);

            // Pinned to a single logical CPU, an above-normal render thread is no longer
            // sharing a machine - it is contending for one core with everything Windows has
            // put there, and on CPU 0 that includes the device interrupt and DPC work that
            // keyboard and mouse input is delivered by. Starving that shows up as input
            // misbehaving in whatever else is running, up to and including a key that never
            // sees its release. One core is also exactly the case where a prompt wake buys
            // the least, because there is nowhere else for the thread to be woken onto.
            if (cores == 1 && want > ThreadPriority.Normal)
            {
                Log($"Render priority held at normal rather than {want.ToString().ToLowerInvariant()}: "
                  + "pinned to a single CPU, a higher priority competes with the system's own "
                  + "work on that core - including the input it delivers. Pin to two cores, or "
                  + "none, if the priority is wanted.");
                want = ThreadPriority.Normal;
            }

            if (Thread.CurrentThread.Priority != want) Thread.CurrentThread.Priority = want;
        }
        catch { }

        ApplyGpuPreference(cfg);

        Log("Redrix Mirror render started.");

        var factory = CreateDXGIFactory2<IDXGIFactory2>(false);

        // Enumerate ALL adapters and outputs (source and target may hang off different adapters).
        var meta = MonitorNames.GetMonitorMeta();  // GDI name -> {Friendly, DevicePath}
        var adapters = new List<IDXGIAdapter1>();
        var displays = new List<(IDXGIAdapter1 Adapter, IDXGIOutput6 Output,
                                 int L, int T, int R, int B, bool Hdr, string Name, string Friendly,
                                 string Key, string Gdi)>();
        for (uint a = 0; ; a++)
        {
            if (factory.EnumAdapters1(a, out IDXGIAdapter1? ad).Failure || ad is null) break;
            adapters.Add(ad);
            string adName = ad.Description1.Description;
            for (uint o = 0; ; o++)
            {
                if (ad.EnumOutputs(o, out IDXGIOutput? outp).Failure || outp is null) break;
                var o6 = outp.QueryInterface<IDXGIOutput6>();
                var d = o6.Description1;
                bool hdr = d.ColorSpace == ColorSpaceType.RgbFullG2084NoneP2020
                        || d.ColorSpace == ColorSpaceType.RgbFullG10NoneP709;
                var dc = d.DesktopCoordinates;
                meta.TryGetValue(d.DeviceName, out var mm);
                string friendly = mm.Friendly ?? "";
                string key = MakeKey(mm.DevicePath ?? "", friendly, d.DeviceName);
                displays.Add((ad, o6, dc.Left, dc.Top, dc.Right, dc.Bottom, hdr,
                              $"{d.DeviceName} [{adName}]", friendly, key, d.DeviceName));
                outp.Dispose();
                Log($"  Display {displays.Count - 1}: {d.DeviceName} ({(friendly.Length > 0 ? friendly : "?")})  {dc.Right - dc.Left}x{dc.Bottom - dc.Top}  HDR={hdr}  [{adName}]");
            }
        }
        if (displays.Count == 0) { Log("No displays found."); LastError = "No displays found"; factory.Dispose(); return (SessionResult.Fatal, 0); }

        // Always resolve the target monitor by stable identity (both source modes mirror there);
        // if the configured monitor is missing, stop cleanly with a plain-text reason.
        var ids = displays.Select(x => (Key: x.Key, Label: x.Friendly)).ToList();
        void CleanupEnum()
        {
            foreach (var disp in displays) disp.Output.Dispose();
            foreach (var ad in adapters) ad.Dispose();
            factory.Dispose();
        }
        var (dstIdx, dstErr) = ResolveSelection(cfg.TargetKey, cfg.TargetLabel, cfg.TargetDisplay, ids, "Target");
        if (dstErr.Length != 0)
        {
            Log("Startup aborted: " + dstErr);
            LastError = dstErr;
            CleanupEnum();
            return (SessionResult.Fatal, 0);
        }
        var dst = displays[dstIdx];
        string blockLabel = cfg.ResolveCursorBlock() ? "on" : "off";
        string captureMode = cfg.ResolveCaptureMode();
        string presentMode = cfg.ResolvePresentMode();

        var featureLevels = new[] { FeatureLevel.Level_11_1, FeatureLevel.Level_11_0 };
        ID3D11Device device;
        ID3D11DeviceContext context;
        ICaptureSource capture;
        // Whether the output is drawn on the GPU that drives the target display. If not, every
        // frame has to be copied across to it and composited there - see the scan-out note below.
        bool renderOnTargetGpu = true;

        if (captureMode == "window")
        {
            // Window source (WGC): saved identity -> current HWND. If the window is missing
            // (the app is not open), stop cleanly with a plain reason instead of mirroring blind.
            var (hwnd, winErr) = WindowEnum.Resolve(cfg.WindowExe, cfg.WindowTitle);
            if (winErr.Length != 0 || hwnd == IntPtr.Zero)
            {
                string e = winErr.Length != 0 ? winErr : "No window selected";
                Log("Startup aborted: " + e);
                LastError = e;
                CleanupEnum();
                return (SessionResult.Fatal, 0);
            }
            // WGC delivers the window image across adapters through the DWM - which is what makes
            // it cross-GPU robust, and what leaves the render device free to sit on any adapter.
            // Default is the TARGET's adapter (same-adapter present, no cross-adapter copy);
            // render_gpu can override that, which is the only place in the app where there is a
            // choice of GPU to make at all.
            var (renderAdapter, gpuWhy) = PickRenderAdapter(adapters, dst.Adapter, cfg.ResolveRenderGpu());
            // Rendering somewhere other than the adapter driving the TARGET display means the
            // finished frame has to be copied back across the bus before it can be scanned
            // out. Combined with the DWM handing the captured window over to this adapter in
            // the first place, that is TWO crossings per frame, each one a trip through system
            // memory over PCIe. It is the usual reason a mirror moved onto an iGPU stops
            // costing the game anything and starts feeling sluggish itself.
            bool crossAdapter = !ReferenceEquals(renderAdapter, dst.Adapter);
            renderOnTargetGpu = !crossAdapter;
            D3D11CreateDevice(renderAdapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport, featureLevels,
                out device, out context).CheckError();
            LogRenderAdapter(renderAdapter, gpuWhy);
            if (crossAdapter)
                Log("  This is NOT the adapter driving the target display, so every finished "
                  + "frame is copied back across the bus to be scanned out - two crossings a "
                  + "frame counting the capture. It is why the game stops being disturbed and "
                  + "the mirror itself starts to lag. Three things help, in order: put the "
                  + "source display in SDR so the frames are half the bytes; plug the capture "
                  + "card into this adapter's own output, which removes the second crossing "
                  + "entirely; or use vsync30, which halves the traffic again.");
            // Same reasoning as the monitor path below: do not leak the device if the window
            // source cannot be set up.
            try
            {
                // HDR detection: is the window's centre on an HDR monitor? -> the tone map rolls highlights.
                bool winHdr = false;
                if (GetWindowRect(hwnd, out RECT wr))
                {
                    int cx = (wr.Left + wr.Right) / 2, cy = (wr.Top + wr.Bottom) / 2;
                    foreach (var d in displays)
                        if (cx >= d.L && cx < d.R && cy >= d.T && cy < d.B) { winHdr = d.Hdr; break; }
                }
                Log($"Source = window '{cfg.WindowTitle}' ({cfg.WindowExe}), Target = Display {dstIdx} ({dst.Name}), cursor_block={blockLabel}, layout={cfg.LayoutMode}, HDR={winHdr}");
                var wc = new WindowCapture(device, hwnd, winHdr, cfg.ShowCursor,
                                           cfg.ResolveCaptureFormat(), cfg.ResolvePresentHz(),
                                           cfg.CaptureLimitTight);
                wc.Log = Log;
                capture = wc;
                Log(wc.ThrottleNote);
                Log(wc.BufferIsLinear
                    ? "Capture format: FP16 linear"
                    + (winHdr ? " (the window is on an HDR display, which 8 bits cannot carry)." : ".")
                    : "Capture format: 8-bit sRGB - half the bytes per frame of FP16, which "
                    + "matters most here: with a window source every one of them may be "
                    + "crossing between GPUs.");
            }
            catch
            {
                context.Dispose();
                device.Dispose();
                CleanupEnum();
                throw;
            }
        }
        else
        {
            // Monitor source (Desktop Duplication is adapter-bound) -> device on the SOURCE adapter.
            var (srcIdx, srcErr) = ResolveSelection(cfg.SourceKey, cfg.SourceLabel, cfg.SourceDisplay, ids, "Source");
            if (srcErr.Length != 0)
            {
                Log("Startup aborted: " + srcErr);
                LastError = srcErr;
                CleanupEnum();
                return (SessionResult.Fatal, 0);
            }
            var src = displays[srcIdx];
            renderOnTargetGpu = ReferenceEquals(src.Adapter, dst.Adapter);
            // Deliberately NOT created with D3D11_CREATE_DEVICE_SINGLETHREADED, even though a
            // monitor source only ever touches this device from the render thread. The flag
            // saves one uncontended lock per D3D11 call: about 15 calls a frame at 60 fps, so
            // roughly 20 microseconds of CPU per second. That is not a saving, it is noise -
            // and it would be bought with a new API spelling that has to compile.
            D3D11CreateDevice(src.Adapter, DriverType.Unknown, DeviceCreationFlags.BgraSupport, featureLevels,
                out device, out context).CheckError();
            LogRenderAdapter(src.Adapter, "fixed by Desktop Duplication to the source monitor's adapter");
            if (cfg.ResolveRenderGpu() != "auto")
                Log("  render_gpu is ignored in monitor mode: Desktop Duplication only works on the "
                  + "adapter that drives the source monitor. Use capture_mode=window to choose a GPU.");
            Log($"Source = Display {srcIdx} ({src.Name}), Target = Display {dstIdx} ({dst.Name}), cursor_block={blockLabel}, layout={cfg.LayoutMode}");
            DuplicationCapture dup;
            try
            {
                dup = new DuplicationCapture(device, src.Output, cfg.ResolveCaptureFormat());
            }
            catch
            {
                // Setting up the duplication is the first thing that can fail after a device
                // exists, and an exception from here used to walk straight out of RunSession,
                // past every Dispose at the bottom of it. Each retry then leaked a D3D11
                // device, a DXGI factory and every adapter and output - and a leaked output
                // is itself a reason for the NEXT duplication attempt to be refused, so the
                // four retries were making the failure permanent rather than transient.
                context.Dispose();
                device.Dispose();
                CleanupEnum();
                throw;
            }
            capture = dup;
            capture.ApplyLiveConfig(cfg);   // seed show_cursor; it was only applied on a reload
            Log(dup.BufferIsLinear
                ? "Capture format: FP16 linear"
                + (src.Hdr ? " (the source display is HDR, which 8 bits cannot carry)." : ".")
                : "Capture format: 8-bit sRGB, the desktop's own format - half the memory "
                + "traffic of FP16 per frame, and no conversion for the compositor to do.");
            if (dup.LastFormatNote.Length > 0) Log("  " + dup.LastFormatNote);
        }

        // The window always covers the target display exactly: both remaining output modes are
        // borderless full screen on that display, and nothing else is offered. Covering the
        // output exactly, with no scaling and nothing above it, is also what makes the swap
        // chain eligible for direct scan-out instead of a composition pass.
        int x = dst.L, y = dst.T, winW = dst.R - dst.L, winH = dst.B - dst.T;

        // The window always covers the target display; what is RENDERED into it can be
        // smaller. Shading 4K to feed a 1080p capture card is work thrown away - the shader
        // runs once per output pixel per presented frame - and the scale back up on the way
        // out costs the display controller nothing.
        var (outW, outH) = cfg.ResolveRenderSize();
        bool exactSize = outW == winW && outH == winH;

        Log("Step: creating window...");
        var window = new Win32Window("RedrixMirror", x, y, winW, winH);
        Log("Step: creating renderer/swap chain...");
        var renderer = new Renderer(factory, device, context, window.Hwnd, outW, outH,
                                    cfg.OutputBitDepth, exactSize);
        Log(exactSize
            ? $"Rendering at {outW}x{outH}, which is the target display's own resolution."
            : $"Rendering at {outW}x{outH} into a {winW}x{winH} display; the swap chain scales "
            + $"on the way out. Set output_width/output_height to {winW}/{winH} to render at "
            + "the display's own resolution instead.");
        Log($"Capture {capture.Width}x{capture.Height} HDR={capture.InputIsHdr} -> output {outW}x{outH} ({(cfg.OutputBitDepth >= 10 ? "10bit" : "8bit")})");
        // Saved settings carry over between versions, so a 10 saved under the old default stays
        // 10 until changed. Say so, because the cost lands in dwm.exe where nobody looks for it.
        if (cfg.OutputBitDepth >= 10 && !dst.Hdr)
            Log("  output_bit_depth is 10 but the target display is SDR: Windows converts every "
              + "presented frame for an 8-bit desktop, which is dwm.exe work on the GPU driving "
              + "the target, 60 times a second, for no gain - a capture card is 8-bit over USB. "
              + "Set Bit depth to 8 (Source & target page) and restart the render.");
        {
            // Direct scan-out ("independent flip") means Windows puts the mirror's frames on the
            // display as they are, with no compositing pass in dwm.exe. The window side is always
            // right - borderless, covering the display exactly, nothing above it, flip-model swap
            // chain - so whether it happens comes down to these three.
            var why = new List<string>();
            if (!exactSize) why.Add("the render size differs from the display's mode");
            if (cfg.OutputBitDepth >= 10 && !dst.Hdr) why.Add("the output is 10-bit on an 8-bit display");
            if (!renderOnTargetGpu) why.Add("it is rendered on a different GPU from the one driving the display "
                                          + "(expected when rendering on integrated graphics; plugging the "
                                          + "capture card into that GPU's own output removes it)");
            Log(why.Count == 0
                ? "Direct scan-out: possible. Windows can show the mirror without compositing it."
                : "Direct scan-out: not possible, because " + string.Join("; and ", why)
                + ". Windows composites each frame in dwm.exe instead.");
        }
        if (!exactSize)
            Log($"  Render size {outW}x{outH} differs from the target's mode {winW}x{winH}, so "
              + "every frame is scaled on the way out, which can also keep Windows compositing "
              + "the target. Set the display to the render size in Windows display settings, "
              + "or the render size to the display's.");
        // Both output modes fill the target display, so layout_mode is only ever about a
        // SHAPE difference between source and target. When there is none, say so - otherwise
        // the setting looks broken to anyone who changes it and sees no difference.
        if (capture.Width > 0 && capture.Height > 0 && outH > 0)
        {
            double sa = (double)capture.Width / capture.Height, oa = (double)outW / outH;
            Log(Math.Abs(sa - oa) / oa < 0.01
                ? $"Source and target are the same shape, so layout={cfg.LayoutMode} fills the "
                + "display either way (only crop_region would change anything here)."
                : $"Source {sa:0.00}:1 into a {oa:0.00}:1 target - layout={cfg.LayoutMode} decides "
                + "what happens to the difference.");
        }
        Log(capture.InputIsHdr
            ? $"Source is HDR -> tone mapping {(cfg.TonemapEnabled ? "enabled" : "OFF")} (peak {cfg.SourcePeakNits:F0} nits to paper white {cfg.TargetPaperwhite:F0} nits)."
            : "Source is SDR → 1:1 passthrough, no tone mapping (source_peak_nits/target_paperwhite have no effect here).");

        // Below-normal GPU priority by default: the mirror and the thing it mirrors share one
        // GPU, and when they contend the mirror is the one that should wait.
        Log("GPU priority: " + renderer.SetGpuPriority(cfg.GpuPriority)
          + " (gpu_priority, -7..7, negative yields to other applications).");

        // Present / frame pacing - both switchable live.
        renderer.SetFrameLatency(2);
        var meter = new FrameMeter();
        int targetHz = MonitorNames.GetRefreshHz(dst.Gdi);
        int presentHz = cfg.ResolvePresentHz();
        meter.SetRate(presentHz);
        Log($"Present mode = {PresentModeLabel(presentMode)}"
          + (targetHz > 0 ? $" (the target display reports {targetHz} Hz)." : "."));
        Log($"Render thread priority = {Thread.CurrentThread.Priority}.");
        Log($"Settings: idle_skip={(cfg.IdleSkip ? "on" : "OFF - the mirror redraws even when "
          + "nothing changed, at the rate above")}, capture_format={cfg.ResolveCaptureFormat()}, "
          + $"multi_threaded={(cfg.ResolveMultiThreaded() ? "on" : "off")}, "
          + $"cpu_affinity={(string.IsNullOrWhiteSpace(cfg.CpuAffinity) ? "off" : cfg.CpuAffinity)}.");
        Log($"Pacing: nothing in the loop sleeps. A source frame is dropped before it is "
          + $"copied whenever {presentHz} fps has already been served, so the frames that "
          + "would not have been shown cost no GPU work at all.");

        // Keep the mouse off the target display (cursor_block). Followed live in the reload below.
        bool cursorBlockOn = cfg.ResolveCursorBlock();
        if (cursorBlockOn)
        {
            window.EnableCursorBlock(dst.L, dst.T, dst.R, dst.B);
            Log("Mouse kept off the target display (cursor_block).");
        }

        // From here on it really is mirroring -> optionally block display power-off and sleep
        // (released automatically on stop). Switchable live: keep_awake is followed in the hot reload below.
        bool keepAwakeOn = false;
        if (cfg.KeepAwake) { KeepAwakeBegin(); keepAwakeOn = true; }

        DateTime lastCfgWrite = SafeWriteTime();
        bool lastSrcHdr = capture.InputIsHdr;
        long framesRendered = 0;
        bool redrawNeeded = true;      // always draw the first frame of a session
        var sessionResult = SessionResult.Stopped;  // sensible default: window closed / Stop()

        // Called once per arrived frame, inside the capture wait and before the copy. There
        // is no cap to apply any more, so all it does is time the source. Hoisted out of the
        // loop so it is one allocation rather than one per frame.
        Func<bool> paceGate = meter.TakeFrame;

        // How long the capture call may block when the source produces nothing - the only
        // wait in the loop, and the only thing that wakes the thread when a source is static.
        //
        // It backs off. While frames are flowing the wait never expires (a frame arrives
        // first), so a short one costs nothing and keeps a stop or a config change prompt.
        // Once the source goes quiet, each empty wait doubles the next one: a desktop nobody
        // is touching settles at four wake-ups a second instead of twenty, and wakes the
        // instant a frame does arrive, because the wait ends on the frame and not on a timer.
        //
        // With idle_skip OFF the loop is deliberately re-presenting the same frame to keep a
        // fussy capture device fed, so the back-off is held short there - the whole point of
        // that mode is that something keeps arriving at the target.
        const int WaitMinMs = 16, WaitMaxIdleMs = 250, WaitMaxFeedMs = 50;
        int waitMs = WaitMinMs;

        // Optional capture thread. Ordering lock only - the D3D11 runtime already serialises
        // the context itself; this keeps the next copy out of the middle of recording a draw.
        // Present stays outside it, which is the only thing the split can actually overlap.
        bool multiThreaded = cfg.ResolveMultiThreaded();
        var gpuLock = new object();
        CapturePump? pump = null;
        if (multiThreaded && cores == 1)
            Log("Note: the capture thread is on while the process is pinned to a single CPU. "
              + "Two threads on one core cannot overlap - they take turns and pay for the "
              + "switches - so this combination is unlikely to help. It is allowed because it "
              + "is worth measuring rather than assuming.");
        if (multiThreaded)
        {
            pump = new CapturePump(capture, context, paceGate, gpuLock, Thread.CurrentThread.Priority);
            Log("Capture runs on its own thread. This does not reduce CPU - the same work is "
              + "split across two threads, plus the handover - what it buys is the capture "
              + "waiting on the source while the present is still in flight. That only helps "
              + "when the present blocks, which both present modes do.");
        }
        // Polling intervals, in wall-clock time rather than in frames. Tying them to a frame
        // count meant the config was re-read 8 times a second at 240 fps and once every two
        // seconds when the source was idle - the opposite of what either wants.
        const long ConfigPollMs = 250, HdrPollMs = 2000;
        long nextCfgPoll = 0, nextHdrPoll = Environment.TickCount64 + HdrPollMs;

        // Reported once, a few seconds in, when the rates have settled. The mirror's cost to
        // the rest of the machine is dominated by one number - how much it copies per second -
        // and that number is worth stating rather than leaving to be guessed at from a frame
        // time graph.
        long costReportAt = Environment.TickCount64 + 5000;

        while (window.Running && !_stop)
        {
            window.PumpMessages();
            long tick = Environment.TickCount64;

            // Config hot reload (mtime polling). LIVE parameters only; structure needs a restart.
            if (tick >= nextCfgPoll)
            {
                nextCfgPoll = tick + ConfigPollMs;
                var t = SafeWriteTime();
                // A file that cannot be read right now is skipped, and lastCfgWrite left alone
                // so the next poll tries again. Loading it as "defaults" - what this did before -
                // briefly reset every live setting whenever a read caught the file mid-write.
                if (t != lastCfgWrite && MirrorConfig.TryLoad(ConfigPath, out var nc))
                {
                    lastCfgWrite = t;
                    cfg.TonemapEnabled = nc.TonemapEnabled; cfg.Operator = nc.Operator;
                    cfg.SourcePeakNits = nc.SourcePeakNits; cfg.TargetPaperwhite = nc.TargetPaperwhite;
                    cfg.Exposure = nc.Exposure; cfg.Saturation = nc.Saturation;
                    cfg.Contrast = nc.Contrast; cfg.Gamma = nc.Gamma; cfg.ContentOffsetY = nc.ContentOffsetY;
                    cfg.Vsync = nc.Vsync; cfg.PresentMode = nc.PresentMode;
                    // Follow the present mode live (only logged when it actually changes, so
                    // nudging a slider does not flood the log).
                    string np = cfg.ResolvePresentMode();
                    if (np != presentMode)
                    {
                        presentMode = np;
                        presentHz = cfg.ResolvePresentHz();
                        meter.SetRate(presentHz);
                        Log("Present mode → " + PresentModeLabel(presentMode) + ".");
                    }
                    if (!string.Equals(cfg.RenderPriority, nc.RenderPriority, StringComparison.OrdinalIgnoreCase))
                    {
                        cfg.RenderPriority = nc.RenderPriority;
                        try { Thread.CurrentThread.Priority = ResolveThreadPriority(cfg.RenderPriority); } catch { }
                        Log($"Render thread priority → {Thread.CurrentThread.Priority}.");
                    }
                    cfg.LayoutMode = nc.LayoutMode;
                    cfg.CropX = nc.CropX; cfg.CropY = nc.CropY; cfg.CropW = nc.CropW; cfg.CropH = nc.CropH;
                    cfg.ShowCursor = nc.ShowCursor;
                    cfg.KeepAwake = nc.KeepAwake;
                    // These five were listed as live, and the settings window said so, but were
                    // never copied here - so a change did nothing until a render restart.
                    cfg.IdleSkip = nc.IdleSkip;
                    cfg.Dither = nc.Dither;
                    cfg.TonemapMode = nc.TonemapMode;
                    cfg.HighlightDesat = nc.HighlightDesat;
                    if (cfg.GpuPriority != nc.GpuPriority)
                    {
                        cfg.GpuPriority = nc.GpuPriority;
                        Log("GPU priority → " + renderer.SetGpuPriority(cfg.GpuPriority) + ".");
                    }
                    cfg.CaptureLimitTight = nc.CaptureLimitTight;
                    cfg.CursorBlock = nc.CursorBlock;
                    cfg.OutputMode = nc.OutputMode;
                    bool wantBlock = cfg.ResolveCursorBlock();
                    if (wantBlock != cursorBlockOn)
                    {
                        cursorBlockOn = wantBlock;
                        if (wantBlock) window.EnableCursorBlock(dst.L, dst.T, dst.R, dst.B);
                        else window.DisableCursorBlock();
                        Log(wantBlock ? "Mouse kept off the target display (cursor_block)."
                                      : "Mouse allowed onto the target display (cursor_block off).");
                    }
                    // Sleep inhibition on/off live, without a render restart.
                    if (cfg.KeepAwake && !keepAwakeOn) { KeepAwakeBegin(); keepAwakeOn = true; }
                    else if (!cfg.KeepAwake && keepAwakeOn) { KeepAwakeEnd(); keepAwakeOn = false; }
                    // Source-side live parameters (e.g. WGC cursor capture in window mode).
                    capture.ApplyLiveConfig(cfg);
                    redrawNeeded = true;   // a live change must show even if the source is static
                    Log("Configuration reloaded (live parameters).");
                }
            }

            // Follow HDR on/off at the monitor while running. Without
            // this the shader keeps using the wrong source curve after a switch: an HDR source
            // treated as SDR is blown out, an SDR source treated as HDR is too dark.
            if (tick >= nextHdrPoll)
            {
                nextHdrPoll = tick + HdrPollMs;
                capture.RefreshSourceState();
                if (capture.InputIsHdr != lastSrcHdr)
                {
                    lastSrcHdr = capture.InputIsHdr;
                    redrawNeeded = true;   // the colour maths just changed - redraw even if idle
                    Log(lastSrcHdr
                        ? "Source switched to HDR → tone mapping path enabled."
                        : "Source switched to SDR → 1:1 passthrough, no tone mapping.");
                }

                // The capture FORMAT follows the HDR state too, and unlike the colour maths it
                // cannot be changed on a live duplication. An SDR duplication left running
                // against an HDR source would clip everything above the white point, so end
                // the session and let the supervisor rebuild it at the right format.
                if (capture is DuplicationCapture dupFmt && dupFmt.FormatStale)
                {
                    Log("Source HDR state changed - rebuilding the capture at the matching "
                      + "pixel format.");
                    sessionResult = SessionResult.Lost;
                    break;
                }
            }

            // The one blocking call in the loop. It returns true only for a frame that both
            // arrived AND the pacer accepted, so a dropped frame costs neither a copy nor a draw.
            bool newFrame = false;
            try
            {
                if (pump != null)
                {
                    newFrame = pump.WaitForFrame(waitMs);
                    // The capture thread cannot recover the source itself - rebuilding it has
                    // to happen where the session is owned - so it hands the failure over and
                    // the whole chain is rebuilt. Simpler, and rarer, than recovering in place
                    // across two threads.
                    if (pump.Error != null)
                    {
                        Log("Capture thread lost the source (" + pump.Error.Message
                          + ") → reinitializing the render pipeline.");
                        sessionResult = SessionResult.Lost;
                        break;
                    }
                }
                else
                {
                    newFrame = capture.TryAcquire(context, waitMs, paceGate);
                }
            }
            catch (Exception ex)
            {
                // ACCESS_LOST and friends -> first try a quick recovery of the source (transient case).
                Log("Capture source lost (" + ex.Message + ") → recovering.");
                if (!TryRecoverCapture(capture))
                {
                    // If it stays dead (device lost, cross-adapter) -> do NOT keep spinning;
                    // end the session so the supervisor rebuilds the whole chain.
                    Log("Duplication recovery failed → fully reinitializing the render pipeline.");
                    sessionResult = SessionResult.Lost;
                    break;
                }
                continue;  // fresh duplication -> acquire cleanly on the next pass
            }

            // Only draw when there is something new to draw. TryAcquire returns false on a
            // timeout, which is what a static source produces, and re-rendering an identical
            // frame costs full GPU time for no visible difference - the capture card keeps
            // scanning out the last frame presented either way.
            //
            // Two things still ask for a draw with no new frame behind it:
            //   * redrawNeeded - the first frame of a session, or a live setting that has to
            //     become visible even though the source is static. One-off, never held back.
            //   * a keep-alive - idle_skip switched off. Repeating, so the rate limit governs
            //     it exactly as it governs real frames. It did not between v1.8.0 and v1.16.0,
            //     and the result was a loop that presented on every pass: 451 fps against a
            //     60 fps setting, every one of them a real draw and present.
            bool mustDraw = redrawNeeded;
            bool keepAlive = !newFrame && !mustDraw && !cfg.IdleSkip && meter.TakeIdle();

            if (costReportAt > 0 && tick >= costReportAt)
            {
                costReportAt = 0;
                double shown = meter.MeasuredFps;
                if (shown >= 1 && capture.Width > 0)
                {
                    // Copies, not presents: a keep-alive redraw presents the texture that is
                    // already there and copies nothing, so counting presents overstated this.
                    double copies = Math.Min(shown, meter.SourceFps > 0 ? meter.SourceFps : shown);
                    // Every presented frame is one full-size copy out of the source, plus the
                    // shader reading it again. The copy is the part that scales with the
                    // source's resolution and pixel format.
                    double bytes = (double)capture.Width * capture.Height * (capture.BufferIsLinear ? 8 : 4);
                    Log($"Capture cost: {capture.Width}x{capture.Height} "
                      + $"{(capture.BufferIsLinear ? "FP16" : "8-bit")}, {copies:0.#} frames "
                      + $"copied per second = about {bytes * copies / 1048576.0:0} MB/s on the "
                      + $"render GPU before the shader reads it back. Presenting {shown:0.#} fps; "
                      + $"source is producing {meter.SourceFps:0.#} fps.");
                }
            }

            // Back off while nothing is arriving, and snap back the moment it does.
            if (newFrame) waitMs = WaitMinMs;
            else waitMs = Math.Min(cfg.IdleSkip ? WaitMaxIdleMs : WaitMaxFeedMs, waitMs * 2);

            if (capture.Srv != null && (newFrame || mustDraw || keepAlive))
            {
                redrawNeeded = false;
                if (pump != null) lock (gpuLock) { renderer.Render(capture, cfg); }
                else renderer.Render(capture, cfg);
                // Deliberately outside the lock: this is the call that blocks, and leaving it
                // unguarded is what lets the capture thread work during it.
                renderer.Present(presentMode);
                meter.MarkPresented();
                Interlocked.Exchange(ref _fpsMilli, (long)Math.Round(meter.MeasuredFps * 1000.0));
                Interlocked.Exchange(ref _lastPresentTick, Environment.TickCount64);
                framesRendered++;
            }
        }

        Log(sessionResult == SessionResult.Lost
            ? "Render session lost; cleaning up for reinitialization."
            : "Rendering stopped; cleaning up.");
        if (keepAwakeOn) KeepAwakeEnd();
        // Stop the capture thread BEFORE anything it touches is disposed.
        // Markers through the teardown. A render thread that fails to shut down holds the
        // screen capture and blocks every later start, so when one hangs the only question
        // that matters is WHERE - and the answer should be in the log rather than guessed at.
        Log("Session ending: stopping the capture thread...");
        try { pump?.Dispose(); } catch { }

        // Zero the FPS readout so the GUI does not hold a dead session's value.
        meter.Reset();
        Interlocked.Exchange(ref _fpsMilli, 0);
        Interlocked.Exchange(ref _lastPresentTick, 0);
        RenderAdapter = "";
        Log("Session ending: releasing the capture and the swap chain...");
        window.DisableCursorBlock();
        capture.Dispose();
        renderer.Dispose();
        window.Destroy();                          // AFTER the swap chain is disposed: the HWND is no longer referenced
        Log("Session ending: releasing the device.");
        context.Dispose();
        device.Dispose();
        foreach (var disp in displays) disp.Output.Dispose();
        foreach (var ad in adapters) ad.Dispose();
        factory.Dispose();
        return (sessionResult, framesRendered);
    }

    /// <summary>Plain text for the log: what the present is doing right now.</summary>
    private static string PresentModeLabel(string presentMode) => presentMode switch
    {
        "vsync30" => "vsync, held to 30 fps",
        _         => "vsync, held to 60 fps",
    };

    private DateTime SafeWriteTime()
    {
        try { return File.GetLastWriteTimeUtc(ConfigPath); } catch { return DateTime.MinValue; }
    }

    // -- Hold off sleep and display power-off while mirroring ---------------
    // Like a video player: ES_DISPLAY_REQUIRED keeps the screen on, ES_SYSTEM_REQUIRED stops the
    // machine going to sleep. ES_CONTINUOUS makes the state persist until we take it back (on the
    // SAME thread). If the thread ends, the state falls back automatically, so a stopped or
    // crashed mirror never blocks sleep.
    [Flags]
    private enum ExecutionState : uint
    {
        Continuous = 0x80000000,
        SystemRequired = 0x00000001,
        DisplayRequired = 0x00000002,
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern ExecutionState SetThreadExecutionState(ExecutionState esFlags);

    // Window rectangle (for HDR detection in window capture mode: which monitor is it on?).
    [StructLayout(LayoutKind.Sequential)]
    private struct RECT { public int Left, Top, Right, Bottom; }

    [DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr hWnd, out RECT lpRect);

    private void KeepAwakeBegin()
    {
        var r = SetThreadExecutionState(
            ExecutionState.Continuous | ExecutionState.SystemRequired | ExecutionState.DisplayRequired);
        Log(r == 0 ? "WARN: Failed to prevent system sleep (SetThreadExecutionState)."
                   : "System sleep and display shutdown prevented (mirroring is active).");
    }

    private void KeepAwakeEnd()
    {
        // ES_CONTINUOUS alone = withdraw the requests and allow normal power behaviour again.
        SetThreadExecutionState(ExecutionState.Continuous);
        Log("System sleep prevention released.");
    }

    // -- Display enumeration without a running render (GUI drop-downs) --
    public static List<DisplayInfo> EnumerateDisplays()
    {
        var result = new List<DisplayInfo>();
        var meta = MonitorNames.GetMonitorMeta();  // \\.\DISPLAYx -> {Friendly, DevicePath}
        IDXGIFactory2? factory = null;
        try
        {
            factory = CreateDXGIFactory2<IDXGIFactory2>(false);
            for (uint a = 0; ; a++)
            {
                if (factory.EnumAdapters1(a, out IDXGIAdapter1? ad).Failure || ad is null) break;
                string adName = ad.Description1.Description;
                for (uint o = 0; ; o++)
                {
                    if (ad.EnumOutputs(o, out IDXGIOutput? outp).Failure || outp is null) break;
                    var o6 = outp.QueryInterface<IDXGIOutput6>();
                    var d = o6.Description1;
                    bool hdr = d.ColorSpace == ColorSpaceType.RgbFullG2084NoneP2020
                            || d.ColorSpace == ColorSpaceType.RgbFullG10NoneP709;
                    var dc = d.DesktopCoordinates;
                    meta.TryGetValue(d.DeviceName, out var mm);
                    string friendlyName = mm.Friendly ?? "";
                    result.Add(new DisplayInfo
                    {
                        Index = result.Count,
                        Name = d.DeviceName,
                        Friendly = friendlyName,
                        Key = MakeKey(mm.DevicePath ?? "", friendlyName, d.DeviceName),
                        Resolution = $"{dc.Right - dc.Left}x{dc.Bottom - dc.Top}",
                        RefreshHz = MonitorNames.GetRefreshHz(d.DeviceName),
                        Hdr = hdr,
                        Adapter = adName,
                        Left = dc.Left, Top = dc.Top, Right = dc.Right, Bottom = dc.Bottom,
                    });
                    o6.Dispose();
                    outp.Dispose();
                }
                ad.Dispose();
            }
        }
        catch { /* empty list = no displays could be determined */ }
        finally { factory?.Dispose(); }
        return result;
    }
}
