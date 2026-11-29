# Roadmap

> Up to v1.23.0 this app was called **Redrix Mirror**; older entries keep the old name.

> Entries below v1.7.0 are kept as written when they shipped, and some no longer describe this
> build. The scaling modes and the `windowed` and `exclusive` output modes were **removed in
> v1.7.0**; the frame cap (`fps_cap` / `auto_cap`) and the GPU-scheduling toggle were
> **removed in v1.8.0**. The HTTP control agent and its OBS browser dock were **removed in v1.5.5**, so the app
> opens no port and serves no page. The sleep-based frame pacer described under v1.4.0 was
> **replaced in v1.6.0**: the cap no longer waits for anything.

## Done in v1.24.0 ✓

- **Renamed to UCMIROR (Universal Capture Mirror)**, with an installer that replaces Redrix
  Mirror and settings and sign-in start carried over.

## Done in v1.23.0 ✓

- **Quick settings in the tray menu**: source monitor, window, target monitor, 60/30 fps and HDR
  tone mapping, in Stage ARC's dark menu style.
- **Stage ARC-style setting rows** with short hints, rounded drop-downs and inputs.
- **Monitor-mode cursor** drawn correctly for Windows 11's sized and coloured pointers.

## Done in v1.22.0 ✓

- **Creative Stage Arc's window shape, tray menu and icon style**, following the Windows light/dark
  setting and accent colour.
- **Program Files installer** that updates in place, built by a Stage ARC-style `build.bat`.
- **Code grouped by area** in Stage ARC's folder layout.

## Done in v1.21.0 ✓

- **One borderless output** with **Keep the mouse off the target display** as a live switch,
  replacing the `fullscreen_block` / `borderless` choice.
- No show/hide animation on the output window, and a log line saying whether Windows can scan the
  mirror out directly - and if not, why not.

## Done in v1.20.2 ✓

- **Public repository** with automatic builds and releases, and full documentation.
- The update check reads this project's releases.

## Done in v1.20.0 ✓

- **Tight capture limit** (opt-in, live): measures how Windows rounds the capture limit and
  holds delivery to the fewest frames that keep 10% above the output rate, backing off at once
  if delivery falls short.
- **Five live settings made actually live** (`idle_skip`, `dither`, `tonemap_mode`,
  `highlight_desat`, `gpu_priority`).

## Done in v1.19.0 ✓

- **Window capture throttled at the source** (`MinUpdateInterval`, Windows 11 24H2): Windows
  no longer hands over, and copies across GPUs, frames the pacer would drop anyway. Set to
  half the output period so delivery can never fall below the output rate.

## Done in v1.18.0 ✓

- **An application's audio forwarded to the capture card**, taken from inside Windows rather
  than looped back through a DAC. Per-process loopback for one application, device loopback
  for the whole mix, with the clock difference between source and card absorbed by a ring
  buffer and paid off as brief silence rather than continuous break-up.
- **Audio is a third class of config key**, so changing an audio setting restarts the audio
  bridge alone and never the render.

## Done in v1.17.0 ✓

- **Fixed the keep-alive path bypassing the rate limit** - 451 fps measured against a 60 fps
  setting. It has its own rule now: the arrival path's warm-up and stand-aside exceptions
  protect a source frame, and a repeat has no source frame to protect.
- **An abandoned render thread is remembered, not forgotten.** It still owns the screen
  capture, so `Start()` now says so instead of failing with `E_INVALIDARG` eight times.
- **Teardown markers in the log**, so a hang during shutdown is localised.

## Done in v1.16.0 ✓

- **The window source honours `capture_format`**, so a non-HDR window is captured at 8 bits -
  half the bytes, which matters doubly when the frames are crossing between GPUs.
- **Cross-adapter rendering is detected and explained in the log**, with the three things that
  reduce it.

## Done in v1.15.0 ✓

- **Fixed the E_INVALIDARG crash**: `rgba8` was attempting an 8-bit duplication of an HDR
  source, which DXGI refuses. An HDR source now always gets FP16.
- **Fixed the leak on the error path** that made the failure permanent: a capture that failed
  to construct left a D3D11 device, a DXGI factory and every output undisposed, and a leaked
  output is itself a reason for the next duplication attempt to be refused.
- **"Stopped" carries the real cause** instead of "could not be restored".

## Done in v1.14.0 ✓

- **`present_mode` is `vsync60` or `vsync30`**, two fixed rates enforced by dropping frames
  before they are copied. The display's reported refresh is no longer used - a USB capture
  card reports one it does not pace presents to. `off` removed.
- **Render size below 640x480, `0` included, means 1920x1080**, so the default applies to an
  existing config and not only to a fresh one.
- **`gpu_priority` defaults to -7**, and the reflection now names the member it used or the
  type it searched.

## Done in v1.13.0 ✓

- **Settings live in `%LOCALAPPDATA%\RedrixMirror\`** and survive updates, with a one-time
  copy forward of anything an older version left beside the executable.
- **`gpu_priority` (default -2)**: ranks the mirror's GPU work below everything else's, which
  is the lever that actually targets hitching in a game - the hitches are two 3D applications
  taking turns on one GPU, not bandwidth.
- **`output_width` / `output_height` default to 1920x1080** and now do something: the mirror
  renders at that size and the swap chain scales on the way out.
- **Threading and CPU pinning can be used together.**

## Done in v1.12.0 ✓

- **Fixed `present_mode: off` never being uncapped** - the flip model needs
  `ALLOW_TEARING` on both the swap chain and the present, and that flag went out with VRR in
  v1.5.4.
- **CPU affinity is a grid of tick boxes**, CPU 0 included again, writing the list form
  `cpu_affinity` already understood.
- **The log reports the mirror's copy bandwidth** a few seconds into each session.

## Done in v1.11.0 ✓

- **Fixed an 8-bit capture buffer being put through the HDR maths** - the cause of `rgba8`
  blowing the picture out. The buffer's format decides the colour handling now, not the
  display's HDR mode.
- **`multi_threaded`** (off by default): the capture gets its own thread, mutually exclusive
  with `cpu_affinity`, each control disabling the other live. It does not reduce CPU; it
  overlaps the capture with the present, which only pays under vsync.

## Done in v1.10.0 ✓

- **CPU 0 is refused**, in the picker and in the engine. It services most device interrupts
  and the deferred work behind them, the GPU driver's included; crowding it leads to a
  display-driver timeout, not to smoother frames.
- **An SDR desktop is no longer duplicated as FP16.** `capture_format: auto` opens Desktop
  Duplication at the desktop's own 8-bit format unless the source is actually HDR - half the
  memory traffic per frame, and no conversion for the compositor.
- **`PSBlit`**: for an 8-bit SDR source with neutral settings the whole colour pipeline is the
  identity, so the shader is a texture read and nothing else.

## Done in v1.9.0 ✓

- **Fixed a cursor lock that injected mouse input 100 times a second.** Polling acted on
  position where the old hook acted on events, so a cursor parked on the blocked display was
  re-pushed every tick - and the push aimed off the desktop, so Windows put it straight back
  and the two fought forever. Candidate positions are now checked against the real monitor
  layout, and a cursor that has not moved is left alone. The likely cause of a game key
  sticking down.
- **Removed a WM_KEYDOWN handler that swallowed key presses while letting key releases
  through** - an asymmetry that can strand a key down in whatever had focus.
- **vsync now actually holds the target's refresh rate.** `Present(1)` is not honoured by
  every capture card, so the rate is enforced in the app as well, by dropping source frames
  before they are copied: 240 into 60 does a quarter of the work it used to.
- **The render thread is held at normal priority when pinned to a single CPU**, and
  `render_priority` gained `below`.
- **`output_width` / `output_height` removed** - declared, documented, and read by nothing.

## Done in v1.8.0 ✓

- **New icon**: two overlapping wireframe windows on a transparent background, in one colour,
  with a third state — red stopped, **orange** mirroring-but-nothing-arriving, green running.
  Separate artwork below 32 px so the tray icon stays readable.
- **Hardware-accelerated GPU scheduling removed** (a machine-wide Windows setting, not an app
  one), and **the frame cap removed**: `vsync` is the target's refresh rate, `off` is the
  source's rate, and those are the only two rates worth having.
- **Idle skipping backs off** to four wake-ups a second on a static source instead of twenty.
- **A second pixel shader** with none of the HDR pipeline in it, selected whenever the result
  would be bit-identical — which for an SDR source with default settings is always.
- **Windows' GPU preference follows the render-GPU setting** and defaults to off.
- **Layout mode says when it can do anything**, since it only ever decides what happens to a
  shape difference between source and target.
- **Autostart controls are reachable again** (lost with the Remote & startup page in v1.5.5).

## Done in v1.7.0 ✓

- **Bare bones:** the scaling settings are gone (one bilinear tap, as before v1.5.0), and the
  output modes are down to `fullscreen_block` and `borderless`. `windowed` and `exclusive`
  removed along with the exclusive swap-chain path.
- **Two things in `fullscreen_block` that cost the game frames**, neither visible as this
  process's own CPU time: the global `WH_MOUSE_LL` hook (every mouse event in the system
  marshalled through this process, 1000 a second, holding up the game's input) is now cursor
  polling at 100 Hz on its own thread; and the topmost window no longer takes activation, so
  starting the mirror cannot pull a full-screen game out of focus.
- **`cpu_affinity`** to confine the process to one core, or a list.
- The render target is only cleared when the image does not cover the whole back buffer.

## Done in v1.6.0 ✓

- **The render loop has one clock: the source.** It blocks only on the arrival of a frame, and
  the frame cap became an arithmetic decision about which frames go out rather than a sleep.
  Two clocks of similar period beat against each other, and that beat was the stutter under
  vsync and under any cap.
- **A cap near the source rate stands aside**, because the difference can only be paid in whole
  dropped frames. `auto_cap` targets the refresh rate exactly instead of two under it.
- **No spin tail and no `timeBeginPeriod(1)`** — about 290 wake-ups and 70 ms of busy-wait per
  second recovered at a 58 fps cap.
- **Window capture waits on `FrameArrived`** instead of polling `TryGetNextFrame`, which used
  to pin a core whenever nothing else in the loop happened to be blocking.
- **Cursor-only wake-ups and dropped frames cost no GPU copy**, and the swap chain queues two
  frames under vsync so `Present` stops holding the loop out of the next source frame.

## Done in v1.5.5 ✓

- **The HTTP control agent and the OBS browser dock are gone.** No `HttpListener`, no listening
  port, no embedded web page, and no URL ACL or firewall rule to grant. `install.ps1` clears the
  ones an older install left behind when it is run as administrator.
- **A GPU page in the settings window.** Every adapter DXGI reports, with the one rendering the
  output marked and a software renderer called out as such; `render_gpu` to choose the adapter
  for a window source; Windows' per-app graphics preference; and hardware-accelerated GPU
  scheduling, moved here from Sync & frames.
- **No scaling on the output swap chain** in the borderless and full-screen modes
  (`DXGI_SCALING_NONE`), so the buffer can be scanned out directly rather than composited.

## Done in v1.5.0 ✓

- **Windows 11 dark settings window**: navigation rail, card-based pages, painted slider and
  toggle controls (the stock TrackBar cannot be made dark), DWM dark title bar and rounded
  corners, system accent colour, and a live status pill showing the measured frame rate and the
  present mode actually in force.
- **Rebranded to Redrix Mirror** across the app, installer, scripts and docs, with the upstream
  attribution kept in LICENSE. The build and install scripts are the proven 1.4.0 ones with only
  the names changed.
- **Fully English source**: the remaining German comments, log lines and UI strings are translated.

## Done in v1.4.0 ✓

- **Frame pacing is configurable instead of a single VSync bool.** `present_mode`
  (`vsync` | `off` | `vrr`) plus `fps_cap` (0 = unlimited, fractional allowed). `vrr` presents
  with `DXGI_PRESENT_ALLOW_TEARING` on a swap chain created with the matching flag — the
  prerequisite for a G-Sync/FreeSync target to track the source rate, which the vblank-bound
  present could never offer. The flag is requested at session start for every output mode except
  `exclusive` (DXGI forbids it there), so switching present mode stays live.
- **The cap paces before the grab, not after it**, so limiting the rate costs no latency, and it
  uses a deadline chain + 1 ms timer period + spin tail instead of a bare `Thread.Sleep` (which
  undershoots badly at Windows' default timer granularity). *(Superseded in v1.6.0: the cap no
  longer waits at all.)*
- **Measured present rate** surfaced in the status pill and the log; refresh rate added to both
  monitor pickers.

## Done in v1.3.2 ✓

- **Correct colour maths for an SDR source.** DXGI Desktop Duplication and Windows.Graphics.Capture
  return `R16G16B16A16_FLOAT` frames in **linear scRGB regardless of the display's HDR state**
  (measured, not assumed). The shader used to sRGB-decode that buffer whenever the display reported
  SDR, applying a second gamma and crushing the picture (mid-grey 128 → 55). The shader's input
  contract is now explicit — `SrcIsLinear` (buffer encoding) and `SrcScale` (buffer value → white
  point) instead of one overloaded `InputIsHdr` flag.
- **Tone mapping derives its range from the source.** New `SrcPeak`, the source peak expressed in
  white-point units: HDR → `source_peak_nits / target_paperwhite`, SDR → `1.0`, i.e. no head-room,
  so the operator is skipped instead of squashing an already-finished SDR picture.
- **Live HDR re-detection.** New `ICaptureSource.RefreshSourceState()`, called periodically from the
  render loop and after every `Recover()` — a mode change is the most common cause of capture loss,
  and HDR on/off is exactly such a change. Toggling HDR no longer needs a render restart.

## Done in v1.3.1 ✓

- **Fixed a rare mid-stream `FailFast` crash in the window message pump.** The window procedure's
  delegate could be GC-collected while Windows was still dispatching to it (window and delegate
  formed a self-referential cycle), and a class-registration quirk made later windows reuse the
  first window's delegate. Replaced with a **process-wide static window procedure** (registered
  once, dispatch by HWND), eliminating both the collectible cycle and the dangling-pointer path.
  Distinct from the v1.2.2 capture-loss crash.

## Done in v1.3.0 ✓

- **Window / fullscreen-app capture** — a second source mode next to whole-monitor capture, built
  on **Windows.Graphics.Capture** (`WindowCapture` behind a new `ICaptureSource` seam, so the
  tonemap/layout/present pipeline is unchanged). Mirrors a single window picked by stable identity
  (exe + title, replug-proof like the monitor selection). Wired through Settings, the OBS dock,
  the HTTP agent (`/windows`), and the Cockpit. No injection → anti-cheat-safe and cross-GPU
  robust. Doesn't expose the desktop on alt-tab.

## Done in v1.2.2 ✓

- **Self-healing capture** — when DXGI Desktop Duplication is lost (`DXGI_ERROR_ACCESS_LOST`:
  source mode change, fullscreen app, UAC secure desktop, cross-GPU hiccup), the engine first
  retries the duplication a few times; if that fails it tears down and **rebuilds the entire
  render chain** (device + capture) under a supervisor loop with exponential back-off and a retry
  cap. Fixes the rare mid-stream **crash** where a failed re-grab left a dangling capture, the
  next native D3D call hit freed memory (an access violation managed `try/catch` can't intercept),
  and the whole process fast-failed and vanished.

## Done in v1.2.1 ✓

- **Smooth cursor in `fullscreen_block`** — the mouse-lock's low-level hook moved off the
  vsync-bound render thread onto its own dedicated, fast-pumping thread. The cursor stays
  smooth at full polling rate (no more render-cadence throttling) while the mouse is still
  locked out of the target display.

## Done in v1.2.0 ✓

- **Keep the PC awake while mirroring** — the mirror now holds off display power-off and system
  sleep while it's running (`SetThreadExecutionState`, like a video player), so the capture-card
  display can't drop out because Windows blanked the screen. On by default, live-toggleable from
  Settings and the OBS dock, and released automatically when mirroring stops.

## Done in v1.0.2 ✓

- **Single-instance guard** — a second launch (or a stray double autostart) no longer creates a
  second tray icon + HTTP agent; it brings the running instance's settings to the front and exits.
- **Autostart unified on one mechanism** — installer and the Settings checkbox now both manage the
  same `HKCU\…\Run` value, so they can't create a double autostart and the checkbox always reflects
  reality. (Previously: installer = Startup-folder shortcut, Settings = Run value → could double up.)
- Tray icon shows status (green = mirroring, red = stopped); version in the settings title bar;
  About section (version / copyright / MIT / GitHub link); GitHub update check (notify only).

## Done in v1.1.0 ✓

- **OBS browser dock** — the HTTP agent serves a small control page (status, start/stop, monitor
  pick, live crop & image sliders) at `/` and `/dock` that you can add as an **OBS custom browser
  dock** or open in any browser. Same-origin → no CORS, no extra hosting. Reaches everyone who runs
  OBS, no separate app needed.

## Later / nice-to-have

- **Code signing** — sign the installer + exe (Authenticode) to remove the Windows SmartScreen
  "Windows protected your PC" warning on first run.
- **DisplayFusion profile hook** — optionally load a monitor profile when the mirror starts, so
  the capture-card display is activated automatically before mirroring.
- **In-app auto-update (optional)** — beyond the current notify-only check, optionally download &
  launch the new installer from within the app.
