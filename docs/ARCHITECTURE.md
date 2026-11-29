# UCMIROR — Architecture & Reference

Internal/technical documentation. For the user-facing overview see the main
[README](../README.md).

## Pipeline

**DXGI Desktop Duplication** (FP16, always linear scRGB) → **HLSL tonemap shader**
(`bt2390` / `reinhard` / `hable` / `aces`) → layout/crop composite → **flip-model
swap chain** (8- or 10-bit). The render device is created on the **source adapter**
(Desktop Duplication is adapter-bound); when the target display hangs off a
different GPU, the DWM performs the cross-adapter transfer in borderless mode.

Per-Monitor-V2 DPI awareness is set programmatically (`SetProcessDpiAwarenessContext`),
so capture/display geometry is in real pixels and not distorted by Windows scaling.

## Present & frame pacing

`present_mode` decides both how a finished frame leaves the swap chain and, as a consequence,
how often. It is a live key — no render restart. There is no separate frame cap: see
[The loop has one clock](#the-loop-has-one-clock-the-source) for why not.

| `present_mode` | Rate | Behaviour |
|---|---|---|
| `vsync60` (default) | 60 fps | `Present(1)`, with source frames beyond 60 dropped before they are copied. |
| `vsync30` | 30 fps | The same, halved again. Usually plenty for a mirror nobody is playing on. |

The rate is NOT read from the target display. It was until v1.14.0, and that assumed the
display paces presents to the refresh rate it reports - true of a monitor, routinely false of
a USB capture card, which is how the mirror ended up free-running at 190-240 fps against a
60 Hz card. `off` (uncapped) was removed in the same release.

`vrr` existed in 1.4.0 to 1.5.2 and has been **removed**. It needed a swap chain created with
`DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING`, which is a different swap chain configuration from the one
every other mode uses, and it only did anything when the mirror also bypassed the compositor. A
config still saying `vrr` now resolves through the legacy `vsync` flag, i.e. to `vsync`.

Maximum frame latency (`IDXGIDevice1`) is **1 under `off` and 2 under `vsync`**, against DXGI's
default of three, and is retuned live when the present mode changes. Each queued frame is a
frame of delay between grabbing the picture and it appearing on the target — but under `vsync`
a queue of *one* means `Present(1)` cannot return until the previous frame has been scanned
out, so the render thread spends most of every refresh period blocked inside `Present` and is
therefore **not** blocked in the capture wait, where the next source frame is arriving without
it. The second slot buys that frame back for up to one refresh of latency, which under vsync
has already been accepted anyway.

### The loop has one clock: the source

This is the single most important property of the render loop, and the thing to preserve when
changing it.

The loop blocks in exactly one place — `ICaptureSource.TryAcquire`, waiting for the source to
produce a frame. Nothing else waits, and since v1.8.0 nothing decides either: `FrameMeter`
measures and that is all.

It is built this way because every alternative was measurably worse:

- **A sleeping pacer is a second clock.** Two clocks of similar period beat against each other,
  and in a mirror the beat is visible as a periodic double-length frame. Running uncapped at
  roughly the source rate was the only configuration that never stuttered, because it was the
  only one with a single clock.
- **Accurate sleeps are expensive.** Landing them well enough to pace frames needed
  `timeBeginPeriod(1)` (process-wide, and it raises the system's timer interrupt rate) plus a
  spin over the last 1.2 ms of every frame. At a 58 fps cap that was ~290 thread wake-ups and
  ~70 ms of busy-wait per second — 7% of a core — on a machine simultaneously running a game.
- **A drop-based cap is cheap but still cannot hit an arbitrary rate.** Frames only exist at
  source instants, so a cap slightly below the source rate pays the difference in whole dropped
  frames: one doubled frame time every few seconds. That version shipped in v1.6.0 and was
  removed again in v1.8.0, because the two rates worth having need no cap at all — the target's
  refresh (which `Present(1)` already enforces) and the source's own rate (which is what you get
  by not interfering).

The capture wait backs off while nothing is arriving: 16 ms, doubling to a ceiling of 250 ms, so
a static source wakes the render thread four times a second rather than twenty. It snaps back on
the first frame, and a frame never waits for the timer — the wait ends on the frame. With
`idle_skip` off the ceiling is 50 ms instead, because that mode exists to keep feeding a device
that dislikes a still signal. The measured rate is published as `MirrorEngine.CurrentFps`.

Two capture-side costs follow from the same thinking. Frames the pacer drops are released
without being copied. And Desktop Duplication returns from `AcquireNextFrame` for a **cursor
move alone** (`LastPresentTime == 0`), which a 1000 Hz mouse can do a thousand times a second:
those copy nothing, because the desktop image already in the SRV is still correct, and are
skipped outright when the cursor is not being drawn.

`WindowCapture` has to work for its blocking wait: WGC has no blocking "next frame" call, and
`Direct3D11CaptureFramePool.TryGetNextFrame` returns null immediately when the queue is empty.
It therefore waits on the pool's free-threaded `FrameArrived` event. Returning immediately
instead — which is what it used to do — turns the loop into a busy poll that pins a core.

## Colour pipeline — HDR vs SDR source

Two properties of the source are easy to conflate, and conflating them is exactly what made
an SDR source come out far too dark before v1.3.2:

1. **Encoding of the captured buffer.** Both capture sources request
   `R16G16B16A16_FLOAT`, and that buffer is **always linear scRGB — also when the display is
   in SDR mode**. This is measured, not assumed: painting sRGB greys 255/192/128/64 on an SDR
   display and reading the duplicated FP16 buffer back yields `1.0000 / 0.5273 / 0.2158 /
   0.0513`, i.e. exactly `srgb_to_linear(v)`. Never sRGB-decode this buffer — that applies a
   second gamma and the output ends up at the *linear* value (mid-grey 128 → 55).
2. **Value range.** Whether anything reaches above the white point. That depends on the
   display's HDR state, which is what `ICaptureSource.InputIsHdr` reports.

The shader therefore takes three explicit inputs instead of one overloaded `InputIsHdr` flag,
computed in `Renderer.ResolveSourceLight`:

| cbuffer field | HDR source | SDR source |
|---|---|---|
| `SrcIsLinear` | `1` — no sRGB decode (both sources deliver FP16) | `1` |
| `SrcScale` — buffer value → working light, `1.0` = white point | `80 / target_paperwhite` (scRGB: `1.0` = 80 nits) | `1.0` (white already *is* the white point) |
| `SrcPeak` — source peak in white-point units | `max(source_peak_nits / target_paperwhite, 1)` | `1.0` |

Tone mapping runs only when `SrcPeak > 1`, so an SDR source is passed through 1:1 instead of
being squashed a second time. Consequence: **`source_peak_nits` and `target_paperwhite` only
affect an HDR source**; with an SDR source only exposure/saturation/contrast/gamma do anything.

`InputIsHdr` is re-read at runtime via `ICaptureSource.RefreshSourceState()` — periodically from
the render loop and after every `Recover()`, since a display mode change (HDR on/off is one) is
the most common cause of capture loss. Toggling HDR therefore no longer needs a render restart.
`WindowCapture` implements it as a no-op: its HDR state comes from the monitor the window sat on
at start, and the window selection is a structural parameter anyway.

## Tone mapping and dithering

**Tone curve.** `bt2390` is now the real ITU-R BT.2390 EETF: the picture is taken into PQ
(ST.2084), normalised against the source peak, left completely alone below the knee
(`ks = 1.5 * maxLum - 0.5`), and only the top is rolled with a Hermite spline that lands exactly
on the target peak. Up to v1.4.0 it was an extended Reinhard curve, which compresses *everywhere* -
with a 1000-nit source and a 200-nit white point it pulled 18% grey down to 0.154 and diffuse
white to 0.52, so the whole image came out dark and flat and only then lost its highlights. The
EETF leaves 18% grey at 0.180 and puts diffuse white at 0.78. `reinhard`, `hable` and `aces` are
kept, and all three are now normalised so the configured source peak maps exactly onto white
(`aces` previously ignored the peak entirely, so a 600-nit and a 4000-nit source tone mapped
identically).

**Where the curve is applied** (`tonemap_mode`): `luminance` (default) runs the curve on
luminance and scales RGB by the result, so a colour keeps its hue and only gets dimmer;
`channel` is the old per-channel behaviour, where the three channels compress by different
amounts and bright reds drift towards orange. `highlight_desat` then walks the most compressed
highlights towards neutral, since no display shows a fully saturated 1000-nit colour either.

**Resampling.** A single bilinear tap, as it was before v1.5.0. The scale-aware modes (point at
1:1, a 4-tap box when downscaling, 9-tap Catmull-Rom when upscaling) were removed in v1.7.0 on
request: they cost 4 and 9 texture samples per output pixel, on the same GPU as whatever is
being mirrored, and the pixel shader runs once per output pixel per presented frame. A 1440p or
4K source going to a 1080p card will alias a little more than the box filter did; that is the
trade that was asked for, and it buys the whole of that per-pixel cost back.

**Dithering** (`dither`, default on). Triangular-PDF noise of one output LSB is added in the
output encoding, immediately before the hardware quantises. Without it a smooth gradient lands
on 8-bit steps and bands visibly; it costs two hash evaluations per pixel.

**Idle frames** (`idle_skip`, default on). `TryAcquire` returns false when the source produced
nothing - which is what a static desktop does - and the loop now skips the render and the
present entirely rather than redrawing an identical frame. The capture card keeps scanning out
the last frame presented either way, so the picture is unchanged and the GPU goes quiet. A live
config change, an HDR mode change and the first frame of a session all force a redraw, and the
measured rate counts presents, so it reads `idle` rather than a stale number.

### Frame pacing and thread scheduling

Uneven frame times on a machine that is also running a game are usually **not** a GPU problem,
and the giveaway is GPU utilisation sitting low while frames hitch. The render thread is blocked
for nearly all of its life (in the capture wait, or in `Present`), so the only thing that
decides whether it draws a frame in time is how promptly Windows wakes it. Hence
`render_priority`, above-normal by default: the thread never spins, so the priority costs
nothing and only buys a prompter wake.

Two things must not pace the same mirror at once — see
[The loop has one clock](#the-loop-has-one-clock-the-source). `Present(1)` already blocks until
the target's next vblank, which is why there is nothing else bounding the rate.

### What the mirror costs the game

On a single-PC setup the mirror shares a CPU with the thing being mirrored, so its cost is not
measured in its own CPU time but in what it takes away. Three things dominated, and none of
them showed up as this process using much CPU:

1. **A global low-level mouse hook** (`WH_MOUSE_LL`), installed by `fullscreen_block` to keep
   the cursor off the target display. A hook like that is not a callback in this process - it
   is a hook in the *system's* input path: Windows marshals every mouse event, from every
   application, into this process and waits for the callback to return before the event
   continues to whoever it was for. A 1000 Hz mouse meant a thousand cross-process round trips
   a second, each one adding latency to the game's own input. It was replaced in v1.7.0 by
   polling `GetCursorPos` at 100 Hz on a below-normal thread: 10x fewer wake-ups, nothing
   serialised system-wide, and the only loss is that the cursor can stray onto the target
   display for up to one tick before it is pushed back.
2. **Taking activation.** Creating and showing a topmost window activates it by default, so
   starting the mirror - or rebuilding it after any reinit - took focus away from whatever was
   running on the source display. A full-screen game losing focus can drop out of its own
   full-screen presentation path or minimise outright. `WS_EX_NOACTIVATE` plus
   `SW_SHOWNOACTIVATE` fixes it; the cost is that the window no longer receives keyboard
   focus, so the Escape-to-stop shortcut is gone and stopping is done from the tray.
3. **Waking more often than there are frames.** See
   [The loop has one clock](#the-loop-has-one-clock-the-source).

`cpu_affinity` is the blunt instrument for what remains: confining the process to one logical
CPU does not make it cheaper, it makes it *predictable*, because it can then only ever preempt
threads on that core. It only pays off together with keeping the game off that core, which is
Windows' own affinity settings or a tool like Process Lasso, not this app.

**CPU 0 is refused**, in the UI and in the engine, and this is the one place the app overrides
what it is told to do. That core services most device interrupts and the deferred procedure
calls behind them - the GPU driver's among them. A render thread there delays work the whole
system waits on: stuttering and misdelivered input at the near end, and at the far end a
display driver that misses its watchdog, which is a timeout and can be a bugcheck. Pinning to
one core also forces the render thread down to normal priority, since a raised priority on a
single shared core is the same problem in another form.

### Shader cost

The pixel shader runs once per output pixel per presented frame, on the same GPU as whatever is
being mirrored, so its cost comes straight off the source machine's frame budget.

- Anything that depends only on uniforms is computed on the CPU and passed in the constant
  buffer. The BT.2390 constants (`PqPw`, `PqEw`, `PqMaxL`, `PqKs`) are the example to follow:
  computing them per pixel cost six of the eight `pow()` calls the shader spent per pixel.
- Every dispatch on a uniform carries `[branch]`. Without it the compiler may flatten the branch
  and evaluate all paths - which for the operator dispatch means every pixel pays for the most
  expensive curve regardless of which one is selected, and for the sampling dispatch means 14
  texture samples instead of 1, 4 or 9.
- `pow()` is the expensive primitive here. Per pixel: `bt2390` costs 4 (PQ encode + decode),
  `reinhard`/`hable`/`aces` cost 0 (they are rational functions), the sRGB output encode costs 3,
  and gamma costs 3 more unless it is sitting at 1.00, in which case it is skipped.
- How often the shader runs matters more than what it costs. `vsync` holds the mirror to the
  target display's refresh rate, and `idle_skip` drops frames the source did not change.
- There are two pixel shaders. `PSMain` carries the whole colour pipeline; `PSFast` carries none
  of it — sample, clamp, scale, sRGB encode, dither — and is selected whenever tone mapping and
  all the grading steps are idle, which for an SDR source with default settings is always. It is
  only chosen when its output is bit-identical to `PSMain`'s, so it is an optimisation and never
  a different picture.

## Capture sources

The thing being mirrored sits behind a small seam, `ICaptureSource` (a FP16 SRV + size +
HDR flag + cursor info + `TryAcquire`/`Recover`/`ApplyLiveConfig`/`RefreshSourceState`).
Everything downstream —
tonemap, layout, crop, present — is identical regardless of source, so adding a source type
doesn't touch the renderer or the engine loop. `capture_mode` (structural) selects which:

- **`monitor`** (default) — `DuplicationCapture`: whole-monitor **DXGI Desktop Duplication**, as
  above. The render device is created on the *source* adapter (Duplication is adapter-bound).
- **`window`** — `WindowCapture`: a single window / fullscreen app via **Windows.Graphics.Capture
  (WGC)** — the same OS API behind OBS' "Windows 10 (1903+)" window capture, *not* injection.
  Frames arrive as `R16G16B16A16_Float` D3D11 textures (free-threaded frame pool, polled with
  `TryGetNextFrame` from the render thread) → copied into the same shader-readable SRV the
  Duplication path produces. The render device is created on the *target* adapter; WGC delivers
  the window content across adapters via the DWM, which is why it's robust on multi-GPU rigs where
  injection-based capture goes black. The cursor (if enabled) is composited by WGC into the frame
  (`IsCursorCaptureEnabled`), so the renderer's separate cursor pass is unused in this mode; the
  yellow capture border is disabled where the API exists (Win11 22000+). The window is selected by
  **stable identity** (process exe + title, see `WindowEnum`), so it survives the non-stable HWNDs
  across app launches — and only that window is ever shown, so alt-tabbing never reveals the
  desktop. HDR is inferred from the monitor the window currently sits on.

## Resilience — capture-loss recovery

DXGI Desktop Duplication can lose access at runtime (`DXGI_ERROR_ACCESS_LOST`): a source-side
mode/refresh change, a game going fullscreen-exclusive, the UAC secure desktop, or a cross-GPU
device hiccup. Recovery is two-tiered so a transient loss never freezes the picture:

1. **Fast path (`MirrorEngine.TryRecoverCapture`)** — re-create just the duplication a few times
   with a short delay (`DuplicationCapture.Recreate`). Handles the common transient case without
   tearing the window down. On failure, `Recreate` leaves the capture in a clean *dead* state
   (`_dup == null`) — so `TryAcquire` returns `false` instead of touching a disposed COM object.
   The old code's silent `catch {}` left `_dup` dangling; subsequent calls first threw managed
   `NullReferenceException`s and then hit a **native access violation** in the D3D layer (freed
   memory) — a corrupted-state exception that managed `try/catch` can't intercept, so the whole
   process fast-failed and disappeared. That was the rare mid-stream crash this release fixes.
2. **Full reinit (supervisor loop in `RenderThreadMain`)** — if the fast path can't recover (e.g.
   the device itself was lost), the session is abandoned and the **whole render chain is rebuilt**
   (DXGI factory → adapter/output enumeration → device → window → renderer → capture) on a fresh
   `RunSession()`. Reinit uses **exponential back-off** (250 ms → 5 s, interruptible by `Stop()`)
   and a **retry cap** (`MaxConsecutiveReinit`); a session that ran healthy for a while
   (`HealthyFrameThreshold` frames) resets the budget, so only tight failure chains count toward
   the cap. If recovery genuinely fails, the engine stops cleanly with `LastError` set rather than
   hanging. Config-/selection errors (no displays, configured monitor unplugged) are terminal
   (`SessionResult.Fatal`) and are *not* retried — they surface their exact message instead.
3. **Window-procedure lifetime (`Win32Window`)** — the window class is registered **once per
   process** against a **static** window procedure held in a `static` field (rooted for the whole
   process), dispatching to the live instance by `HWND`. This closes a separate rare crash: an
   *instance* delegate handed to Win32 as a native callback formed a self-referential window↔delegate
   cycle the GC could collect mid-`DispatchMessage`, so Windows would invoke a freed callback and the
   CLR `FailFast`ed (`callback on a garbage collected delegate`) — a hard, log-less process death,
   made worse by every window after the first silently reusing the first window's delegate (a failed
   re-`RegisterClassEx`). Unrelated to the capture-loss reinit above.

## Settings window

Windows 11 dark, and painted rather than themed. The stock `TrackBar` draws its own light
background and ignores `BackColor` outright, and `CheckBox` is no better, so a dark WinForms
window is impossible with the stock set - hence `Slider` and `ToggleSwitch` in `Controls.cs`.
Painting them also means the window looks identical on Windows 10 and 11.

What is native and what is not:

- **Painted by us**: cards, sliders, toggles, navigation items, buttons, the status pill.
- **Native, themed as far as it goes**: `ComboBox` (flat + owner-drawn items, so the drop-down is
  dark even without framework dark mode), `NumericUpDown` and `TextBox` (dark colours, flat border).
- **Native, only dark with framework dark mode**: spin buttons, context menus, message boxes,
  scroll bars. `Theme.TryFrameworkDarkMode()` calls `Application.SetColorMode(SystemColorMode.Dark)`
  through reflection - .NET 9 has it but marks it experimental, so reflection keeps this free of a
  compile-time dependency and it simply does nothing on a runtime without it.
- **Native, via DWM**: dark title bar (`DWMWA_USE_IMMERSIVE_DARK_MODE`) and rounded corners
  (`DWMWA_WINDOW_CORNER_PREFERENCE`), both version-guarded and ignored on failure.

The accent colour comes from `HKCU\Software\Microsoft\Windows\DWM` (`AccentColor`, which is
stored 0xAABBGGRR, byte order reversed against `Color.FromArgb`), and is lightened until it reads
on a dark surface. Layout stays explicit (`Location`/`Size` inside a scrolling page): nested
auto-sizing containers collapsed to height 0, which is why the original window was laid out by hand.

## Source files

| File | Purpose |
|---|---|
| `Program.cs` | Entry point → tray app |
| `TrayContext.cs` | NotifyIcon + menu with quick settings (source/window/target, 60/30 fps, tone mapping), owns the engine |
| `TrayMenu.cs` | Stage ARC's dark tray menu renderer, also applied to submenus |
| `SettingsForm.cs` | Local settings GUI: navigation rail, card pages, live status pill (all parameters) |
| `Theme.cs` | Windows 11 dark palette, fonts, system accent colour, rounded-rect helpers, DWM dark title bar, framework dark mode via reflection |
| `Controls.cs` | Painted controls the framework lacks: `Card` (with row hairlines), `ToggleSwitch`, `Slider`, `NavItem`, `FlatBtn`, `StatusPill`, `RoundedCombo`, `RoundBox` |
| `MirrorEngine.cs` | Render loop (start/stop), display enumeration, live config reload |
| `Renderer.cs` | Swap chain + layout/crop geometry + shader pipeline (consumes `ICaptureSource`) |
| `ICaptureSource.cs` | Capture-source seam (FP16 SRV + size/HDR/cursor + acquire/recover/refresh) |
| `Capture.cs` | `DuplicationCapture` — DXGI Desktop Duplication (incl. optional cursor compositing) |
| `WindowCapture.cs` | `WindowCapture` — single window / fullscreen app via Windows.Graphics.Capture |
| `WindowEnum.cs` | Enumerate capturable windows + resolve a saved window by stable identity (exe+title) |
| `Shaders.cs` | HLSL (tonemap + crop UV + cursor blend) |
| `Win32Window.cs` | Borderless no-activate window + the cursor lock (position polling on its own below-normal thread) |
| `FrameMeter.cs` | Measures the source and present rates, and under vsync picks which source frames are copied |
| `MonitorNames.cs` | Friendly EDID monitor names (CCD `QueryDisplayConfig`) + current refresh rate (`EnumDisplaySettings`) |
| `MirrorConfig.cs` | Render config (`mirror_config.json`) |
| `GpuInfo.cs` | Adapter enumeration, software-renderer detection, per-app GPU preference |
| `AppSettings.cs` | App config (`app_settings.json`: autostart, remembered window state) |
| `AppIcon.cs` | Loads the embedded app icon for tray + window |
| `WasapiInterop.cs` | The WASAPI surface the audio bridge needs: COM interfaces in vtable order, `ActivateAudioInterfaceAsync`, PROPVARIANT packing |
| `AudioBridge.cs` | Captures one application's (or one device's) rendered audio and plays it to the capture card's endpoint |

## Where the settings live

`%LOCALAPPDATA%\UCMIROR\` holds `mirror_config.json`, `app_settings.json` and
`mirror.log`. Before v1.13.0 they sat beside the executable, which meant every update started
from defaults - each version installs into its own folder and the old settings stayed with the
old build. On first run anything found beside the executable is copied forward once, never
moved, and never over the top of a file already in the profile. Local rather than roaming
because the settings are machine-specific: which monitor, which GPU, which cores.

## Configuration — `mirror_config.json`

Read live (mtime polling — `FileSystemWatcher` misses atomic writes). The file is the
**single source of truth**: the GUI writes it, the render loop reads it live, and anything
that edits the file by hand is picked up the same way.

**Live keys** (apply immediately): `tonemap_enabled`, `operator`, `source_peak_nits`,
`target_paperwhite`, `exposure`, `saturation`, `contrast`, `gamma`, `content_offset_y`,
`present_mode`, `vsync`, `layout_mode`, `crop_x`, `crop_y`, `crop_w`, `crop_h`,
`show_cursor`, `keep_awake`.

`present_mode` = `vsync60` (default) | `vsync30` — see [Present & frame pacing](#present--frame-pacing).
Anything else, including the `vsync` and `off` of older versions and an empty value, resolves to
`vsync60`; `"30"` is accepted as `vsync30`. The legacy `vsync` bool is still written for old
configs but no longer decides anything, and `fps_cap` / `auto_cap` (up to v1.7.0) are ignored.

The rate is enforced twice over: `Present(1)` should return on the target's vblank, and the app
additionally drops source frames before copying them once the 60 or 30 a second have been served.
The belt and braces are not redundant - a USB capture card or other virtual display often
completes the present immediately rather than on a vblank, and the mirror then free-runs
(measured at 190-240 fps against a 60 Hz card before v1.14.0). Dropping before the copy also
means frames the sink could never show cost no GPU work at all.

`layout_mode` only ever decides what happens to a *shape* difference between source and target —
the output window always covers the target display exactly. When the two are the same shape, every mode
but `crop_region` produces the identical picture, and the settings window and the log both say
so rather than leaving it to be discovered.

`tonemap_enabled`, `operator`, `source_peak_nits` and `target_paperwhite` are only in effect for
an **HDR** source — see [Colour pipeline](#colour-pipeline--hdr-vs-sdr-source).

`keep_awake` (default `true`) holds off display power-off + system sleep while the mirror is
running, via `SetThreadExecutionState(ES_CONTINUOUS | ES_SYSTEM_REQUIRED | ES_DISPLAY_REQUIRED)`
on the render thread. It's set once the render loop actually starts (after source/target
resolve), toggled live on config reload, and cleared on stop — and because the hold is bound to
the render thread, Windows releases it automatically if that thread ever exits.

**Structural keys** (need a render restart): `output_bit_depth`, `capture_mode`, `window_exe`,
`window_title`, `source_display`, `target_display`, `cpu_affinity`,
`render_gpu`, `high_perf_gpu`.

`capture_mode` = `monitor` (default) or `window`; in window mode the source is the window matched
by `window_exe` + `window_title` (stable identity) instead of `source_display`.

`render_gpu` = `auto` (default) | `high_performance` | an adapter index — see
[Which GPU renders the output](#which-gpu-renders-the-output).

### Audio keys

| key | default | meaning |
|---|---|---|
| `audio_enabled` | `false` | forward audio at all |
| `audio_source` | `process` | `process` (one application) or `device` (a whole output's mix) |
| `audio_process` | `""` | executable name without `.exe`, or a numeric process id |
| `audio_include_tree` | `true` | include the target's child processes |
| `audio_output` | `""` | endpoint id or any part of the playback device's name; empty = default device |
| `audio_latency_ms` | `80` | ring buffer, clamped to 20..500 |
| `audio_bits` | `32` | `32` = float, `16` = PCM; `process` mode only |

These are neither live nor structural - see
[A third class of config key](#a-third-class-of-config-key).

`crop_*` are in 0..1 of the source and only used when `layout_mode = crop_region`.
`cursor_block` keeps the mouse off the target display, live. Since v1.21.0 there is one output
window - borderless, covering the target exactly - and the cursor lock is this separate switch
rather than the difference between two output modes. A config written before then has no
`cursor_block` and follows `output_mode` instead (`fullscreen_block` = on, `borderless` = off),
so nobody's earlier choice changes; the settings window keeps writing `output_mode` to match, for
older versions reading the same file. `windowed` and `exclusive` were removed in v1.7.0 and
resolve to `fullscreen_block`.

## Capture throttle (window mode)

WGC delivers every frame the source window presents unless told otherwise. When the render
device is on a different GPU from the game - the iGPU setup - each delivery is a full frame
copied off the game's GPU and across the bus, and at a high game frame rate most of them are
dropped by the pacer straight afterwards. The cost lands on exactly the GPU the iGPU setup is
meant to spare.

`GraphicsCaptureSession.MinUpdateInterval` (build 26100) moves the drop to before the copy.
`WindowCapture.ApplyThrottle` sets it to **half** the output period. The full period looks like
the obvious value and is wrong: capture can only deliver frames the game drew, so the interval
is effectively rounded up to a whole number of game frames, and a 61 fps game under a 16.7 ms
throttle would be delivered at 30.5 fps. At half the period the worst case across every game
rate from 60 to 400 fps is exactly the output rate, while a 144-240 fps game still has half its
frames never copied at all (two thirds to three quarters at vsync 30).

### Tight limit (`capture_limit_tight`)

An opt-in controller in `WindowCapture` (`TrackDelivery`, `StartProbe`, `FinishProbe`,
`Backoff`), fed one timestamp per delivered frame before the pacer sees it. It is model-free:
it lifts the limit to 1 ms for 250 ms, takes the gaps between deliveries as the rounding step,
and sets the limit to `(k - 0.5) x median` with `k = floor(output period / (p97 gap x 1.1))`.
It keeps that only if it rounds to fewer deliveries than the safe limit, re-measures every 10 s
while tightened (30 s when there was no room), and falls back to the safe limit on a delivery
rate below the output rate or two over-long gaps within 2 s. State lives under a lock: deliveries
arrive on the capture thread, toggles on the render thread.

The throttle follows `present_mode` live through `ApplyLiveConfig`, and on builds without the
property it is skipped with a log line; capture is otherwise unchanged.

## Audio forwarding

Separate from everything above. The picture and the audio share a config file, a log and a
start/stop, and nothing else: audio runs on its own thread, and every call into it from the
engine is wrapped so that a failure to forward audio is a log line rather than a stopped
mirror.

### Why not Windows' "Listen to this device"

Listen is a recording feature, so it can only forward an *input*. Making it carry an
application's audio means sending that audio out to a DAC and back in again, and what arrives
at the capture card is a round trip through that hardware - its output stage, its analogue
path, its ADC. That processing is not a misconfiguration to be corrected; it is the only thing
Listen is able to forward.

### What happens instead

| Mode | How | Scope |
|---|---|---|
| `process` | `ActivateAudioInterfaceAsync` on the `VAD\Process_Loopback` pseudo-device with `AUDIOCLIENT_ACTIVATION_PARAMS` | one application and, by default, its children |
| `device` | ordinary WASAPI loopback on the default playback endpoint | that device's whole mix |

Per-process loopback is the only route Windows offers to one application's render stream
without a virtual audio cable, and it arrived in Windows 10 version 2004 (build 19041). The
capture is initialised and then rendered to the target endpoint in shared mode with
`AUDCLNT_STREAMFLAGS_AUTOCONVERTPCM | SRC_DEFAULT_QUALITY`, which puts the sample-rate and
channel conversion inside Windows rather than in a resampler this app would have to own.

The process-loopback path chooses its own format, so float is tried first and 16-bit PCM is
the fallback. It also tries with and without `EVENTCALLBACK`: a stream initialised with that
flag will not start without a handle, so if the handle is refused the client is discarded and
re-initialised for plain polling. A flag that cannot be honoured is not a fallback.

### Two clocks

The source and the capture card run on separate crystals, and no buffer size fixes a rate
difference - it only decides how long it takes to matter. Capture and render are polled from
one thread (so the ring between them needs no lock), on the capture event where there is one,
with a timeout so a silent source cannot stall the loop:

- The ring holds `audio_latency_ms` of slack and playback starts at half full, leaving room to
  drift either way.
- **Card faster than source:** the shortfall is topped up with silence to keep the device's own
  buffer around half full. Left unfed the device would sit near empty and break up on every
  period; this pays the error off as a brief silence now and then.
- **Card slower than source:** the ring fills and the *oldest* audio is dropped. What is being
  mirrored is live, so the recent samples are the ones worth keeping.
- **Application silent:** process loopback emits nothing at all, so the device is fed silence
  rather than left unfed, and the ring re-primes before real audio resumes.

Simulated over ten minutes at 3 ms resolution: at 100 ppm of clock difference the device never
runs dry and no correction is audible; at a pathological 1000 ppm, a tenth of a millisecond of
inserted silence. Corrections are reported to the log at most once every 30 seconds, and only
when there were any.

### A third class of config key

`MirrorConfig` sorts keys into `LiveKeys` (applied mid-frame), `StructKeys` (applied on a
render restart) and now `AudioKeys`. Audio keys restart the audio bridge alone - the engine
exposes `RestartAudio()` for exactly this - so changing one never costs a render restart.

## Which GPU renders the output

The render device is created on an explicit adapter, never on "whatever D3D picks", and which
adapter that is depends on the capture source:

- **Monitor source.** Desktop Duplication is adapter-bound: `DuplicateOutput1` only works from
  a device on the adapter that drives the source monitor. There is no choice to make, and
  `render_gpu` is ignored with a line in the log saying so.
- **Window source.** WGC hands the image over through the DWM, which works across adapters, so
  the device can sit anywhere. `render_gpu = auto` puts it on the **target's** adapter, so the
  present is same-adapter and no finished frame is ever copied between GPUs.
  `high_performance` picks the adapter with the most dedicated video memory (the discrete GPU on
  a hybrid machine) instead, accepting a cross-adapter present if the target hangs off another
  GPU. An index picks one outright. Anything unhonourable falls back to `auto` and is logged —
  a mirror on the wrong GPU beats a mirror that will not start.

Every session logs the adapter it rendered on and why (`Output rendered by: ... [reason]`).
Microsoft's own PCI vendor ID (0x1414) is treated as a software renderer — the Basic Render
Driver, WARP and the Remote Display Adapter all use it, and all three mean the CPU is drawing
every pixel. That is logged as a warning and shown on the GPU page, because it is otherwise
indistinguishable from a slow GPU: the frame rate is low while the GPU sits idle.

### Windows settings the GPU page surfaces

Neither is an app setting; the app reads the current value and writes it on request.

| Setting | Where | Needs |
|---|---|---|
| Per-app graphics preference | `HKCU\Software\Microsoft\DirectX\UserGpuPreferences`, value = exe path, data `GpuPreference=2;` | nothing; read at next launch |

Hardware-accelerated GPU scheduling was offered here up to v1.7.0 and has been removed: it is
a machine-wide Windows setting that needs elevation and a reboot, which is not something an
application should be presenting as one of its own.

## Output path

`FlipDiscard`, 2 buffers, and `IDXGIDevice1.MaximumFrameLatency = 1` — one queued frame instead
of DXGI's default three, because every queued frame is a frame of delay between grabbing the
picture and it reaching the capture card.

The output window is borderless, covers the target display exactly, sits above everything else
on it, never takes focus and is never resized. When the render size equals the display's mode the
swap chain is created with `DXGI_SCALING_NONE`; otherwise with `DXGI_SCALING_STRETCH`, scaled on
the way out.

That window is everything Windows needs for **direct scan-out** (independent flip), where the
mirror's frames go to the display as they are, with no compositing pass in `dwm.exe`. Whether it
actually happens depends on three things the window cannot control, and the log names whichever
apply at session start (`Direct scan-out: possible` / `not possible, because ...`):

- the render size must equal the display's mode;
- the output must not be 10-bit on an 8-bit display;
- the output must be rendered on the GPU that drives the display - not the case when rendering on
  integrated graphics with the capture card on the discrete GPU.

Windows' show/hide animation is switched off for the window (`DWMWA_TRANSITIONS_FORCEDISABLED`),
so starting, stopping and recovering cost no fade frames in `dwm.exe` and show no fade on stream.

## Log

`mirror.log` in `%LOCALAPPDATA%\UCMIROR\` lists every output at render start (index, name, resolution,
color space, adapter) — the basis for display selection and HDR detection.

## Packaging

Laid out the way Creative Stage Arc is: one project folder, code grouped by area (`Audio/`,
`Capture/`, `Render/`, `Shell/`, `UI/`), `Assets/`, `installer/`, and `build.bat` at the root.
Namespaces were left as they were, so moving the files changed no code. (In v1.24.0 the namespace, like everything else, was renamed from `RedrixMirror` to `UCMIROR`.)

- `build.bat` - one straight run: `dotnet publish` self-contained single-file (win-x64) to
  `publish\`, then Inno Setup to `dist\UCMIROR-x.y.z-Setup.exe`. `set VERSION=` at the top
  is stamped into both. Without Inno Setup it builds the app only and says how to get the rest.
  It skips its closing pause when `CI` is set, as it is on GitHub's build machines.
- `installer/UCMIROR.iss` - Program Files install (all users, or just me without admin), a
  fixed `AppGuid` so each version updates the last in place, `AppMutex` +
  `CloseApplications=force` to close the running app and reopen it after an update. Start at
  sign-in is the same `HKCU\...\Run\UCMIROR` value the app's own setting writes; the
  installer's checkbox is set from that value, not from the last install's choice. It removes the
  per-user install of v1.21.0 and earlier (its own `AppGuid`) before installing, and puts back a
  start-at-sign-in entry that copy had. The uninstaller removes the Run value and asks before
  deleting `%LOCALAPPDATA%\UCMIROR`.
- `installer/default_config/mirror_config.json` - the starting config the installer places beside
  the exe (`onlyifdoesntexist`), which `UserData.MigrateFromAppFolder` copies into the settings
  folder on first run.

