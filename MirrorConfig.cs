using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace RedrixMirror;

/// <summary>
/// Runtime configuration, read from mirror_config.json.
///
/// Three classes of effect (see <see cref="LiveKeys"/> / <see cref="StructKeys"/> /
/// <see cref="AudioKeys"/>):
///   * LIVE   - picture/geometry, applies immediately via hot reload (mtime polling in MirrorEngine).
///   * STRUCT - resolution/display/window mode, applies on the next render restart.
///
/// The file is the SINGLE source of truth: the local GUI writes it, the render loop reads it
/// live, and anything else that edits it by hand is picked up the same way.
/// </summary>
public sealed class MirrorConfig
{
    // -- Tone mapping / picture (live) ------------------------------------
    [JsonPropertyName("tonemap_enabled")]  public bool TonemapEnabled { get; set; } = true;
    [JsonPropertyName("operator")]         public string Operator { get; set; } = "bt2390";
    [JsonPropertyName("source_peak_nits")] public float SourcePeakNits { get; set; } = 1000f;
    [JsonPropertyName("target_paperwhite")] public float TargetPaperwhite { get; set; } = 200f;
    [JsonPropertyName("exposure")]         public float Exposure { get; set; } = 0f;
    [JsonPropertyName("saturation")]       public float Saturation { get; set; } = 1f;
    [JsonPropertyName("contrast")]         public float Contrast { get; set; } = 1f;
    [JsonPropertyName("gamma")]            public float Gamma { get; set; } = 1f;
    [JsonPropertyName("content_offset_y")] public int ContentOffsetY { get; set; } = 0;

    // -- Layout / geometry (live) ------------------------------------------
    // layout_mode: "fit" (1:1, nothing cut off) | "stretch" | "top_strip" (21:9 -> 16:9, at the top)
    //              | "crop_region" (a freely defined source rectangle)
    [JsonPropertyName("layout_mode")]      public string LayoutMode { get; set; } = "top_strip";
    // Source crop in 0..1 (only for layout_mode="crop_region"): the region of the source to use.
    [JsonPropertyName("crop_x")]           public float CropX { get; set; } = 0f;
    [JsonPropertyName("crop_y")]           public float CropY { get; set; } = 0f;
    [JsonPropertyName("crop_w")]           public float CropW { get; set; } = 1f;
    [JsonPropertyName("crop_h")]           public float CropH { get; set; } = 1f;
    // Composite the mouse cursor into the output (Desktop Duplication delivers it separately).
    [JsonPropertyName("show_cursor")]      public bool ShowCursor { get; set; } = false;

    // -- Present / frame pacing (live) ------------------------------------
    // present_mode: "vsync60" (default) or "vsync30" - both vsync, the number is the fixed
    // rate the mirror is held to. Anything else, including the "vsync", "off" and "vrr" of
    // older builds, resolves to vsync60.
    [JsonPropertyName("present_mode")]     public string PresentMode { get; set; } = "vsync60";
    // Legacy flag, still written so an older build reading this file sees something sane.
    [JsonPropertyName("vsync")]            public bool Vsync { get; set; } = true;
    // Upper bound on the present rate in fps. 0 = unlimited. Fractional values allowed (e.g.
    // 59.94 for NTSC capture cards). Pacing happens BEFORE the frame grab, so the cap saves
    // latency instead of adding it. Works in both present modes, and is what bounds the rate
    // under "off", where nothing else does.
    // ── Picture quality (live) ───────────────────────────────────────────
    // tonemap_mode: "luminance" (default) applies the tone curve to luminance only, so colours
    //               keep their hue and merely get dimmer; "channel" is the old per-channel
    //               behaviour, which shifts hue in highlights (bright red drifts orange).
    [JsonPropertyName("tonemap_mode")]     public string TonemapMode { get; set; } = "luminance";
    // How far the most compressed highlights are walked towards neutral. 0 = keep saturation
    // exactly, 1 = strong. A little of this is what stops HDR highlights looking like flat
    // neon blobs after compression. Only used by tonemap_mode="luminance".
    [JsonPropertyName("highlight_desat")]  public float HighlightDesat { get; set; } = 0.25f;
    //          "bicubic" | "box".
    // Dither just before the output is quantised - removes banding in gradients, costs nothing.
    [JsonPropertyName("dither")]           public bool Dither { get; set; } = true;
    // Skip rendering and presenting when the source has not produced a new frame. A mirror of a
    // static desktop then costs almost no GPU. Turn it off if a capture device dislikes it.
    [JsonPropertyName("idle_skip")]        public bool IdleSkip { get; set; } = true;

    /// <summary>
    /// Window capture only, Windows 11 24H2+. Off = the safe limit (half the output period),
    /// which can never starve the output. On = measure how often the game actually delivers
    /// and hold Windows to the fewest frames that still keep 10% above the output rate,
    /// backing off to the safe limit the moment delivery falls short. Live.
    /// </summary>
    [JsonPropertyName("capture_limit_tight")] public bool CaptureLimitTight { get; set; } = false;

    // Priority of the render thread: "above" (default) | "below" | "normal" | "highest". The
    // thread is
    // blocked almost all of the time, so this only decides how promptly Windows wakes it - which
    // is exactly what stutter on a CPU-saturated machine is made of. Raise it to "highest" if
    // frame times are still uneven while the GPU is barely busy.
    [JsonPropertyName("render_priority")]  public string RenderPriority { get; set; } = "above";
    // GPU scheduling priority of the mirror's device, -7..7, 0 = the normal priority every
    // application gets. NEGATIVE makes the GPU scheduler prefer other work - which is the
    // point here: the mirror shares a GPU with the thing being mirrored, and when the two
    // contend it should be the mirror that waits.
    //
    // This is the lever that actually addresses "the game hitches while mirroring", because
    // the hitches are not about bandwidth - a 1440p FP16 copy at 60 fps is under 2 GB/s
    // against a modern card's several hundred - they are about two 3D applications taking
    // turns on one GPU, and a frame that has to wait for the other one's work to be preempted.
    [JsonPropertyName("gpu_priority")]     public int GpuPriority { get; set; } = -7;
    // Which logical CPUs this process may run on: "off" (default, all of them), or a core
    // number, or a comma/space separated list ("3", "6,7", "4 5 6 7"). Confining the mirror to
    // one core means it can only ever interrupt threads on that core - which is the point if
    // the game is kept off it - and it is applied at launch, process-wide.
    //
    // Note that CPU 0 is the usual destination for device interrupts and a good deal of system
    // work, so pinning anything latency-sensitive there is normally the worst available choice;
    // the last core is the conventional one. It is allowed here because it was asked for.
    [JsonPropertyName("cpu_affinity")]     public string CpuAffinity { get; set; } = "off";
    // Run the capture on its own thread, so grabbing the next frame from the source overlaps
    // with presenting the last one instead of waiting behind it. Can be combined with
    // cpu_affinity (it was mutually exclusive until v1.13.0); on a single pinned core the two
    // threads can only take turns, so the split is unlikely to help there.
    [JsonPropertyName("multi_threaded")]   public bool MultiThreaded { get; set; } = false;

    // Hold off sleep and display power-off while mirroring (like a video player).
    // On by default; switchable live (takes effect on a running mirror immediately).
    [JsonPropertyName("keep_awake")]       public bool KeepAwake { get; set; } = true;

    // -- Source: a whole monitor OR a single window (needs a restart) ----
    // capture_mode: "monitor" (entire display via Desktop Duplication, Default) |
    //               "window"  (one window / full-screen app via Windows.Graphics.Capture).
    // In window mode ONLY that window is mirrored, so the desktop stays hidden when you alt-tab.
    [JsonPropertyName("capture_mode")]     public string CaptureMode { get; set; } = "monitor";
    // Window identity (only capture_mode="window"): executable (primary, stable) + title
    // (secondary, to tell several windows of the same executable apart). Like the monitor identity,
    [JsonPropertyName("window_exe")]       public string WindowExe { get; set; } = "";
    [JsonPropertyName("window_title")]     public string WindowTitle { get; set; } = "";

    // -- Structure (needs a restart) --------------------------------------
    // Which GPU renders the output: "auto" (default) | "high_performance" | an adapter index
    // ("0", "1", ...). This only has an effect with capture_mode="window": Desktop Duplication
    // is bound to the adapter driving the source monitor, so in monitor mode there is no choice
    // to make. In window mode the image reaches the app through the DWM, so the render device
    // can sit on any adapter - "auto" puts it on the TARGET's adapter, which keeps the present
    // on one GPU and is the right answer on almost every machine. "high_performance" forces the
    // adapter with the most dedicated video memory (the discrete GPU on a hybrid laptop), at
    // the cost of a cross-adapter present if the target hangs off a different GPU.
    // What pixel format the desktop is duplicated into (monitor source only):
    //   "auto"  - 8-bit when the source display is SDR, FP16 when it is HDR (default)
    //   "fp16"  - always R16G16B16A16_FLOAT, which is what every build before v1.10.0 did
    //   "rgba8" - always 8-bit; an HDR source would be clipped, so only for testing
    //
    // This is the single largest cost the mirror imposes on the machine it runs on. FP16 is
    // four bytes a pixel more than the desktop natively is, so every frame is twice the
    // memory traffic it needs to be - 66 MB instead of 33 MB at 4K - and the compositor has
    // to convert the desktop into it first. All of that happens on the same GPU as the game.
    // FP16 buys exactly one thing: values above the white point, which only an HDR source has.
    [JsonPropertyName("capture_format")]   public string CaptureFormat { get; set; } = "auto";
    [JsonPropertyName("render_gpu")]       public string RenderGpu { get; set; } = "auto";
    // Whether to write Windows' per-app graphics preference for this executable, asking for
    // the high-performance GPU. OFF by default and never forced: it is only written when this
    // is on AND render_gpu is "high_performance", so the one setting that says which GPU to
    // use is the only thing that decides it. Turning it off clears the entry again.
    //
    // Note that there is no "turn off hardware acceleration" to be had here - the mirror is a
    // Direct3D application and cannot draw without a GPU. This is purely the entry under
    // Settings > System > Display > Graphics, which is a hint Windows reads when the process
    // starts.
    [JsonPropertyName("high_perf_gpu")]    public bool HighPerfGpu { get; set; } = false;
    /// <summary>
    /// 8 by default. A capture card's display is an 8-bit SDR desktop, and a 10-bit swap chain
    /// on one gives the compositor a conversion to do on every present - dwm.exe busy at 60 Hz
    /// on the GPU driving that display - for nothing: the card turns it all into 8 bits for USB
    /// regardless. At 8 the shader's own dither does the rounding, better than the compositor
    /// would, and the swap chain matches the desktop it lands on.
    /// </summary>
    [JsonPropertyName("output_bit_depth")] public int OutputBitDepth { get; set; } = 8;
    // Monitor selection: preferably by stable identity (key = monitorDevicePath, label = EDID name),
    // so replugging or a changed enumeration order does NOT scramble the selection. The index is
    // kept as a backward-compatibility fallback for old configs that have no key.
    [JsonPropertyName("source_display")]   public int SourceDisplay { get; set; } = 0;
    [JsonPropertyName("target_display")]   public int TargetDisplay { get; set; } = 0;
    [JsonPropertyName("source_key")]       public string SourceKey { get; set; } = "";
    [JsonPropertyName("source_label")]     public string SourceLabel { get; set; } = "";
    [JsonPropertyName("target_key")]       public string TargetKey { get; set; } = "";
    [JsonPropertyName("target_label")]     public string TargetLabel { get; set; } = "";
    // output_mode: kept for configs shared with older versions, which read it. Since v1.21.0 the
    // output is always one borderless window covering the target display exactly, and whether
    // the mouse is kept off it is cursor_block. The settings window writes the two consistently
    // ("fullscreen_block" when cursor_block is on, "borderless" when off), so an older build
    // reading the same config still gets the matching behaviour.
    [JsonPropertyName("output_mode")]      public string OutputMode { get; set; } = "fullscreen_block";

    /// <summary>
    /// Keep the mouse off the target display, so it cannot be lost into a capture card. Live.
    /// Null in a config written before v1.21.0, which then follows output_mode: the old
    /// "fullscreen_block" meant on, "borderless" off - so nobody's previous choice changes.
    /// </summary>
    [JsonPropertyName("cursor_block")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? CursorBlock { get; set; }
    // Resolution the mirror RENDERS at, which need not be the resolution the target display
    // is running: shading a 4K frame to feed a 1080p capture card is work thrown away, since
    // the pixel shader runs once per output pixel of every presented frame. When it differs
    // from the display's mode the swap chain scales on the way out, which the display
    // controller does for free.
    //
    // Anything below 640x480 - including the 0 that older config files carry, which used to
    // mean "follow the display" - is treated as 1920x1080. To render at the display's own
    // resolution, enter that resolution.
    [JsonPropertyName("output_width")]     public int OutputWidth { get; set; } = 1920;
    [JsonPropertyName("output_height")]    public int OutputHeight { get; set; } = 1080;

    // -- Audio forwarding -------------------------------------------------
    // Off by default: the picture is what this app is for, and someone who has not asked for
    // audio should not suddenly find a second copy of their game playing somewhere.
    [JsonPropertyName("audio_enabled")]      public bool AudioEnabled { get; set; } = false;

    /// <summary>"process" for one application's own audio, "device" for a whole output's mix.</summary>
    [JsonPropertyName("audio_source")]       public string AudioSource { get; set; } = "process";

    /// <summary>An executable name without the extension, or a numeric process id.</summary>
    [JsonPropertyName("audio_process")]      public string AudioProcess { get; set; } = "";

    /// <summary>
    /// Include the target's child processes. On by default because many games and nearly every
    /// launcher play their audio from a different process than the one with the window.
    /// </summary>
    [JsonPropertyName("audio_include_tree")] public bool AudioIncludeTree { get; set; } = true;

    /// <summary>Endpoint id, or any part of the playback device's name. Empty = the default device.</summary>
    [JsonPropertyName("audio_output")]       public string AudioOutput { get; set; } = "";

    /// <summary>
    /// How much audio is held in hand. The source and the capture card run on separate clocks,
    /// and this is the slack between them; too little and the drift is audible.
    /// </summary>
    [JsonPropertyName("audio_latency_ms")]   public int AudioLatencyMs { get; set; } = 80;

    /// <summary>32 for float samples, 16 for PCM. Only the process-loopback path can choose.</summary>
    [JsonPropertyName("audio_bits")]         public int AudioBits { get; set; } = 32;

    /// <summary>Operator string -> shader constant (must match Tonemap.hlsl).</summary>
    public int OperatorId => Operator?.ToLowerInvariant() switch
    {
        "reinhard" => 1,
        "hable"    => 2,
        "aces"     => 3,
        _          => 0, // bt2390 (default)
    };

    /// <summary>
    /// Whether the mouse is kept off the target display: cursor_block when set, otherwise what
    /// output_mode meant before v1.21.0.
    /// </summary>
    public bool ResolveCursorBlock() => CursorBlock ?? ResolveOutputMode() == "fullscreen_block";

    /// <summary>
    /// Effective output mode: "fullscreen_block" (default) or "borderless". The only difference
    /// between them is the cursor lock. Anything else - including the "windowed" and
    /// "exclusive" of older configs - resolves to fullscreen_block.
    /// </summary>
    public string ResolveOutputMode()
        => (OutputMode ?? "").Trim().ToLowerInvariant() == "borderless" ? "borderless" : "fullscreen_block";

    /// <summary>
    /// The capture thread, honoured whatever cpu_affinity says. These were mutually exclusive
    /// in v1.11.0 on the argument that two threads on one core can only take turns - true, but
    /// it is not this code's business to refuse a combination the user wants to measure, and
    /// pinning to several cores makes the split perfectly sensible anyway.
    /// </summary>
    public bool ResolveMultiThreaded() => MultiThreaded;

    /// <summary>Effective capture format: "auto" (default) | "fp16" | "rgba8".</summary>
    public string ResolveCaptureFormat()
        => (CaptureFormat ?? "").Trim().ToLowerInvariant() switch
        {
            "fp16" or "float16" or "f16" => "fp16",
            "rgba8" or "bgra8" or "8bit" or "8" => "rgba8",
            _ => "auto",
        };

    /// <summary>Effective source mode: "window" or (the default) "monitor".</summary>
    public string ResolveCaptureMode()
        => (CaptureMode ?? "").Trim().ToLowerInvariant() == "window" ? "window" : "monitor";

    /// <summary>
    /// Effective present mode: "vsync60" (default) or "vsync30".
    ///
    /// Both are vsync; the number is the rate the mirror is held to, and it is a FIXED rate
    /// rather than the target display's refresh. Following the display's own refresh was the
    /// right idea and did not survive contact with a USB capture card, which reports a
    /// refresh rate it does not actually pace presents to. 60 and 30 are the rates such a
    /// device is built around.
    ///
    /// "off" (uncapped) was removed: on a 240 fps source it meant four times the copies, four
    /// times the GPU contention, and a ceiling of the source monitor's refresh anyway. Any
    /// older value - "vsync", "off", "vrr" - resolves to vsync60.
    /// </summary>
    public string ResolvePresentMode()
        => (PresentMode ?? "").Trim().ToLowerInvariant() switch
        {
            "vsync30" or "30" => "vsync30",
            _ => "vsync60",
        };

    /// <summary>The rate the present is held to, in fps. The only two on offer.</summary>
    public int ResolvePresentHz() => ResolvePresentMode() == "vsync30" ? 30 : 60;

    /// <summary>Render size, with anything unusably small - 0 included - meaning 1920x1080.</summary>
    public (int W, int H) ResolveRenderSize()
        => OutputWidth >= 640 && OutputHeight >= 480 ? (OutputWidth, OutputHeight) : (1920, 1080);

    /// <summary>
    /// Effective render GPU: "auto" | "high_performance" | "0", "1", ... (an adapter index).
    /// Anything unrecognised means "auto", so a typo cannot leave the mirror unable to start.
    /// </summary>
    public string ResolveRenderGpu()
    {
        var v = (RenderGpu ?? "").Trim().ToLowerInvariant();
        switch (v)
        {
            case "high_performance":
            case "high-performance":
            case "performance":
            case "discrete": return "high_performance";
            case "":
            case "auto":
            case "target": return "auto";
            default: return int.TryParse(v, out int i) && i >= 0 ? i.ToString() : "auto";
        }
    }

    /// <summary>Effective tone map application: "channel" (legacy) or "luminance" (default).</summary>
    public string ResolveToneMode()
        => (TonemapMode ?? "").Trim().ToLowerInvariant() == "channel" ? "channel" : "luminance";

    /// <summary>Highlight desaturation, clamped to 0..1.</summary>
    /// <summary>Anything unrecognised means per-process, which is what was asked for.</summary>
    public string ResolveAudioSource()
        => (AudioSource ?? "").Trim().ToLowerInvariant() == "device" ? "device" : "process";

    public float ResolveHighlightDesat()
        => float.IsNaN(HighlightDesat) ? 0f : Math.Clamp(HighlightDesat, 0f, 1f);

    // -- Key whitelist (against injection; LIVE keys apply immediately) --
    public static readonly HashSet<string> LiveKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "tonemap_enabled", "operator", "source_peak_nits", "target_paperwhite",
        "exposure", "saturation", "contrast", "gamma", "content_offset_y",
        "vsync", "present_mode",
        "tonemap_mode", "highlight_desat", "dither", "idle_skip", "capture_limit_tight",
        "render_priority", "gpu_priority",
        "layout_mode", "crop_x", "crop_y", "crop_w", "crop_h", "show_cursor", "keep_awake",
        "cursor_block", "output_mode",
    };
    public static readonly HashSet<string> StructKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "output_bit_depth", "source_display", "target_display",
        "source_key", "source_label", "target_key", "target_label",
        "output_width", "output_height",
        "cpu_affinity", "multi_threaded",
        "capture_mode", "window_exe", "window_title",
        "render_gpu", "high_perf_gpu", "capture_format",
    };
    /// <summary>
    /// A third class, kept apart from both of the others: changing one of these restarts the
    /// audio bridge and must never restart the mirror. Audio is the passenger here.
    /// </summary>
    public static readonly HashSet<string> AudioKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "audio_enabled", "audio_source", "audio_process", "audio_include_tree",
        "audio_output", "audio_latency_ms", "audio_bits",
    };
    public static IEnumerable<string> AllKeys => LiveKeys.Concat(StructKeys).Concat(AudioKeys);

    private static readonly JsonSerializerOptions ReadOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };
    private static readonly JsonSerializerOptions WriteOpts = new() { WriteIndented = true };

    /// <summary>
    /// Read the config, or the defaults if there is none or it cannot be read. For the live
    /// reload use <see cref="TryLoad"/>: there, "could not read it" must mean "keep what you
    /// have", never "go back to the defaults".
    /// </summary>
    public static MirrorConfig Load(string path)
        => TryLoad(path, out var cfg) ? cfg : new MirrorConfig();

    /// <summary>
    /// Read the config, retrying briefly on a failed read. A failed read is nearly always the
    /// settings window halfway through writing the file - a slider being dragged writes it on
    /// every tick - and the answer a few milliseconds later is the right one.
    /// </summary>
    public static bool TryLoad(string path, out MirrorConfig cfg)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                var json = File.ReadAllText(path);
                var c = JsonSerializer.Deserialize<MirrorConfig>(json, ReadOpts);
                if (c != null) { cfg = c; return true; }
            }
            catch (FileNotFoundException) { break; }        // first run: nothing to wait for
            catch (DirectoryNotFoundException) { break; }
            catch (Exception ex) when (attempt >= 2)
            {
                Console.Error.WriteLine($"[config] Read error ({path}): {ex.Message}");
                break;
            }
            catch { /* retried below */ }
            if (attempt >= 2) break;
            Thread.Sleep(15);
        }
        cfg = new MirrorConfig();
        return false;
    }

    /// <summary>
    /// Write the whole object (used by the GUI) - atomically. The mirror polls this file while
    /// it runs, and a plain overwrite empties the file before refilling it: a read in between
    /// saw a broken file, and the loader's answer to a broken file is the defaults. So the
    /// JSON goes to a temporary file first and is swapped into place in one step; a reader
    /// sees the old file or the new one, never half of either.
    /// </summary>
    public void Save(string path) => WriteAtomically(path, JsonSerializer.Serialize(this, WriteOpts));

    internal static void WriteAtomically(string path, string text)
    {
        string tmp = path + ".tmp";
        File.WriteAllText(tmp, text);
        for (int attempt = 0; ; attempt++)
        {
            try { File.Move(tmp, path, overwrite: true); return; }
            catch (IOException) when (attempt < 4)
            {
                // The reader has the file open this instant; a read takes well under a
                // millisecond, so a short wait is enough.
                Thread.Sleep(5);
            }
            catch (UnauthorizedAccessException) when (attempt < 4) { Thread.Sleep(5); }
            catch
            {
                // Could not swap it in: fall back to the plain write rather than lose the change.
                try { File.WriteAllText(path, text); } catch { }
                try { File.Delete(tmp); } catch { }
                return;
            }
        }
    }

    /// <summary>
    /// Read-modify-write: merge only whitelisted keys from <paramref name="patch"/> into the
    /// existing file (unknown fields are preserved). Mirrors the semantics of
    /// cockpit/services/mirror_control.set_config, which keeps the WinRM path compatible.
    /// Returns the fresh JSON object.
    /// </summary>
    public static JsonObject MergePatch(string path, JsonObject patch)
    {
        JsonObject current;
        try { current = JsonNode.Parse(File.ReadAllText(path)) as JsonObject ?? new JsonObject(); }
        catch { current = new JsonObject(); }

        foreach (var kv in patch)
        {
            if (!LiveKeys.Contains(kv.Key) && !StructKeys.Contains(kv.Key)
                && !AudioKeys.Contains(kv.Key)) continue;
            current[kv.Key] = kv.Value?.DeepClone();
        }
        WriteAtomically(path, current.ToJsonString(WriteOpts));
        return current;
    }
}
