using System.Diagnostics;

namespace RedrixMirror;

/// <summary>
/// Measures the source and present rates, and - under vsync only - decides which source
/// frames are presented so the mirror actually runs at the target display's refresh rate.
///
/// That decision should not be necessary. `Present(1)` is supposed to return on the target's
/// vblank, which paces the mirror for free. On a real monitor it does. On a USB capture card,
/// a dummy plug or any other virtual display it frequently does NOT: the present completes
/// immediately and the mirror free-runs at whatever the source produces - measured at 190 to
/// 240 fps against a 60 Hz card, fluctuating, which is the giveaway. A vblank-locked rate is
/// rock steady; a fluctuating one was never locked to anything.
///
/// So under vsync the target's reported refresh rate is enforced here as well, by dropping
/// source frames BEFORE they are copied. Three of every four frames at 240 into 60 then cost
/// no GPU copy, no draw and no present at all - which is the cheapest the mirror can be while
/// still showing everything the sink can display.
///
/// Since v1.14.0 the rate is a fixed 60 or 30 rather than whatever the display reports.
/// Reading it from the display was the right idea and did not survive contact with a USB
/// capture card, which reports a refresh rate it does not pace presents to; 60 and 30 are the
/// rates such a device is built around.
/// </summary>
public sealed class FrameMeter
{
    private readonly Stopwatch _clock = Stopwatch.StartNew();

    // Source arrivals.
    private double _lastArrivalMs;
    private double _sourceIntervalMs;
    private int _arrivalSamples;

    // Pacing (vsync only). 0 = present everything.
    private double _rate;
    private double _nextDueMs;

    // Presents, as an exponential moving average (about a second at 60 fps). Published as
    // milli-fps in a long so other threads can read it atomically: the GUI reads, the render
    // thread writes.
    private double _lastPresentMs;
    private double _emaFps;
    private long _measuredMilliFps;

    /// <summary>Measured present rate in fps (0 = nothing measured yet).</summary>
    public double MeasuredFps => Interlocked.Read(ref _measuredMilliFps) / 1000.0;

    /// <summary>Measured source frame rate in fps (0 = nothing measured yet).</summary>
    public double SourceFps => _sourceIntervalMs > 0.0001 ? 1000.0 / _sourceIntervalMs : 0;

    /// <summary>
    /// The rate to hold the mirror to, in fps: the target display's refresh under vsync, or 0
    /// (present everything) with vsync off. Changing it restarts the schedule.
    /// </summary>
    public void SetRate(double fps)
    {
        double r = fps > 0 ? fps : 0;
        if (Math.Abs(r - _rate) < 0.001) return;
        _rate = r;
        _nextDueMs = 0;
    }

    /// <summary>
    /// Called once per frame arriving from the source, after the wait and before the copy.
    /// Returns false for a frame that should be dropped without any work being spent on it.
    /// </summary>
    public bool TakeFrame()
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        MeasureArrival(now);

        if (!Started(now, out double period)) return true;

        // Two reasons to let a real arrival through regardless of the schedule, and both are
        // about not dropping a frame that had somewhere to go:
        //   * the source rate is not known yet, so any drop would be on a guess;
        //   * the source is already at or below the limit, so there is nothing to trim - and a
        //     limit just under the source rate pays the difference in whole dropped frames,
        //     one doubled frame time every few seconds, which is worse than showing them all.
        if (_arrivalSamples < 8 || (_sourceIntervalMs > 0.0001 && period < _sourceIntervalMs * 1.05))
        {
            _nextDueMs = now + period;
            return true;
        }

        // Present the arriving frame CLOSEST to the due time rather than merely the first one
        // after it. Frames only exist at source instants, so taking the first one past the
        // deadline leaves every present late by up to a whole source interval, and the size of
        // that lateness walks with the phase - visible judder. Half a source interval of
        // tolerance turns "always late by 0..1 frames" into "early or late by half a frame".
        double grain = _sourceIntervalMs > 0.0001 ? Math.Min(_sourceIntervalMs, period) : 0;
        return Schedule(now, period, grain);
    }

    /// <summary>
    /// The same decision for a redraw that is NOT a new arrival - the keep-alive that
    /// idle_skip=false asks for, repeating a frame to keep a fussy capture device fed.
    ///
    /// Deliberately NOT the arrival path. Neither exception above applies to a repeat: there
    /// is no source frame being protected, because there is no source frame - the warm-up
    /// would hold while a static source produced nothing to warm up on, and the stand-aside
    /// would hold whenever the source was slower than the limit. Either one leaves the keep-
    /// alive ungoverned, which means presenting on every pass of the loop, bounded by nothing
    /// but how fast it can spin. That is exactly what happened between v1.8.0 and v1.16.0:
    /// 451 fps measured against a 60 fps setting, every one of them a real draw and present.
    /// </summary>
    public bool TakeIdle()
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        if (!Started(now, out double period)) return true;

        // A quarter of a period LATER than due, not merely due: a repeat should never take a
        // slot that a real frame was about to fill. With a live source and idle_skip off,
        // arrivals then win every slot they turn up for and repeats only cover genuine gaps.
        return Schedule(now, period, -period * 0.5);
    }

    /// <summary>False = present it unconditionally (no limit, or the first frame).</summary>
    private bool Started(double now, out double period)
    {
        period = _rate > 0 ? 1000.0 / _rate : 0;
        if (_rate <= 0) { _nextDueMs = 0; return false; }
        if (_nextDueMs <= 0) { _nextDueMs = now + period; return false; }
        return true;
    }

    private bool Schedule(double now, double period, double grain)
    {
        if (now < _nextDueMs - grain * 0.5) return false;

        _nextDueMs += period;
        // Behind schedule - resync rather than replaying the frames that were missed; a rate
        // limit is an upper bound, not a quota, and a catch-up burst is its own stutter.
        if (_nextDueMs < now) _nextDueMs = now + period;
        return true;
    }

    private void MeasureArrival(double now)
    {
        if (_lastArrivalMs > 0)
        {
            double dt = now - _lastArrivalMs;
            // Ignore absurd gaps: a source that went idle for a second says nothing about the
            // rate it runs at when it is actually producing frames.
            if (dt > 0.0001 && dt < 250.0)
            {
                _sourceIntervalMs = _sourceIntervalMs <= 0 ? dt : _sourceIntervalMs + (dt - _sourceIntervalMs) / 30.0;
                if (_arrivalSamples < 1000) _arrivalSamples++;
            }
        }
        _lastArrivalMs = now;
    }

    /// <summary>
    /// Call right after a frame is actually presented. The measured rate counts presents, not
    /// loop passes: with idle skipping the loop keeps waking while the source is static, and
    /// reporting that as the frame rate would be a lie.
    /// </summary>
    public void MarkPresented()
    {
        double now = _clock.Elapsed.TotalMilliseconds;
        if (_lastPresentMs > 0)
        {
            double dt = now - _lastPresentMs;
            if (dt > 0.0001)
            {
                double inst = 1000.0 / dt;
                // Smoothed over about 60 frames; the first sample sets the starting point, so
                // the readout does not have to crawl up from zero.
                _emaFps = _emaFps <= 0 ? inst : _emaFps + (inst - _emaFps) / 60.0;
                Interlocked.Exchange(ref _measuredMilliFps, (long)Math.Round(_emaFps * 1000.0));
            }
        }
        _lastPresentMs = now;
    }

    /// <summary>Clear the measurements (end of a session) - no readout should hold a dead value.</summary>
    public void Reset()
    {
        _lastPresentMs = 0;
        _lastArrivalMs = 0;
        _sourceIntervalMs = 0;
        _arrivalSamples = 0;
        _nextDueMs = 0;
        _emaFps = 0;
        Interlocked.Exchange(ref _measuredMilliFps, 0);
    }
}
