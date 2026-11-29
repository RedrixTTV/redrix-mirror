using Vortice.Direct3D11;

namespace RedrixMirror;

/// <summary>
/// Runs the capture on its own thread (multi_threaded), so that grabbing the next frame from
/// the source overlaps with presenting the previous one instead of queueing behind it.
///
/// What this can and cannot do, plainly:
///
///   * It does NOT reduce CPU. The same work happens; it happens on two threads instead of
///     one, plus the cost of handing frames between them. Total CPU goes very slightly UP.
///   * What it can buy is overlap. In the single-threaded loop the thread waits for a source
///     frame, copies it, draws, and then presents - and while it is in the present it is not
///     waiting on the source, so a frame arriving in that window is only picked up afterwards.
///     Splitting the two means the capture is already waiting while the present is in flight.
///   * That is worth something because the present blocks: both present modes use a sync
///     interval of 1, so there is always something to overlap with.
///   * Pinned to one CPU it can only lose: two runnable threads on one core cannot overlap,
///     they can only take turns and pay for the context switches. Hence the mutual exclusion
///     with cpu_affinity, resolved in MirrorConfig.ResolveMultiThreaded.
///
/// Thread safety: the D3D11 device is deliberately NOT created with
/// D3D11_CREATE_DEVICE_SINGLETHREADED, so the runtime serialises calls on the immediate
/// context itself. The lock here is for ordering rather than safety - it keeps a copy of the
/// next frame from being recorded in the middle of recording the draw of the current one.
/// Present is deliberately OUTSIDE that lock: it is the part that blocks, and letting the
/// capture run during it is the entire point of this class.
/// </summary>
internal sealed class CapturePump : IDisposable
{
    private readonly ICaptureSource _capture;
    private readonly ID3D11DeviceContext _ctx;
    private readonly Func<bool> _gate;
    private readonly object _gpuLock;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _frameReady = new(false, 0);

    private volatile bool _stop;
    private volatile Exception? _error;
    private int _pending;

    /// <summary>Set when the capture thread hit something the render thread has to act on.</summary>
    public Exception? Error => _error;

    public CapturePump(ICaptureSource capture, ID3D11DeviceContext ctx, Func<bool> gate,
                       object gpuLock, ThreadPriority priority)
    {
        _capture = capture;
        _ctx = ctx;
        _gate = gate;
        _gpuLock = gpuLock;
        _thread = new Thread(Run)
        {
            IsBackground = true,
            Name = "MirrorCapture",
            Priority = priority,
        };
        _thread.Start();
    }

    /// <summary>
    /// Wait for the capture thread to report a new frame. Returns false on a timeout, which
    /// is what a static source produces, and the caller treats exactly as it does a timeout
    /// from the single-threaded path.
    /// </summary>
    public bool WaitForFrame(int timeoutMs)
    {
        if (!_frameReady.Wait(timeoutMs < 1 ? 1 : timeoutMs)) return false;
        _frameReady.Reset();
        return Interlocked.Exchange(ref _pending, 0) > 0;
    }

    private void Run()
    {
        // The same back-off as the single-threaded loop: short while frames are arriving, so a
        // stop is prompt, stretching out while the source is quiet so a static desktop is not
        // woken twenty times a second for nothing.
        const int WaitMinMs = 16, WaitMaxMs = 250;
        int waitMs = WaitMinMs;

        while (!_stop)
        {
            bool got;
            try
            {
                lock (_gpuLock) { got = _capture.TryAcquire(_ctx, waitMs, _gate); }
            }
            catch (Exception ex)
            {
                // Hand it to the render thread rather than dealing with it here: recovery
                // rebuilds the capture, and that has to happen where the session is owned.
                _error = ex;
                _frameReady.Set();
                return;
            }

            if (got)
            {
                waitMs = WaitMinMs;
                Interlocked.Exchange(ref _pending, 1);
                _frameReady.Set();
            }
            else
            {
                waitMs = Math.Min(WaitMaxMs, waitMs * 2);
            }
        }
    }

    public void Dispose()
    {
        _stop = true;
        // The thread may be inside a capture wait of up to a quarter of a second; give it
        // comfortably longer than that before giving up on a clean exit.
        try { if (_thread.IsAlive) _thread.Join(1500); } catch { }
        try { _frameReady.Dispose(); } catch { }
    }
}
