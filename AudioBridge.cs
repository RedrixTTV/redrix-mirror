using System.Diagnostics;
using System.Runtime.InteropServices;
using static RedrixMirror.Wasapi;

namespace RedrixMirror;

/// <summary>One audio endpoint the mirror can play to.</summary>
public sealed class AudioEndpointInfo
{
    public string Id { get; init; } = "";
    public string Name { get; init; } = "";
    public bool IsDefault { get; init; }
    public override string ToString() => Name;
}

/// <summary>
/// Takes the audio one application is playing and renders it to a second output device -
/// the capture card's HDMI input - without going near the speakers it is already on.
///
/// Why this exists rather than Windows' own "Listen to this device": Listen is a recording
/// feature. It takes an INPUT, which means the audio has already been out of the PC and back
/// in through a DAC and an ADC, carrying whatever that hardware did to it on the way. What
/// gets mirrored is a round trip, not the thing itself.
///
/// This instead taps the application's render stream inside Windows, before any hardware is
/// involved, and plays that to the capture card as a second destination. The application
/// keeps playing to its usual device, untouched and unaware; the capture card gets the same
/// samples, digitally.
///
/// Two capture modes:
///   * process - the audio of one application and its children, by way of
///     ActivateAudioInterfaceAsync on the process-loopback pseudo-device (Windows 10 2004 and
///     later). This is the one that answers "I want the game, not everything".
///   * device  - the whole mix of one output device, by way of ordinary WASAPI loopback. Still
///     captured before the hardware, so still not a round trip, but it is everything that
///     device is playing: notifications, browser, voice chat and all.
///
/// Nothing in here is allowed to take the mirror down with it. Every failure is logged and
/// leaves the picture running.
/// </summary>
public sealed class AudioBridge : IDisposable
{
    private readonly Action<string> _log;
    private Thread? _thread;
    private volatile bool _stop;
    private IntPtr _captureEvent = IntPtr.Zero;

    /// <summary>Human-readable state for the settings window. "" = not running.</summary>
    public string Status { get; private set; } = "";

    public AudioBridge(Action<string> log) { _log = log; }

    public bool IsRunning => _thread is { IsAlive: true };

    // ── Enumeration (for the settings window) ─────────────────────────────

    /// <summary>Every active playback endpoint, the default one marked.</summary>
    public static List<AudioEndpointInfo> ListOutputs()
    {
        var list = new List<AudioEndpointInfo>();
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();

            string defaultId = "";
            if (enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out var def) == 0 && def != null)
            {
                def.GetId(out defaultId);
                Marshal.ReleaseComObject(def);
            }

            if (enumerator.EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, out var coll) != 0 || coll == null)
                return list;

            coll.GetCount(out int n);
            for (int i = 0; i < n; i++)
            {
                if (coll.Item(i, out var dev) != 0 || dev == null) continue;
                try
                {
                    dev.GetId(out string id);
                    list.Add(new AudioEndpointInfo
                    {
                        Id = id,
                        Name = FriendlyName(dev, id),
                        IsDefault = id == defaultId,
                    });
                }
                finally { Marshal.ReleaseComObject(dev); }
            }
            Marshal.ReleaseComObject(coll);
            Marshal.ReleaseComObject(enumerator);
        }
        catch { /* an empty list just means the picker shows nothing */ }
        return list;
    }

    private static string FriendlyName(IMMDevice dev, string fallback)
    {
        try
        {
            if (dev.OpenPropertyStore(0 /* STGM_READ */, out var store) != 0 || store == null) return fallback;
            try
            {
                var key = PKEY_Device_FriendlyName;
                if (store.GetValue(ref key, out var pv) == 0 && pv.vt == VT_LPWSTR && pv.pwszVal != IntPtr.Zero)
                {
                    string s = Marshal.PtrToStringUni(pv.pwszVal) ?? fallback;
                    CoTaskMemFree(pv.pwszVal);
                    return s;
                }
            }
            finally { Marshal.ReleaseComObject(store); }
        }
        catch { }
        return fallback;
    }

    /// <summary>Processes that have a window, which is near enough to "things that make noise".</summary>
    public static List<string> ListProcesses()
    {
        var names = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    if (p.MainWindowHandle != IntPtr.Zero && !string.IsNullOrWhiteSpace(p.ProcessName))
                        names.Add(p.ProcessName);
                }
                catch { }
                finally { p.Dispose(); }
            }
        }
        catch { }
        return names.ToList();
    }

    // ── Lifecycle ─────────────────────────────────────────────────────────

    public void Start(MirrorConfig cfg)
    {
        Stop();
        _stop = false;
        var snapshot = new Settings(cfg);
        _thread = new Thread(() => Run(snapshot))
        {
            IsBackground = true,
            Name = "MirrorAudio",
            // Audio is latency-sensitive in a way the picture is not: a late wake here is an
            // audible gap, where a late frame is at worst a repeat.
            Priority = ThreadPriority.AboveNormal,
        };
        _thread.SetApartmentState(ApartmentState.MTA);   // WASAPI wants MTA
        _thread.Start();
    }

    public void Stop()
    {
        _stop = true;
        var t = _thread;
        _thread = null;
        if (t != null && t.IsAlive && Thread.CurrentThread != t) t.Join(2000);
        Status = "";
    }

    public void Dispose() => Stop();

    /// <summary>The settings are copied at start so a live config edit cannot change them mid-stream.</summary>
    private sealed class Settings
    {
        public readonly bool UseProcess;
        public readonly string ProcessName;
        public readonly bool IncludeTree;
        public readonly string OutputMatch;
        public readonly int LatencyMs;
        public readonly bool PreferFloat;

        public Settings(MirrorConfig c)
        {
            UseProcess = c.ResolveAudioSource() == "process";
            ProcessName = (c.AudioProcess ?? "").Trim();
            IncludeTree = c.AudioIncludeTree;
            OutputMatch = (c.AudioOutput ?? "").Trim();
            LatencyMs = Math.Clamp(c.AudioLatencyMs, 20, 500);
            PreferFloat = c.AudioBits != 16;
        }
    }

    // ── The bridge itself ─────────────────────────────────────────────────

    private void Run(Settings s)
    {
        IntPtr captureFormat = IntPtr.Zero;
        IAudioClient? capClient = null, renClient = null;
        IAudioCaptureClient? capture = null;
        IAudioRenderClient? render = null;
        IMMDeviceEnumerator? enumerator = null;
        IMMDevice? outDev = null;

        try
        {
            enumerator = (IMMDeviceEnumerator)new MMDeviceEnumerator();

            // -- the destination: the capture card ---------------------------
            outDev = FindOutput(enumerator, s.OutputMatch, out string outName);
            if (outDev == null)
            {
                Status = "no output device";
                _log("Audio: no playback device matched \"" + s.OutputMatch + "\" - audio not forwarded.");
                return;
            }

            // -- the source --------------------------------------------------
            if (s.UseProcess)
            {
                uint pid = ResolvePid(s.ProcessName);
                if (pid == 0)
                {
                    Status = "process not running";
                    _log($"Audio: no running process matches \"{s.ProcessName}\" - audio not forwarded. "
                       + "It can be started later; press Restart render once it is running.");
                    return;
                }
                capClient = OpenProcessLoopback(pid, s, out captureFormat);
                if (capClient == null) return;   // OpenProcessLoopback logged why
                _log($"Audio: capturing process \"{s.ProcessName}\" (pid {pid})"
                   + (s.IncludeTree ? " and its children" : "") + ".");
            }
            else
            {
                capClient = OpenDeviceLoopback(enumerator, out captureFormat, out string srcName);
                if (capClient == null) return;
                _log($"Audio: capturing everything played to \"{srcName}\".");
            }

            var fmt = ReadFormat(captureFormat);
            if (fmt.nBlockAlign == 0) { _log("Audio: the capture format has no frame size - giving up."); return; }

            // -- the render client, in the CAPTURE's format ------------------
            // AUTOCONVERTPCM is what makes that legal when the endpoint's own mix format is
            // something else: Windows puts the sample rate and channel conversion in itself,
            // which is a resampler this app then does not have to own or get wrong.
            var iidAudioClient = IID_IAudioClient;
            if (outDev.Activate(ref iidAudioClient, 1 /* CLSCTX_INPROC_SERVER */, IntPtr.Zero, out object ro) != 0)
            {
                _log("Audio: could not open the output device."); return;
            }
            renClient = (IAudioClient)ro;

            long hns = s.LatencyMs * 10000L;
            int hr = renClient.Initialize(AUDCLNT_SHAREMODE_SHARED,
                                          AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | AUDCLNT_STREAMFLAGS_SRC_DEFAULT_QUALITY,
                                          hns, 0, captureFormat, IntPtr.Zero);
            if (hr != 0)
            {
                _log($"Audio: the output device refused {Describe(fmt)} (0x{hr:X8}) - audio not forwarded.");
                return;
            }

            renClient.GetBufferSize(out uint renderFrames);
            var iidRender = IID_IAudioRenderClient;
            if (renClient.GetService(ref iidRender, out object rs) != 0) { _log("Audio: no render service."); return; }
            render = (IAudioRenderClient)rs;

            var iidCapture = IID_IAudioCaptureClient;
            if (capClient.GetService(ref iidCapture, out object cs) != 0) { _log("Audio: no capture service."); return; }
            capture = (IAudioCaptureClient)cs;

            _log($"Audio: {Describe(fmt)} -> \"{outName}\", about {s.LatencyMs} ms of buffer.");
            Status = (s.UseProcess ? s.ProcessName : "device") + " -> " + outName;

            capClient.Start();
            renClient.Start();

            Pump(s, capture, render, renClient, fmt, renderFrames);
        }
        catch (Exception ex)
        {
            Status = "failed";
            _log("Audio: " + ex.Message);
        }
        finally
        {
            try { capClient?.Stop(); } catch { }
            try { renClient?.Stop(); } catch { }
            if (capture != null) try { Marshal.ReleaseComObject(capture); } catch { }
            if (render != null) try { Marshal.ReleaseComObject(render); } catch { }
            if (capClient != null) try { Marshal.ReleaseComObject(capClient); } catch { }
            if (renClient != null) try { Marshal.ReleaseComObject(renClient); } catch { }
            if (outDev != null) try { Marshal.ReleaseComObject(outDev); } catch { }
            if (enumerator != null) try { Marshal.ReleaseComObject(enumerator); } catch { }
            if (captureFormat != IntPtr.Zero) Marshal.FreeHGlobal(captureFormat);
            if (_captureEvent != IntPtr.Zero) { CloseHandle(_captureEvent); _captureEvent = IntPtr.Zero; }
            Status = "";
        }
    }

    /// <summary>
    /// Capture and render on one thread, polling both.
    ///
    /// Polled rather than event-driven on purpose. Event callbacks on a LOOPBACK stream are a
    /// long-standing sharp edge - the event does not fire while the source is silent, so a
    /// paused game stalls the loop - and polling at a few milliseconds against a buffer of
    /// tens costs nothing measurable and has none of that behaviour. One thread also means
    /// the ring between the two needs no lock.
    /// </summary>
    private void Pump(Settings s, IAudioCaptureClient capture, IAudioRenderClient render,
                      IAudioClient renClient, WaveFormatEx fmt, uint renderFrames)
    {
        int frameBytes = fmt.nBlockAlign;
        int ringBytes = Math.Max(frameBytes * 64, (int)(fmt.nAvgBytesPerSec * (s.LatencyMs * 2) / 1000));

        // The ring MUST be a whole number of frames. It wraps with a modulo, so a ring that
        // ends mid-frame splits one across the join and every sample after it lands in the
        // wrong channel - permanently, and audibly, as the stereo image swapping sides.
        ringBytes -= ringBytes % frameBytes;
        var ring = new byte[ringBytes];
        int head = 0, tail = 0, used = 0;

        // Let the buffer fill to about half before starting to play, so the first dropout does
        // not happen immediately: the two clocks have to have somewhere to drift into.
        int prime = ringBytes / 2;
        bool primed = false;
        long dropped = 0, starved = 0;
        long nextReport = Environment.TickCount64 + 30000;

        while (!_stop)
        {
            // -- drain the capture -------------------------------------------
            while (!_stop)
            {
                if (capture.GetNextPacketSize(out uint packetFrames) != 0 || packetFrames == 0) break;
                if (capture.GetBuffer(out IntPtr data, out uint frames, out uint flags, out _, out _) != 0) break;

                int bytes = (int)frames * frameBytes;

                // A packet larger than the whole ring cannot be held. Keep its newest tail
                // and advance past the rest: without this the overflow arithmetic below would
                // discard more than the ring holds and leave `used` negative.
                if (bytes > ringBytes)
                {
                    data += bytes - ringBytes;
                    bytes = ringBytes;
                }

                if (bytes > 0)
                {
                    if (used + bytes > ringBytes)
                    {
                        // Full: the source is running faster than the sink, or the sink
                        // stalled. Drop the OLDEST audio rather than the newest - what is
                        // being mirrored is live, so the recent samples are the ones worth
                        // keeping.
                        int discard = used + bytes - ringBytes;
                        tail = (tail + discard) % ringBytes;
                        used -= discard;
                        dropped += discard;
                    }

                    if ((flags & AUDCLNT_BUFFERFLAGS_SILENT) != 0)
                    {
                        // A silent packet carries no data worth reading; write zeros instead
                        // of whatever the buffer happens to contain.
                        for (int i = 0; i < bytes; i++) { ring[head] = 0; head = (head + 1) % ringBytes; }
                    }
                    else
                    {
                        int first = Math.Min(bytes, ringBytes - head);
                        Marshal.Copy(data, ring, head, first);
                        if (first < bytes) Marshal.Copy(data + first, ring, 0, bytes - first);
                        head = (head + bytes) % ringBytes;
                    }
                    used += bytes;
                }
                capture.ReleaseBuffer(frames);
            }

            if (!primed && used >= prime) primed = true;

            // -- feed the render ---------------------------------------------
            if (renClient.GetCurrentPadding(out uint padding) == 0)
            {
                int freeFrames = (int)renderFrames - (int)padding;

                // A cushion is kept in the device, but only half of it. Filling the device to
                // the brim with silence would make real audio queue up behind that silence,
                // doubling the delay for no benefit; keeping it half full means there is
                // always something playing and never much of it.
                int target = Math.Max(1, (int)renderFrames / 2);

                int writeFrames = primed ? Math.Min(freeFrames, used / frameBytes) : 0;

                if (writeFrames > 0 && render.GetBuffer((uint)writeFrames, out IntPtr dst) == 0)
                {
                    int bytes = writeFrames * frameBytes;
                    int first = Math.Min(bytes, ringBytes - tail);
                    Marshal.Copy(ring, tail, dst, first);
                    if (first < bytes) Marshal.Copy(ring, 0, dst + first, bytes - first);
                    tail = (tail + bytes) % ringBytes;
                    used -= bytes;
                    render.ReleaseBuffer((uint)writeFrames, 0);
                }

                // Top up to the cushion with silence if the real audio did not reach it.
                //
                // This is what handles a capture card whose clock is simply faster than the
                // source's. The card then consumes more than arrives, every second, forever -
                // no amount of buffer fixes a rate difference. Without this the device would
                // sit permanently near empty and break up on every period; with it, the
                // shortfall is paid off as one short silence now and then, which is the
                // cheapest audible form that error can take.
                int shortfall = Math.Min(freeFrames - writeFrames, target - ((int)padding + writeFrames));
                if (shortfall > 0 && render.GetBuffer((uint)shortfall, out IntPtr sil) == 0)
                {
                    render.ReleaseBuffer((uint)shortfall, AUDCLNT_BUFFERFLAGS_SILENT);

                    // Only counted against the clocks when audio was actually flowing: a
                    // paused game is not a dropout, and reporting it as one would be noise.
                    if (primed)
                    {
                        starved += shortfall * frameBytes;
                        primed = false;   // let the ring rebuild its cushion before playing on
                    }
                }
            }

            // Every half minute, and only if something actually went wrong, say so once.
            if (Environment.TickCount64 >= nextReport)
            {
                nextReport = Environment.TickCount64 + 30000;
                if (dropped > 0 || starved > 0)
                {
                    double secs = (double)(dropped + starved) / Math.Max(1, fmt.nAvgBytesPerSec);
                    _log($"Audio: {secs * 1000:0} ms of correction in the last 30 s "
                       + $"({dropped / Math.Max(1, frameBytes)} frames dropped, "
                       + $"{starved / Math.Max(1, frameBytes)} filled with silence). The capture "
                       + "card and the source run on separate clocks, so a little of this is "
                       + "normal; a lot means the buffer is too small.");
                    dropped = starved = 0;
                }
            }

            // Wait on the capture event where there is one, and fall through on a timeout so
            // silence cannot stall the loop. Without an event, a plain short sleep: a few
            // milliseconds against tens of milliseconds of buffer is fine resolution, and the
            // thread is asleep for effectively all of it either way.
            if (_captureEvent != IntPtr.Zero) WaitForSingleObject(_captureEvent, 5);
            else Thread.Sleep(3);
        }
    }

    // ── Opening the two ends ──────────────────────────────────────────────

    private IMMDevice? FindOutput(IMMDeviceEnumerator enumerator, string match, out string name)
    {
        name = "";
        try
        {
            if (match.Length == 0)
            {
                if (enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out var def) == 0 && def != null)
                {
                    def.GetId(out string id);
                    name = FriendlyName(def, id);
                    return def;
                }
                return null;
            }

            if (enumerator.EnumAudioEndpoints(eRender, DEVICE_STATE_ACTIVE, out var coll) != 0 || coll == null)
                return null;
            coll.GetCount(out int n);
            for (int i = 0; i < n; i++)
            {
                if (coll.Item(i, out var dev) != 0 || dev == null) continue;
                dev.GetId(out string id);
                string fn = FriendlyName(dev, id);
                // Match on the id first (exact, survives a rename) then the visible name.
                if (id == match || fn.Contains(match, StringComparison.OrdinalIgnoreCase))
                {
                    name = fn;
                    return dev;
                }
                Marshal.ReleaseComObject(dev);
            }
            Marshal.ReleaseComObject(coll);
        }
        catch { }
        return null;
    }

    private static uint ResolvePid(string nameOrPid)
    {
        if (uint.TryParse(nameOrPid, out uint direct) && direct != 0) return direct;

        string want = nameOrPid.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            ? nameOrPid[..^4] : nameOrPid;
        if (want.Length == 0) return 0;

        try
        {
            // Prefer a process with a window: a game usually has several, and the one with a
            // visible window is the one playing the audio.
            uint fallback = 0;
            foreach (var p in Process.GetProcessesByName(want))
            {
                try
                {
                    if (p.MainWindowHandle != IntPtr.Zero) return (uint)p.Id;
                    if (fallback == 0) fallback = (uint)p.Id;
                }
                catch { }
                finally { p.Dispose(); }
            }
            return fallback;
        }
        catch { return 0; }
    }

    /// <summary>
    /// Per-process loopback. The format is ours to choose here (unlike device loopback, where
    /// it is the endpoint's mix format), so float32 is asked for first and 16-bit PCM is the
    /// fallback - the documented sample uses 16-bit, and not every build accepts float.
    /// </summary>
    /// <summary>
    /// Per-process loopback. Two things are tried rather than assumed, because neither is
    /// guaranteed across Windows builds and both fail at run time rather than compile time:
    ///
    ///   * the sample format. Here it is ours to choose, unlike device loopback where it must
    ///     be the endpoint's own mix format, so float is asked for first and 16-bit PCM is the
    ///     fallback - the documented sample uses 16-bit and not every build takes float.
    ///   * whether the stream wants an event. The documented sample passes EVENTCALLBACK, but
    ///     a stream initialised that way will not start without a handle, so if the handle is
    ///     refused the client is thrown away and re-initialised for plain polling. A flag that
    ///     cannot be honoured is not a fallback.
    ///
    /// Each attempt gets a fresh client: Initialize may be called only once on one.
    /// </summary>
    private IAudioClient? OpenProcessLoopback(uint pid, Settings s, out IntPtr format)
    {
        format = IntPtr.Zero;
        var formats = s.PreferFloat ? new[] { true, false } : new[] { false };

        foreach (bool asFloat in formats)
        {
            foreach (bool useEvent in new[] { true, false })
            {
                var client = TryActivateProcessLoopback(pid, s.IncludeTree, out int hr);
                if (client == null)
                {
                    _log($"Audio: process loopback could not be activated (0x{hr:X8}). It needs "
                       + "Windows 10 version 2004 or later.");
                    return null;
                }

                IntPtr fmt = BuildFormat(asFloat, 48000, 2);
                uint flags = AUDCLNT_STREAMFLAGS_LOOPBACK
                           | (useEvent ? AUDCLNT_STREAMFLAGS_EVENTCALLBACK : 0u);
                int init = client.Initialize(AUDCLNT_SHAREMODE_SHARED, flags,
                                             s.LatencyMs * 10000L, 0, fmt, IntPtr.Zero);

                if (init == 0 && useEvent)
                {
                    IntPtr evt = CreateEventW(IntPtr.Zero, false, false, null);
                    if (evt != IntPtr.Zero && client.SetEventHandle(evt) == 0)
                    {
                        _captureEvent = evt;
                        format = fmt;
                        return client;
                    }
                    // The handle was refused, so this client can never start. Discard it and
                    // come round again without the flag.
                    if (evt != IntPtr.Zero) CloseHandle(evt);
                    Marshal.FreeHGlobal(fmt);
                    try { Marshal.ReleaseComObject(client); } catch { }
                    _log("Audio: the capture event handle was refused - retrying with polling.");
                    continue;
                }

                if (init == 0)
                {
                    _captureEvent = IntPtr.Zero;
                    format = fmt;
                    return client;
                }

                Marshal.FreeHGlobal(fmt);
                try { Marshal.ReleaseComObject(client); } catch { }

                // An event-mode refusal says nothing about the format, so only report the
                // format once both event modes have been tried.
                if (!useEvent)
                    _log($"Audio: process loopback refused {(asFloat ? "32-bit float" : "16-bit PCM")} "
                       + $"(0x{init:X8})" + (asFloat && formats.Length > 1 ? "; trying 16-bit." : "."));
            }
        }
        return null;
    }

    private IAudioClient? TryActivateProcessLoopback(uint pid, bool includeTree, out int hr)
    {
        hr = 0;
        IntPtr paramsPtr = IntPtr.Zero, pvPtr = IntPtr.Zero;
        bool leakParams = false;
        try
        {
            var p = new AudioClientActivationParams
            {
                ActivationType = AUDIOCLIENT_ACTIVATION_TYPE_PROCESS_LOOPBACK,
                TargetProcessId = pid,
                ProcessLoopbackMode = includeTree
                    ? PROCESS_LOOPBACK_MODE_INCLUDE_TARGET_PROCESS_TREE
                    : PROCESS_LOOPBACK_MODE_EXCLUDE_TARGET_PROCESS_TREE,
            };
            int size = Marshal.SizeOf<AudioClientActivationParams>();
            paramsPtr = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(p, paramsPtr, false);

            var pv = new PropVariantBlob { vt = VT_BLOB, cbSize = size, pBlobData = paramsPtr };
            pvPtr = Marshal.AllocHGlobal(Marshal.SizeOf<PropVariantBlob>());
            Marshal.StructureToPtr(pv, pvPtr, false);

            var handler = new ActivationHandler();
            hr = ActivateAudioInterfaceAsync(VIRTUAL_AUDIO_DEVICE_PROCESS_LOOPBACK,
                                             IID_IAudioClient, pvPtr, handler, out var op);
            if (hr != 0 || op == null) return null;

            // The completion runs on a thread of the system's choosing, so wait for it here
            // rather than assuming the call was synchronous.
            if (!handler.Wait(4000))
            {
                // Deliberately leaked. A timeout means the activation may still be in flight
                // and may still read the blob; freeing it would be a write-after-free in the
                // audio service rather than in this process. Thirty-two bytes, once, against
                // heap corruption somewhere it cannot be debugged.
                leakParams = true;
                hr = unchecked((int)0x8001011F);   // RPC_E_TIMEOUT
                return null;
            }

            hr = op.GetActivateResult(out int activateHr, out object iface);
            GC.KeepAlive(handler);   // the call held a pointer to it until now
            if (hr != 0) return null;
            if (activateHr != 0) { hr = activateHr; return null; }
            return iface as IAudioClient;
        }
        catch (Exception ex)
        {
            hr = Marshal.GetHRForException(ex);
            return null;
        }
        finally
        {
            // Freed only after the call has completed: the blob is read during activation,
            // and on a timeout it is never freed at all - see above.
            if (!leakParams)
            {
                if (pvPtr != IntPtr.Zero) Marshal.FreeHGlobal(pvPtr);
                if (paramsPtr != IntPtr.Zero) Marshal.FreeHGlobal(paramsPtr);
            }
        }
    }

    /// <summary>Ordinary device loopback: the whole mix of the default playback device.</summary>
    private IAudioClient? OpenDeviceLoopback(IMMDeviceEnumerator enumerator, out IntPtr format, out string name)
    {
        format = IntPtr.Zero;
        name = "";
        if (enumerator.GetDefaultAudioEndpoint(eRender, eConsole, out var dev) != 0 || dev == null)
        {
            _log("Audio: no default playback device to capture.");
            return null;
        }
        try
        {
            dev.GetId(out string id);
            name = FriendlyName(dev, id);

            var iid = IID_IAudioClient;
            if (dev.Activate(ref iid, 1, IntPtr.Zero, out object o) != 0) { _log("Audio: could not open the source device."); return null; }
            var client = (IAudioClient)o;

            if (client.GetMixFormat(out IntPtr mix) != 0 || mix == IntPtr.Zero)
            {
                _log("Audio: could not read the source device's format.");
                Marshal.ReleaseComObject(client);
                return null;
            }
            // Loopback has to use the endpoint's own mix format, so it is copied out before
            // the COM allocation is freed.
            format = CloneFormat(mix);
            CoTaskMemFree(mix);

            int hr = client.Initialize(AUDCLNT_SHAREMODE_SHARED, AUDCLNT_STREAMFLAGS_LOOPBACK,
                                       200 * 10000L, 0, format, IntPtr.Zero);
            if (hr != 0)
            {
                _log($"Audio: device loopback could not start (0x{hr:X8}).");
                Marshal.FreeHGlobal(format); format = IntPtr.Zero;
                Marshal.ReleaseComObject(client);
                return null;
            }
            return client;
        }
        finally { Marshal.ReleaseComObject(dev); }
    }

    /// <summary>A plain WAVEFORMATEX - no EXTENSIBLE, which process loopback need not accept.</summary>
    private static IntPtr BuildFormat(bool asFloat, int rate, int channels)
    {
        ushort bits = (ushort)(asFloat ? 32 : 16);
        var f = new WaveFormatEx
        {
            wFormatTag = (ushort)(asFloat ? WAVE_FORMAT_IEEE_FLOAT : WAVE_FORMAT_PCM),
            nChannels = (ushort)channels,
            nSamplesPerSec = (uint)rate,
            wBitsPerSample = bits,
            nBlockAlign = (ushort)(channels * bits / 8),
            cbSize = 0,
        };
        f.nAvgBytesPerSec = (uint)(rate * f.nBlockAlign);

        IntPtr p = Marshal.AllocHGlobal(Marshal.SizeOf<WaveFormatEx>());
        Marshal.StructureToPtr(f, p, false);
        return p;
    }

    /// <summary>
    /// ActivateAudioInterfaceAsync calls back when the interface is ready. The call is not
    /// synchronous and the callback does not run on this thread, so the handler is a real COM
    /// object whose completion is waited on.
    /// </summary>
    [ComVisible(true)]
    private sealed class ActivationHandler : IActivateAudioInterfaceCompletionHandler
    {
        private readonly ManualResetEventSlim _done = new(false);
        public int ActivateCompleted(IActivateAudioInterfaceAsyncOperation operation)
        {
            _done.Set();
            return 0;
        }
        public bool Wait(int ms) => _done.Wait(ms);
    }
}
