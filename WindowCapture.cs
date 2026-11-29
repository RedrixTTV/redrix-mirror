using System.Runtime.InteropServices;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Foundation.Metadata;
using Windows.Graphics;
using Windows.Graphics.Capture;
using Windows.Graphics.DirectX;
using Windows.Graphics.DirectX.Direct3D11;
using WinRT;

namespace RedrixMirror;

/// <summary>
/// Capture of ONE window / full-screen application via <b>Windows.Graphics.Capture</b> (WGC) -
/// the same OS API that OBS' "Window Capture (Windows 10 1903+)" uses. Unlike OBS' "Game
/// Capture", NOTHING is injected into the game process (no anti-cheat risk, no elevation
/// problems): WGC pulls the picture out of the DWM compositor. That also makes it robust
/// across GPUs - exactly the cross-adapter case where OBS' game capture often stayed black.
///
/// Frames arrive as an R16G16B16A16_Float texture, identical to the duplication path, so it
/// plugs in as an <see cref="ICaptureSource"/> with no pipeline change in the renderer or engine.
///
/// Security property: ONLY the window's content is mirrored - tab away and the app keeps
/// running in the background and the stream keeps showing it, NOT your desktop.
/// </summary>
public sealed class WindowCapture : ICaptureSource
{
    private readonly ID3D11Device _device;
    private readonly IDirect3DDevice _d3dDevice;   // WinRT view of the same D3D11 device
    private readonly GraphicsCaptureItem _item;

    private Direct3D11CaptureFramePool? _framePool;
    private GraphicsCaptureSession? _session;
    private ID3D11Texture2D? _copyTex;
    private ID3D11ShaderResourceView? _srv;

    private int _poolW, _poolH;
    private readonly bool _fp16;

    /// <summary>The pool's pixel format, fixed for the life of this capture.</summary>
    private DirectXPixelFormat PoolFormat =>
        _fp16 ? DirectXPixelFormat.R16G16B16A16Float : DirectXPixelFormat.B8G8R8A8UIntNormalized;
    private volatile bool _sourceLost;   // window closed (Closed event)
    private bool _showCursor;

    // The rate the mirror presents at, which the capture throttle is derived from. Kept so a
    // live switch between vsync60 and vsync30 can move the throttle with it.
    private int _presentHz;

    /// <summary>What the capture throttle did, for the log. Set on every session start.</summary>
    public string ThrottleNote { get; private set; } = "";

    /// <summary>Where the tight limit reports what it measured and when it backs off.</summary>
    public Action<string>? Log { get; set; }

    // -- Tight capture limit (opt-in) --------------------------------------------------------
    // Read on the capture thread, written on the render thread: the flag is volatile and the
    // rest of the state is only touched under _limitLock.
    private volatile bool _tight;
    private bool _throttleAvailable;
    private readonly object _limitLock = new();

    private enum LimitState { Safe, Probe, Tight }
    private LimitState _limitState = LimitState.Safe;
    private long _stateSinceMs, _nextProbeMs;
    private double _lastDeliveryMs = -1;
    private double _chosenMs;

    // Fixed buffers, so measuring costs no allocation per frame.
    private readonly double[] _probeGaps = new double[512];
    private int _probeCount;
    private readonly double[] _recentTimes = new double[256];
    private int _recentHead, _recentCount;

    private long _backoffWindowMs;
    private int _backoffsInWindow;
    private long _lastLongGapMs = long.MinValue / 2;

    private const double ProbeIntervalMs = 1.0;   // below 1 ms the property misbehaves on some builds
    private const int ProbeDurationMs = 250;
    private const int ReprobeEveryMs = 10000;     // while tightened: follow the game's pace
    private const int ReprobeNoRoomMs = 30000;    // nothing to gain last time: measure less often
    private const double Headroom = 1.10;         // deliver at least 10% above the output rate

    private double SafeIntervalMs => 1000.0 / _presentHz / 2.0;

    // Signalled by the frame pool's FrameArrived callback (the pool is free-threaded, so that
    // runs on a thread-pool thread). It is what lets TryAcquire BLOCK until there is something
    // to do: WGC has no blocking "next frame" call of its own, and TryGetNextFrame returns null
    // straight away when the queue is empty. Without this the render loop polls it as fast as
    // the CPU allows - a core at 100% to find out, millions of times a second, that the picture
    // has not changed.
    // spinCount 0: the default spins for a few microseconds before dropping into the kernel,
    // which is a sensible bet for a lock held nanoseconds and a pointless one for a wait that
    // lasts whole milliseconds. Straight to the kernel wait, zero CPU.
    private readonly ManualResetEventSlim _frameReady = new(false, 0);

    public int Width { get; private set; }
    public int Height { get; private set; }
    public bool InputIsHdr { get; }
    public ID3D11ShaderResourceView? Srv => _srv;

    // FP16 is linear scRGB; the 8-bit pool format is the desktop's own, sRGB encoded.
    public bool BufferIsLinear => _fp16;

    // Window capture already bakes the cursor into the frame (when enabled), so the renderer's
    // separate cursor pass is not used here (always "not visible"). Control runs through the WGC session.
    public bool CursorVisible => false;
    public int CursorX => 0;
    public int CursorY => 0;
    public int CursorW => 0;
    public int CursorH => 0;
    public ID3D11ShaderResourceView? CursorSrv => null;

    public WindowCapture(ID3D11Device device, IntPtr hwnd, bool inputIsHdr, bool showCursor,
                         string formatPref = "auto", int presentHz = 60, bool tightLimit = false)
    {
        _device = device;
        _presentHz = presentHz > 0 ? presentHz : 60;
        _tight = tightLimit;
        InputIsHdr = inputIsHdr;
        // FP16 only earns its keep when the source actually has values above white. Everywhere
        // else it is double the bytes for nothing - and with a window source those bytes can be
        // crossing a PCIe bus twice a frame, so "for nothing" is expensive here in a way it is
        // not for a monitor source rendered on the same GPU.
        _fp16 = formatPref == "fp16" || inputIsHdr;
        _showCursor = showCursor;
        _d3dDevice = CreateDirect3DDevice(device);
        _item = CreateItemForWindow(hwnd);
        // Wake the render thread at once when the window goes, rather than leaving it to
        // serve out a full capture timeout first.
        _item.Closed += (_, _) => { _sourceLost = true; try { _frameReady.Set(); } catch { } };
        StartSession();
    }

    private void StartSession()
    {
        var size = _item.Size;
        _poolW = size.Width > 0 ? size.Width : 1;
        _poolH = size.Height > 0 ? size.Height : 1;
        if (Width == 0) { Width = _poolW; Height = _poolH; }   // provisional size until the first frame
        _framePool = Direct3D11CaptureFramePool.CreateFreeThreaded(
            _d3dDevice, PoolFormat, 2, new SizeInt32 { Width = _poolW, Height = _poolH });
        _framePool.FrameArrived += OnFrameArrived;
        _session = _framePool.CreateCaptureSession(_item);
        _session.IsCursorCaptureEnabled = _showCursor;
        TryDisableBorder(_session);
        ApplyThrottle(_session);
        _session.StartCapture();
    }

    private void OnFrameArrived(Direct3D11CaptureFramePool sender, object args) => _frameReady.Set();

    private void StopSession()
    {
        try { if (_framePool != null) _framePool.FrameArrived -= OnFrameArrived; } catch { }
        try { _session?.Dispose(); } catch { /* already closed */ }
        try { _framePool?.Dispose(); } catch { }
        // Let anything blocked in TryAcquire out, rather than making it serve its full timeout
        // against a pool that no longer exists.
        try { _frameReady.Set(); } catch { }
        _session = null;
        _framePool = null;
    }

    /// <summary>Switch off the yellow WGC capture border where the API knows it (Win11, build 22000+).
    /// On Windows 10 the property does not exist, so the border stays - cosmetic, not an error.</summary>
    private static void TryDisableBorder(GraphicsCaptureSession session)
    {
        try
        {
            if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)
                && ApiInformation.IsPropertyPresent(
                    "Windows.Graphics.Capture.GraphicsCaptureSession", "IsBorderRequired"))
                session.IsBorderRequired = false;
        }
        catch { /* not critical - the border just stays visible */ }
    }

    /// <summary>
    /// Stop Windows handing over more frames than the mirror can use.
    ///
    /// Without this, WGC delivers every frame the game presents - 150 or 240 a second - and with
    /// the render device on another GPU each delivery is a full frame (about 30 MB at 1440p HDR)
    /// copied off the game's GPU and across the bus. The pacer then throws three of every four
    /// away, but only after the game's GPU has already paid for moving them. MinUpdateInterval
    /// (Windows 11 24H2, build 26100) moves that decision to before the copy.
    ///
    /// The interval is HALF the output period, not the whole of it, and that is deliberate.
    /// Capture can only hand over frames the game actually drew, so a throttle set to the full
    /// period gets rounded up to a whole number of game frames: a game at 100 fps under a
    /// 16.7 ms throttle would be delivered every second frame, 50 a second, and a 60 fps
    /// mirror would starve and judder. At half the period the delivered rate can never fall
    /// below the output rate for any game running at or above it - the worst case rounds
    /// down to exactly 60 - while a game at 240 fps still sends half as many frames across.
    /// Less saving than the aggressive setting, but a saving that can never cost a frame.
    /// </summary>
    private void ApplyThrottle(GraphicsCaptureSession session)
    {
        lock (_limitLock)
        {
            _throttleAvailable = false;
            _limitState = LimitState.Safe;
            _lastDeliveryMs = -1;
            _recentCount = _recentHead = 0;
            try
            {
                if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100)
                    || !ApiInformation.IsPropertyPresent(
                        "Windows.Graphics.Capture.GraphicsCaptureSession", "MinUpdateInterval"))
                {
                    ThrottleNote = "Capture throttle unavailable on this Windows build (it needs "
                                 + "Windows 11 24H2, build 26100): every frame the game draws is "
                                 + "still handed over, and the pacer drops the extras after the copy."
                                 + (_tight ? " The tight capture limit needs it too, so it is off." : "");
                    return;
                }
                double ms = SafeIntervalMs;
                session.MinUpdateInterval = TimeSpan.FromMilliseconds(ms);
                _throttleAvailable = true;
                _chosenMs = ms;
                // The tight limit starts from the safe one and measures its way down. The first
                // measurement waits a second, so it is taken from a session already delivering.
                _nextProbeMs = _tight ? Environment.TickCount64 + 1000 : long.MaxValue;
                ThrottleNote = $"Capture throttled: Windows hands over at most one frame every "
                             + $"{ms:0.0} ms (~{1000.0 / ms:0}/s, twice the {_presentHz} fps output), "
                             + "so a fast game no longer has every frame copied off its GPU."
                             + (_tight ? " Tight capture limit on: measuring the game's delivery "
                                       + "to tighten it further." : "");
            }
            catch (Exception ex)
            {
                ThrottleNote = "Capture throttle could not be set (" + ex.Message + "); capture "
                             + "continues unthrottled.";
            }
        }
    }

    private bool SetInterval(double ms)
    {
        var s = _session;
        if (s == null || !_throttleAvailable) return false;
        try { s.MinUpdateInterval = TimeSpan.FromMilliseconds(ms); return true; }
        catch { _throttleAvailable = false; return false; }
    }

    /// <summary>
    /// The tight limit, fed one timestamp per delivered frame (before the pacer, so it sees
    /// everything Windows hands over). Called under _limitLock.
    ///
    /// Nothing here assumes HOW Windows rounds the limit - to whole game frames, or to whole
    /// monitor refreshes; the evidence goes both ways. It measures instead. Every ten seconds
    /// the limit is lifted for a quarter of a second and the gap between deliveries is
    /// recorded: that gap is the step the limit gets rounded in, whatever causes it. The
    /// limit is then set so deliveries land every k steps, with k the largest that still
    /// keeps 10% above the output rate, and if delivery ever falls below the output rate the
    /// safe limit comes straight back.
    /// </summary>
    private void TrackDelivery(double tMs)
    {
        if (!_throttleAvailable) return;
        long now = Environment.TickCount64;
        double gap = _lastDeliveryMs >= 0 ? tMs - _lastDeliveryMs : -1;
        _lastDeliveryMs = tMs;

        // A pause (menu, alt-tab, loading) is not a slowdown. Start the rate check afresh
        // rather than reading the silence as starvation the moment frames resume.
        if (gap > 250)
        {
            _recentCount = _recentHead = 0;
            _stateSinceMs = now;
            gap = -1;   // a pause is not a late frame either
        }

        switch (_limitState)
        {
            case LimitState.Probe:
                if (gap > 0 && _probeCount < _probeGaps.Length) _probeGaps[_probeCount++] = gap;
                if (now - _stateSinceMs >= ProbeDurationMs) FinishProbe(now);
                break;

            case LimitState.Tight:
                // A healthy AVERAGE is not enough: uneven frame times (VRR, a busy scene) can
                // keep the rate up while single gaps run past a whole output frame, and each of
                // those is a repeated frame on the capture card. Two in two seconds and the
                // limit is too tight for this game, whatever the average says.
                if (gap > 1000.0 / _presentHz)
                {
                    if (now - _lastLongGapMs <= 2000) { Backoff(now, -1); break; }
                    _lastLongGapMs = now;
                }
                _recentTimes[_recentHead] = tMs;
                _recentHead = (_recentHead + 1) % _recentTimes.Length;
                if (_recentCount < _recentTimes.Length) _recentCount++;
                if (now - _stateSinceMs >= 500)
                {
                    int n = 0;
                    for (int i = 0; i < _recentCount; i++)
                        if (_recentTimes[i] > tMs - 500.0) n++;
                    // Fewer than half the output rate's frames in half a second = delivery is
                    // below the output rate, and the mirror is about to repeat frames.
                    if (n < _presentHz / 2) { Backoff(now, n * 2); break; }
                }
                if (now >= _nextProbeMs) StartProbe(now);
                break;

            default:
                if (now >= _nextProbeMs) StartProbe(now);
                break;
        }
    }

    private void StartProbe(long now)
    {
        if (!SetInterval(ProbeIntervalMs)) return;
        _limitState = LimitState.Probe;
        _stateSinceMs = now;
        _probeCount = 0;
        _lastDeliveryMs = -1;   // the first gap would straddle the change of limit
    }

    private void FinishProbe(long now)
    {
        double safeMs = SafeIntervalMs;
        double chosen = safeMs;
        double step = 0;

        if (_probeCount >= 8)
        {
            Array.Sort(_probeGaps, 0, _probeCount);
            double median = _probeGaps[_probeCount / 2];
            // k is sized from the SLOW end of the measured gaps, not the median, so a game
            // whose frame times wander (VRR, a busy scene) is planned for its long frames.
            // The 97th percentile, close to the slowest: planning for the 90th still let
            // uneven frame times through in simulation, one stutter every few seconds.
            double slow = _probeGaps[Math.Min(_probeCount - 1, (int)(_probeCount * 0.97))];
            int k = (int)Math.Floor(1000.0 / (_presentHz * slow * Headroom));
            if (k >= 1) chosen = Math.Max(safeMs, (k - 0.5) * median);
            step = median;

            // A limit only counts as tighter if it rounds to fewer deliveries. Otherwise it
            // gains nothing and still pays for measuring every ten seconds.
            if (Expected(chosen, median) >= Expected(safeMs, median) - 0.5) chosen = safeMs;
        }

        SetInterval(chosen);
        _limitState = chosen > safeMs + 0.01 ? LimitState.Tight : LimitState.Safe;
        _stateSinceMs = now;
        _recentCount = _recentHead = 0;
        _lastDeliveryMs = -1;
        _lastLongGapMs = long.MinValue / 2;
        _nextProbeMs = now + (_limitState == LimitState.Tight ? ReprobeEveryMs : ReprobeNoRoomMs);

        if (Math.Abs(chosen - _chosenMs) > 0.05)
        {
            string msg = step <= 0
                ? "Tight capture limit: too few frames to measure - keeping the safe limit."
                : _limitState == LimitState.Tight
                    ? $"Tight capture limit: delivery step {step:0.00} ms (~{1000.0 / step:0}/s) -> "
                    + $"limit {chosen:0.0} ms, about {1000.0 / (Math.Ceiling(chosen / step) * step):0} "
                    + $"frames/s handed over for a {_presentHz} fps output."
                    : $"Tight capture limit: delivery step {step:0.00} ms (~{1000.0 / step:0}/s) leaves no "
                    + "room below the safe limit - keeping it, and measuring again in 30 s. It "
                    + "tightens when the game runs at roughly three times the output rate or more.";
            Log?.Invoke(msg);
        }
        _chosenMs = chosen;
    }

    /// <summary>Deliveries per second a limit rounds to, given the step Windows rounds in.</summary>
    private static double Expected(double limitMs, double stepMs)
        => 1000.0 / (Math.Max(1.0, Math.Ceiling(limitMs / stepMs - 1e-9)) * stepMs);

    /// <summary>rate &lt; 0 means the back-off came from long gaps rather than a low average.</summary>
    private void Backoff(long now, int rate)
    {
        SetInterval(SafeIntervalMs);
        _limitState = LimitState.Safe;
        _chosenMs = SafeIntervalMs;
        _recentCount = _recentHead = 0;

        // One back-off is a game slowing down; two in a minute is a game that keeps changing
        // pace, and probing it again every few seconds would just stutter in a loop.
        if (now - _backoffWindowMs > 60000) { _backoffWindowMs = now; _backoffsInWindow = 0; }
        _backoffsInWindow++;
        int hold = _backoffsInWindow >= 2 ? 60000 : 3000;
        _nextProbeMs = now + hold;
        _lastLongGapMs = long.MinValue / 2;
        Log?.Invoke((rate >= 0
                      ? $"Tight capture limit: delivery fell to ~{rate}/s, below the {_presentHz} fps "
                      + "output (the game slowed down, most likely)"
                      : "Tight capture limit: two gaps longer than an output frame within two "
                      + "seconds (uneven frame times, most likely)")
                  + $" - back to the safe limit, measuring again in {hold / 1000} s.");
    }

    public bool TryAcquire(ID3D11DeviceContext ctx, int timeoutMs = 16, Func<bool>? shouldCopy = null)
    {
        if (_sourceLost)
            throw new InvalidOperationException("The capture window was closed");

        var pool = _framePool;
        if (pool is null) return false;

        using var frame = NextFrameBlocking(pool, timeoutMs);
        if (frame is null) return false; // nothing arrived within the timeout (not an error)

        // Before the pacer: the tight limit has to see every frame Windows hands over, not
        // just the ones that get drawn.
        if (_tight)
            lock (_limitLock) TrackDelivery(frame.SystemRelativeTime.TotalMilliseconds);

        // Let the pacer drop this one before any GPU work is spent on it. The frame is still
        // disposed on the way out, which is what returns its buffer to the pool.
        if (shouldCopy != null && !shouldCopy()) return false;

        using var surface = frame.Surface;
        using var tex = GetTextureFromSurface(surface);
        var desc = tex.Description;

        EnsureTarget(desc);
        ctx.CopyResource(_copyTex!, tex);
        Width = (int)desc.Width;
        Height = (int)desc.Height;

        // Window size changed -> follow it for the FOLLOWING frames (this frame is already copied).
        var content = frame.ContentSize;
        if (content.Width > 0 && content.Height > 0 && (content.Width != _poolW || content.Height != _poolH))
        {
            _poolW = content.Width; _poolH = content.Height;
            try { pool.Recreate(_d3dDevice, PoolFormat, 2, content); } catch { /* try again on the next frame */ }
        }
        return true;
    }

    /// <summary>
    /// Wait for the next frame in the pool, up to the timeout. The reset-then-recheck order
    /// matters: a frame that arrives between the first peek and the reset would otherwise have
    /// its signal cleared and be waited for all over again, which at 60 Hz is a visible hitch
    /// every time it happens.
    /// </summary>
    private Direct3D11CaptureFrame? NextFrameBlocking(Direct3D11CaptureFramePool pool, int timeoutMs)
    {
        var frame = pool.TryGetNextFrame();
        if (frame != null) return frame;

        _frameReady.Reset();
        frame = pool.TryGetNextFrame();
        if (frame != null) return frame;

        if (!_frameReady.Wait(timeoutMs < 1 ? 1 : timeoutMs)) return null;
        return pool.TryGetNextFrame();
    }

    /// <summary>Set the session and frame pool up again on the same window (transient errors).
    /// If the window is closed, return false: the supervisor does a full reinit, which resolves
    /// the selection again and then stops cleanly with "window not found" rather than spinning on.</summary>
    public bool Recover()
    {
        if (_sourceLost) return false;
        try
        {
            StopSession();
            StartSession();
            return true;
        }
        catch
        {
            StopSession();
            return false;
        }
    }

    /// <summary>No-op: the HDR state here comes from the monitor the window was on AT START
    /// (the window choice is a structural parameter anyway). Move the window to a monitor with a
    /// different HDR state and a render restart is needed. Monitor capture follows this live.</summary>
    public void RefreshSourceState() { }

    /// <summary>Apply live config: switch the WGC session's cursor capture without a restart.</summary>
    public void ApplyLiveConfig(MirrorConfig cfg)
    {
        // The throttle follows the present rate. Left behind on a switch from vsync30 to
        // vsync60 it would cap delivery at 60/s against a 60 fps output - no headroom at all.
        int hz = cfg.ResolvePresentHz();
        bool tight = cfg.CaptureLimitTight;
        if (hz != _presentHz || tight != _tight)
        {
            _presentHz = hz;
            _tight = tight;
            if (_session != null)
            {
                ApplyThrottle(_session);
                Log?.Invoke(ThrottleNote);
            }
        }

        if (cfg.ShowCursor == _showCursor) return;
        _showCursor = cfg.ShowCursor;
        try { if (_session != null) _session.IsCursorCaptureEnabled = _showCursor; } catch { }
    }

    private void EnsureTarget(Texture2DDescription src)
    {
        if (_copyTex != null && _copyTex.Description.Width == src.Width && _copyTex.Description.Height == src.Height)
            return;

        _srv?.Dispose();
        _copyTex?.Dispose();

        var desc = src;
        desc.BindFlags = BindFlags.ShaderResource;
        desc.Usage = ResourceUsage.Default;
        desc.CPUAccessFlags = CpuAccessFlags.None;
        desc.MiscFlags = ResourceOptionFlags.None;
        _copyTex = _device.CreateTexture2D(desc);
        _srv = _device.CreateShaderResourceView(_copyTex);
    }

    public void Dispose()
    {
        StopSession();
        _frameReady.Dispose();
        _srv?.Dispose();
        _copyTex?.Dispose();
        // _d3dDevice (the WinRT wrapper) and _item are released by the GC/CsWinRT; the actual
        // ID3D11Device belongs to the engine, which disposes it itself.
        (_d3dDevice as IDisposable)?.Dispose();
    }

    // -- WGC / WinRT interop ----------------------------------------------------
    // IID of GraphicsCaptureItem (for the window interop factory call).
    private static readonly Guid GraphicsCaptureItemIid = new("79C3F95B-31F7-4EC2-A464-632EF5D30760");
    // IID of ID3D11Texture2D (to pull the D3D11 texture out of the WGC surface).
    private static readonly Guid ID3D11Texture2DIid = new("6f15aaf2-d208-4e89-9ab4-489535d34f9c");

    [ComImport]
    [System.Runtime.InteropServices.Guid("3628E81B-3CAC-4C60-B7F4-23CE0E0C3356")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IGraphicsCaptureItemInterop
    {
        IntPtr CreateForWindow([In] IntPtr window, [In] ref Guid iid);
        IntPtr CreateForMonitor([In] IntPtr monitor, [In] ref Guid iid);
    }

    [ComImport]
    [System.Runtime.InteropServices.Guid("A9B3D012-3DF2-4EE3-B8D1-8695F457D3C1")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IDirect3DDxgiInterfaceAccess
    {
        IntPtr GetInterface([In] ref Guid iid);
    }

    private static GraphicsCaptureItem CreateItemForWindow(IntPtr hwnd)
    {
        var factory = ActivationFactory.Get("Windows.Graphics.Capture.GraphicsCaptureItem");
        var interop = factory.AsInterface<IGraphicsCaptureItemInterop>();
        Guid iid = GraphicsCaptureItemIid;
        IntPtr abi = interop.CreateForWindow(hwnd, ref iid);
        var item = GraphicsCaptureItem.FromAbi(abi);
        Marshal.Release(abi);
        return item;
    }

    [DllImport("d3d11.dll", EntryPoint = "CreateDirect3D11DeviceFromDXGIDevice", SetLastError = true)]
    private static extern int CreateDirect3D11DeviceFromDXGIDevice(IntPtr dxgiDevice, out IntPtr graphicsDevice);

    private static IDirect3DDevice CreateDirect3DDevice(ID3D11Device d3dDevice)
    {
        using var dxgi = d3dDevice.QueryInterface<IDXGIDevice>();
        int hr = CreateDirect3D11DeviceFromDXGIDevice(dxgi.NativePointer, out IntPtr ptr);
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
        var device = MarshalInterface<IDirect3DDevice>.FromAbi(ptr);
        Marshal.Release(ptr);
        return device;
    }

    private static ID3D11Texture2D GetTextureFromSurface(IDirect3DSurface surface)
    {
        var access = surface.As<IDirect3DDxgiInterfaceAccess>();
        Guid iid = ID3D11Texture2DIid;
        IntPtr p = access.GetInterface(ref iid);
        return new ID3D11Texture2D(p);
    }
}
