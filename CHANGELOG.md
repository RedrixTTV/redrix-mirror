# Changelog

> Up to v1.23.0 this app was called **Redrix Mirror**. The entries below that version are kept as
> they were written, under the old name.

## v1.24.0 - Renamed to UCMIROR (Universal Capture Mirror)

Redrix Mirror is now **UCMIROR - Universal Capture Mirror**, a name that says what the tool does.
**Nothing else changed**: every page, setting, toggle and tray item works exactly as in v1.23.0.

### What is renamed
- **The app**: `UCMIROR.exe`, shown as UCMIROR in the window, the tray, Installed apps and the
  Start menu, with "Universal Capture Mirror" under the name in the sidebar.
- **The downloads**: `UCMIROR-1.24.0-Setup.exe` (installer) and `UCMIROR-1.24.0.exe` (portable).
  `build.bat` now puts both in `dist\`.
- **Where it installs**: `C:\Program Files\UCMIROR` (or your user's programs folder).
- **Your settings folder**: `%LOCALAPPDATA%\UCMIROR`.
- **The start-at-sign-in entry**, the project, the installer script and the code namespace.

### Coming from Redrix Mirror
- **Run the UCMIROR installer as normal.** It closes Redrix Mirror, removes it (the Program Files
  install, and the per-user copy from v1.21.0 and earlier) and installs UCMIROR in its place.
- **Your settings come with you**: on first start UCMIROR copies them from
  `%LOCALAPPDATA%\RedrixMirror`. That folder is left as it was; delete it whenever you like.
- **Start at sign-in carries over** under the new name, whether the installer or the app set it.
- The portable exe does the same settings and sign-in carry-over on its first start.


## v1.23.0 - Tray quick settings, Stage ARC setting rows, cursor fix

### Fixed
- **The mouse cursor in monitor mode** showed up tiny inside a black box. Windows 11 hands over
  sized and coloured pointers (and some others) as a "masked colour" shape on a canvas much
  bigger than the arrow, where most of the canvas means "leave the screen alone". That part was
  being drawn as solid black. It is now see-through, so the cursor looks as it does on your screen.

### Tray menu
- **Quick settings**, like the extra choices in Creative Stage Arc's tray menu:
  - **Source monitor ▸**, **Window ▸** and **Target monitor ▸**, listing what is connected or open
    right now, with the current choice ticked. Picking a monitor or a window switches the source
    mode to match, as picking a window in Settings always has.
  - **60 fps / 30 fps** (the present mode) and **HDR tone mapping**, which apply live.
  - They write the same settings the settings window does. A new source, window or target while
    mirroring restarts the render for you; an open settings window reopens so it shows the change.
- **The menu now looks exactly like Stage ARC's**: always its dark menu, colour for colour, with
  submenus drawn the same way. It no longer turns light in Windows light mode. The tick uses your
  Windows accent colour rather than orange.

### Settings window
- **Settings are laid out as Stage ARC's are**: each card is a list of rows with the name and a
  short hint on the left, the control on the right, and a thin line between rows.
- **Shorter text.** The long explanations under settings are cut down to a line or so each. The
  full explanations are still in the user guide.
- **Rounder shapes**: rounder cards, buttons in Stage ARC's style, and rounded drop-downs and
  number boxes with a thin chevron and an accent underline when focused. Drop-downs are still
  real drop-downs.
- No setting, toggle, button or page changed in what it does. With the text taken out, the page
  code is identical to v1.22.0.


## v1.22.0 - Creative Stage Arc's shape, installer and layout

A restructure and a new look. **Nothing about what Redrix Mirror does has changed**: every page,
setting, toggle and button is the same, wired the same way. Of the 25 source files, the 20 that
hold the mirroring, capture, audio, settings and update code are byte-for-byte identical to v1.21.0;
only the window, its controls, the theme and the tray menu were touched.

### A new look
- **The settings window takes Creative Stage Arc's shape**: a sidebar with the app badge, the
  pages and the mirroring status at its foot; a large page heading with a one-line description;
  rounded cards; and Stage ARC's toggles, sliders, buttons and navigation.
  - The Start / Stop mirroring, Restart render and Close buttons now sit at the top right of every
    page.
  - The status moved to the foot of the sidebar, with a dot that matches the tray icon.
  - Same pages, same names, same settings.
- **It follows your Windows theme.** Light or dark to match Windows, in your Windows accent colour
  rather than a fixed one, with the title bar to match. Before, it was always dark.
- **The tray menu is drawn like Stage ARC's**: rounded, with hover highlights, thin separators and
  Windows 11 corners, in dark or light to match Windows. Same items.
- **New icon**: a white wireframe TV on a red badge, in the style of Stage ARC's. The tray icon is
  the same badge, green while mirroring, orange while starting and red when stopped.

### Installs to Program Files, and updates in place
- **`build.bat` works like Stage ARC's**: double-click it and it builds the app into `publish\`
  and the installer into `dist\RedrixMirror-Setup-x.y.z.exe`. The version is set at its top.
  `publish.ps1`, `install.ps1` and `installer\build_installer.ps1` are gone.
- **The installer installs to Program Files** - or, if you choose "just me", without admin - and
  runs the app from there.
- **Each new installer updates the existing install in place**: same folder, shortcuts and
  options, closing the app first and reopening it afterwards.
- **Start at sign-in** in the installer and in the app's settings are the same switch, and the
  installer shows what is actually set.
- **Uninstalling** asks whether to delete your settings too.
- **Upgrading from v1.21.0 or earlier**, the installer removes the old per-user copy in
  `%LOCALAPPDATA%\Programs`, keeping your settings and your start-at-sign-in choice.
- The installer is now named `RedrixMirror-Setup-x.y.z.exe`.

### Layout
- **The code is grouped by area**, as in Stage ARC: `Audio/`, `Capture/`, `Render/`, `Shell/`,
  `UI/`, `Assets/` and `installer/`, with `build.bat` at the root. Files were moved, not changed:
  their history follows them.

## v1.21.0 - one borderless output, with the mouse block as its own switch

### Borderless and the mouse block, merged

`fullscreen_block` and `borderless` were always the same window - borderless, covering the
target display exactly - and the only difference was the cursor lock. So the lock is now its own
setting, **Keep the mouse off the target display** on the Source & target page, and there is one
output mode: borderless, with or without the block.

- **It applies live.** Switching it on or off no longer needs a render restart.
- **Nothing changes for existing setups.** A config from an earlier version has no `cursor_block`
  yet, and follows its `output_mode` instead: `fullscreen_block` keeps the block on, `borderless`
  keeps it off. The settings window keeps writing `output_mode` to match, so an older version
  reading the same settings file still behaves the same.

### Making the output as cheap as it can be

The output window was already about as lean as a window can be: no border, no background
painting, no work outside the draw. Two things were left:

- **No fade animation.** Windows fades a new window in and out by default, which is `dwm.exe`
  compositing extra frames on the GPU driving the capture card every time the mirror starts,
  stops or recovers - and a visible fade on stream. It's switched off for the mirror's window.
- **The log now says whether Windows can show the mirror directly.** Direct scan-out puts the
  mirror's frames on the display with no compositing pass in `dwm.exe` at all - the cheapest
  path to the card. The window always qualifies; three settings decide the rest, and the log
  names whichever is in the way: the render size not matching the display's mode, 10-bit output
  on an 8-bit display, or rendering on a different GPU from the one driving the display.

### Docs

- The architecture notes said the swap chain never scales. It does whenever the render size
  differs from the display's mode; corrected.

## v1.20.2 - a broken settings card, and a white taskbar icon

The first public release, at [github.com/RedrixTTV/redrix-mirror](https://github.com/RedrixTTV/redrix-mirror).

### Published
- **The update check now reads this project's releases.** It used to ask the original
  project's repository, whose version numbers belong to a different program.
  **About → Check for updates** links here, and the About page credits the original with a
  link of its own.
- **Builds and releases are automatic.** Every push is built on a GitHub Windows machine, and
  publishing a release on GitHub builds that version and attaches the installer and portable
  exe to it. The build refuses a release whose tag doesn't match the app's version.
- **New documentation:** a user guide covering every setting, a performance and troubleshooting
  guide, a configuration reference generated from the code, and a building guide.
- The README logo was the original project's; it's Redrix Mirror's own mark now.

### Fixed
- **New installs got 10-bit output after all.** The installer's starting config still said
  `output_bit_depth: 10`, and on first run it's copied into your settings, overriding the 8-bit
  default from v1.19.1. Both shipped config files now say 8. An existing config isn't touched;
  check **Source & target → Bit depth** if you've used an older version.

- **Fixed: the Capture limit card on the Sync & frames page overlapped the Threading card.**
  The card added in v1.20.0 was never closed, so the next card's contents were drawn into the
  same box - two toggles on top of each other. The build checks now include one that fails if
  any settings card is left open before the next begins, on every page.
- **The taskbar and exe icon is now white.** The tray icon keeps its colours - red stopped,
  orange starting, green mirroring - since there the colour is the point.
- The Threading card no longer refers to "present mode off", which was removed in an earlier
  version; the present always waits for vsync now, in both vsync 60 and vsync 30.

## v1.20.1 - a settings race, and a quieter cursor block

A pass over the whole application for anything other than the GPU. Most of it was already
lean: the render loop waits inside the kernel rather than spinning, the config file is checked
four times a second, the tray refreshes once a second, and nothing raises the system timer
resolution. Two things were worth changing.

### Fixed: dragging a slider could briefly reset live settings to their defaults

Every slider tick rewrote `mirror_config.json`, and a plain overwrite empties the file before
refilling it. The mirror polls that file while running, and a read that landed in between saw a
broken file - and the loader's answer to a broken file was **the defaults**. The live reload
then applied them: tone mapping, vsync 60/30, GPU priority, the capture limit, all flipped to
default for a moment and back on the next poll.

- Settings are now written to a temporary file and swapped into place in one step, so a reader
  sees the old file or the new one, never half of either. Same for `app_settings.json`.
- A failed read is retried briefly before giving up.
- The live reload skips a file it cannot read and tries again on the next poll, instead of
  treating "unreadable" as "defaults".

### The cursor block stops polling hard when the cursor cannot reach the card

In `fullscreen_block` the cursor block checked the mouse 100 times a second, always. Most of
the time a game is running the cursor cannot get onto the capture card at all - the game has
hidden it, or confined it to its own window - so those were 100 wake-ups a second on the CPU the
game was using, for nothing. It now checks 10 times a second while the cursor is hidden or
clipped away from the card, and goes back to 100 the moment it could reach it (alt-tab, a menu),
at most a tenth of a second later. It never moves the cursor any more often than before.

## v1.20.0 - a tight capture limit, as a toggle

### Tight capture limit (Sync & frames page, off by default, live)

v1.19.0 limits window capture to twice the output rate. That margin is there because capture can
only hand over frames the game actually drew, so any limit gets rounded up to a whole step; at
twice the rate the rounding can never leave the mirror short. The cost of the margin is that a
fast game still has up to twice as many frames copied off its GPU as the mirror uses.

The tight limit takes the margin back. It does not assume how Windows rounds - to whole game
frames, or to whole monitor refreshes; the evidence points both ways - it measures it instead:

- Now and then the limit is lifted for a quarter of a second, and the gap between deliveries is
  recorded. That gap is the step the limit gets rounded in, whatever causes it.
- The limit is set so deliveries land every *k* steps, with *k* the largest that still keeps
  10% above the output rate, planned from the **slowest** gaps measured, not the typical ones.
- A limit only counts as tighter if it actually rounds to fewer deliveries. If not, the safe
  limit stays and the next measurement is 30 s away rather than 10.
- It backs off to the safe limit at once if the delivery rate drops below the output rate, or
  if two gaps longer than an output frame happen within two seconds. Two back-offs in a minute
  hold the safe limit for a minute, so a game that keeps changing pace is not probed in a loop.

Simulated against both rounding models, steady and uneven (VRR) frame times, and a game that
changes pace mid-session, over 60 s each:

| game | frames copied, safe | tight | stutters |
|---|---|---|---|
| 100-180 fps, steady or VRR | as before | ~1% more (the measuring) | none |
| 200 fps | 100-120/s | 71-120/s | none |
| 240 fps | 120/s | 85/s (-29%) | none |
| 300 fps | 100-120/s | 81-85/s | none |
| 240 -> 100 fps suddenly | - | backs off | one repeated frame |

The first draft of this failed that simulation twice: planning from the 90th-percentile gap let
uneven VRR frame times through as a stutter every two or three seconds, and a limit that rounded
to the same rate still paid for measuring every ten seconds. Both are fixed above.

### Fixed: five "live" settings that were not live

`idle_skip`, `dither`, `tonemap_mode`, `highlight_desat` and `gpu_priority` were listed as live,
and the settings window said so, but the live reload never copied them - a change did nothing
until a render restart. They apply live now, and a GPU priority change is pushed to the device
and logged.

## v1.19.1 - 8-bit output by default, because dwm.exe was paying for 10

dwm.exe was using noticeably more CPU and GPU with mirroring on. One cause was entirely
avoidable: the output defaulted to a **10-bit** swap chain, and a capture card's display is an
**8-bit SDR** desktop. Every frame the mirror presented gave Windows a conversion to do before
it could reach that desktop - compositor work, 60 times a second, on the GPU driving the
capture card - and the card then reduced the result to 8 bits for USB regardless.

- `output_bit_depth` now defaults to **8**. The shader already dithers to whichever depth is
  in use, so the rounding happens there, once, rather than in the compositor.
- **Saved settings are kept between versions, so an existing config that says 10 still says 10.**
  Change Bit depth to 8 on the Source & target page and restart the render. The log now says
  so at session start whenever a 10-bit output meets an SDR target.
- The log also warns when the render size differs from the target display's mode: scaling
  on the way out can keep Windows compositing the target for the same reason.

The Bit depth setting has an explanation underneath it in the settings window now, too.

## v1.19.0 - stop copying frames the mirror was going to throw away

With the iGPU as the renderer, the main GPU still picked up extra load whenever mirroring was
on. Part of that is unavoidable - the game's GPU has to hand the picture over somehow - but a
large part of it was work done for nothing.

### What the main GPU was paying for

In window capture mode, Windows delivers every frame the game presents. With the render
device on the iGPU, each delivery is a whole 1440p HDR frame, about 30 MB, copied off the
game's GPU and across the bus. A game at 240 fps meant 240 of those a second - and the mirror
outputs 60. The pacer was throwing three of every four away, but only after the copy, so the
main GPU had already paid for all of them.

### What changed

Windows 11 24H2 added `MinUpdateInterval` to the capture session, which moves that decision to
*before* the copy. Redrix Mirror now sets it, and moves it with the sync setting when you
switch between vsync 60 and vsync 30.

It is set to **half** the output period, not the whole of it. Capture can only hand over frames
the game actually drew, so a throttle gets rounded up to a whole number of game frames. Set to
the full 16.7 ms, a game running at 61 fps would have been delivered every second frame - 30
a second against a 60 fps output, a visible stutter. At half the period the delivered rate can
never fall below the output rate for any game running at or above it. Checked across every
game rate from 60 to 400 fps:

| game fps | frames copied across, vsync 60 | vsync 30 |
|---|---|---|
| 100 | unchanged | -50% |
| 144 | -50% | -67% |
| 165 | -50% | -67% |
| 240 | -50% | -75% |
| 360 | -67% | -83% |

The log says at session start whether the throttle took effect. On Windows builds before 24H2
it cannot, and the log says that instead; nothing else changes.

### The other half, which is a cable rather than code

Every frame the iGPU finishes still has to be copied back to the main GPU when the capture
card is plugged into the main GPU: that adapter drives the display the mirror presents to, so
Windows copies each frame across and composites it there. Plugging the capture card into the
**motherboard's** video output instead puts that display on the iGPU, and the main GPU drops
out of the output side entirely.

### Also

- Built against the Windows SDK 26100 API surface so the new property is reachable; the
  runtime floor is unchanged (Windows 10 2004), and the call is version-guarded.
- In window mode the source rate shown in the log and status line is now the rate Windows
  delivers at, not the game's own frame rate, when the throttle is active.

## v1.18.0 - an application's audio, to the capture card, without the round trip

You had the USB DAC on "Listen" in Windows device settings, pushing audio to the capture card
that way, and wanted the raw application audio instead. Redrix Mirror now does that itself.

### Why "Listen" could never give you the raw audio

Listen is a recording feature. It can only forward an *input*, so the only way to make it
carry your game's audio is to send that audio out to the DAC and back in again. What reaches
the capture card is a round trip through that hardware: its output stage, its analogue path,
its ADC, and whatever each of those did to the signal. The DAC's processing is not an
accident of the setup - it is the only thing Listen can forward.

A new Audio page forwards the audio from inside Windows instead, before any hardware is
involved, and plays those same samples to the capture card's playback device. The application
keeps playing to its usual device, untouched and unaware. Nothing goes out to the DAC and
nothing comes back, so there is no processing to strip out.

### Two modes

**process** - one application's own audio and nothing else. This is what you asked for. It
uses per-process loopback (`ActivateAudioInterfaceAsync` on the process-loopback
pseudo-device), which is the only way Windows will hand one application's render stream to
another without a virtual cable. Needs Windows 10 version 2004 or later. "Include the
application's child processes" is on by default, because many games and nearly every launcher
play their audio from a different process than the one holding the window.

**device** - the whole mix of your default playback device. Still captured before the
hardware, so still not a round trip, but it is everything: notifications, browser, voice chat.
Kept as the fallback for anything the per-process path refuses.

### Two clocks, and what is done about them

The source and the capture card run on separate crystals. Nothing makes them agree, so the
bridge is built around that rather than hoping:

- A ring buffer holds `audio_latency_ms` of slack, 80 ms by default, and starts playing once
  it is half full so there is somewhere to drift in either direction.
- When the card's clock runs fast it consumes more than arrives, forever - no buffer size
  fixes a rate difference. The shortfall is paid off as a brief silence now and then rather
  than letting the device sit near empty and break up on every period.
- When it runs slow the ring fills, and the *oldest* audio is dropped. What is being mirrored
  is live, so the recent samples are the ones worth keeping.
- A paused application emits nothing at all through process loopback, so the device is fed
  silence rather than left unfed - a render client with nothing to play is at the mercy of
  whatever the driver does with a stale buffer.

Simulated over ten minutes: at a realistic 100 ppm of clock difference this costs no audible
correction at all, and at a pathological 1000 ppm, a tenth of a millisecond.

Sample rate and channel conversion is left to Windows (`AUTOCONVERTPCM`), so the capture card
gets its own preferred format without this app carrying a resampler it would have to get right.

### It cannot touch the picture

Audio runs on its own thread, with its own failure path, and every call into it from the
engine is wrapped. A device that disappears, an application that is not running, a format the
card refuses - each is a line in the log and nothing more. The audio settings are a third
class of config key alongside the live and structural ones: changing one restarts the audio
bridge only, so "Apply audio settings" never costs you a render restart.

If the application you name is not running when mirroring starts, the log says so and the
mirror runs as usual; start the application and press Apply audio settings.

### Settings

New keys in `mirror_config.json`, all under the Audio page:

| key | default | what it does |
|---|---|---|
| `audio_enabled` | `false` | off until you ask for it |
| `audio_source` | `process` | `process` or `device` |
| `audio_process` | `""` | executable name without .exe, or a process id |
| `audio_include_tree` | `true` | include the target's child processes |
| `audio_output` | `""` | the capture card's playback device; empty = default |
| `audio_latency_ms` | `80` | slack between the two clocks |
| `audio_bits` | `32` | 32 = float, 16 = PCM; process mode only |

## v1.17.0 — the 451 fps, and the thread that would not die

Your log answered both questions outright.

### `Capture cost: ... at 451 fps` against a 60 fps setting

The rate limit was never applied to one of the two paths that present.

With `idle_skip` off the loop deliberately re-presents the last frame to keep a capture device
fed, and that path - `keepAlive` - lost its rate limit in v1.8.0 when the frame cap was
removed, and did not get it back in v1.14.0 when the limit returned. The code's own comment
still claimed "the cap governs it just as it governs real frames". It did not. So the loop
presented on every pass, bounded by nothing but how fast it could spin: **451 fps measured
against a 60 fps setting**, every one of them a real draw and a real present, and at FP16
1440p that is the 12.7 GB/s your log reported.

Fixed, and the keep-alive now has its own rule rather than borrowing the arrival one, because
borrowing it does not work. The arrival path has two deliberate exceptions - present
everything until the source rate is known, and stand aside when the source is already at or
below the limit - and **neither makes sense for a repeat**. There is no source frame being
protected, because there is no source frame. My first attempt at this fix reused the arrival
rule and a simulation of a static source came back at 1000 fps, so the two are now separate.

A repeat also waits until a quarter-period *past* due before taking a slot, so a real frame
coming at the right moment always wins it. Simulated across source rates:

| source | limit | idle_skip | presents/s | real frames/s |
|---|---|---|---|---|
| 214 | 60 | off | 61.2 | 61.0 |
| 214 | 60 | on | 61.0 | 61.0 |
| static | 60 | off | 60.0 | 0 |
| 30 | 60 | off | 60.0 | 29.8 |
| 214 | 30 | off | 31.4 | 31.2 |

Related: the `Capture cost:` line was multiplying the *presented* rate by a full frame, which
overstated it - a repeat copies nothing. It now reports copies and presents separately, and
the session start logs `idle_skip`, `capture_format`, `multi_threaded` and `cpu_affinity`, so
the next log answers this without a round trip.

### "Render thread stopped." never appeared, and that is why nothing could restart

Between the working session at 23:42 and the failing one at 23:43 there is no shutdown line.
The old render thread never exited. `Stop()` waited four seconds, gave up, and set its
reference to null - so the thread kept running, still owning the Desktop Duplication for the
source output. DXGI allows one of those per output per process, so every subsequent attempt
failed with `E_INVALIDARG`, the supervisor spent its eight retries on something that could not
possibly succeed, and the log filled with a stack trace naming the symptom rather than the
cause.

A thread cannot be killed safely, so an abandoned one is now **remembered** instead of
forgotten: `Start()` checks for it and says plainly that a previous render thread still holds
the capture, rather than failing obscurely eight times. The wait is also longer (8 s), and
failing it is logged as the bug it is.

The teardown now logs three markers as it goes - stopping the capture thread, releasing the
capture and swap chain, releasing the device - so if one ever hangs again the log says where
instead of leaving it to be guessed.

**The likely cause of the hang is the 451 fps above**, with the present backed up behind a GPU
several times oversubscribed. Fixing the rate should stop it happening; the rest is so that if
it does, it is diagnosable and recoverable rather than terminal.

## v1.16.0 — halving what crosses between the GPUs

Running the mirror on the iGPU stopped it disturbing the game entirely, and made the mirror
itself sluggish. That trade is not a bug, it is geometry, and it is worth setting out because
it decides what actually helps.

The capture card hangs off the 4080. So with the render device on the iGPU, a frame travels:

```
game renders (4080) -> DWM hands the window over -> ACROSS THE BUS to the iGPU
   -> rendered -> ACROSS THE BUS back to the 4080 -> scanned out to the card
```

Two crossings per frame, each a trip through system memory over PCIe. The GPU contention is
gone - which is why the game is happy - and has been replaced by bus latency, which is why the
mirror is not.

### The window source can now capture at 8 bits

`capture_format` previously applied to Desktop Duplication only; the WGC frame pool was always
`R16G16B16A16Float`. It now follows the same rule - 8-bit unless the source is actually HDR -
which **halves the bytes in both crossings**. At 1440p that is 29.5 MB a frame down to 14.7 MB,
twice over.

This only engages when the captured window is on an **SDR** display. Yours is on an HDR one,
so to get it: set that display to SDR while streaming. It also removes the tone mapping, and
the shader collapses to a straight texture copy.

### The app now tells you when it is in this situation

A cross-adapter render is detected and logged with the three things that help, in order of
effect:

1. **Put the source display in SDR** - halves both crossings (above).
2. **Plug the capture card into the iGPU's own output** - the motherboard's HDMI or
   DisplayPort. This removes the second crossing outright: capture crosses once, renders, and
   scans straight out of the adapter it is already on. It is a cable move and it is the
   biggest single win available here.
3. **`vsync30`** - halves the traffic again.

All three compose. Together they take a 1440p HDR 60 fps round trip of about 3.3 GB/s down to
roughly 420 MB/s one-way.

## v1.15.0 — fixes the crash in your log

Three bugs, all mine, all visible in the one stack trace.

### The crash: an 8-bit duplication was being attempted on an HDR source

```
DuplicateOutput1 ... E_INVALIDARG
   at RedrixMirror.DuplicationCapture.CreateDuplication()
```

`capture_format: rgba8` was taken literally as "always 8-bit", including against the HDR
display you are capturing (`Display 0 ... HDR=True`). DXGI refuses that outright on some
drivers, which is the `E_INVALIDARG`. `rgba8` now means "8-bit when 8 bits can carry the
source", never "8-bit always" - an HDR source always gets FP16. That is not a restriction
worth mourning: 8-bit of an HDR desktop was the blow-out from two versions ago.

### Why the fallback did not save it

`CreateDuplication` was written to fall back to FP16 if the 8-bit attempt failed, and it did
not work, because a failed `DuplicateOutput1` is not free. DXGI allows one duplication per
output per process, and a call that throws can leave that slot held - so the fallback attempt
fails too, and the session dies with an error naming neither cause. The fallback now pauses
before retrying, and reports in the log which format it ended up with and why.

### Why it then would not restart: a leak on the error path

This is the one that turned a bad frame into a stuck application. When the capture failed to
construct, the exception walked straight out of `RunSession`, past every `Dispose` at the
bottom of it. Each retry leaked a D3D11 device, a DXGI factory, and every adapter and output -
**and a leaked output is itself a reason for the next duplication attempt to be refused**. So
the four retries were not four chances to recover, they were four steps towards making the
failure permanent, which is why neither stopping nor restarting appeared to do anything.

Both capture paths now dispose the device, the context and the enumeration before rethrowing.

### Also

- **"Stopped" now says why.** `LastError` after giving up carried "could not be restored after
  multiple attempts", which tells nobody anything; it now carries the last actual cause, so the
  settings window shows something you can act on.
- The render thread clears itself from the engine's field when it exits, rather than leaving a
  dead `Thread` behind for something to mistake for a running one.
- The FPS readout was blank for the simple reason that nothing was running. It returns with
  the mirror.

### One thing worth knowing about your setup

The log says `render_gpu is ignored in monitor mode`. That is correct and not a bug - Desktop
Duplication only works from a device on the adapter driving the source monitor - but it does
mean the iGPU trick that fixed your contention **only applies with `capture_mode: window`**.
In monitor mode the mirror is always on the 4080, alongside the game.

## v1.14.0 — two fixed rates, and defaults that actually apply

### Present mode is now `vsync60` or `vsync30`, and nothing else

Following the target display's reported refresh rate was the right idea and did not survive
contact with a USB capture card: they report a refresh rate they do not pace presents to, which
is what left the mirror free-running at 190-240 against a 60 Hz card. So the rate is no longer
read from the display at all - it is simply 60 or 30, enforced by dropping source frames before
they are copied, which is where the GPU work would otherwise be spent.

**`off` is gone**, replaced by `vsync30` as asked. It was never a good trade here: on a 240 fps
source it meant four times the copies and four times the GPU contention, for a rate the capture
card could not display anyway. The tearing swap-chain flag goes with it, since both remaining
modes present with a sync interval of 1.

`vsync30` halves the work again. For a mirror nobody is playing on, 30 is usually plenty.

Any older `present_mode` - `vsync`, `off`, `vrr` - resolves to `vsync60`.

### Defaults that apply to an existing config

Both of the "it did not default to that" reports came from the same place: the defaults only
applied to a config file that did not mention the key, and yours carried old values forward.

- **Render size.** Anything below 640x480 - including the `0` that older files carry, which
  used to mean "follow the display" - is now treated as **1920x1080**. To render at the
  display's own resolution, enter that resolution.
- **`gpu_priority` now defaults to -7**, the lowest, instead of -2.

### GPU priority: it now says what it found

If the log reported it left at normal, the reflection did not find the member. It no longer
guesses two spellings and gives up - it searches the interface for anything that looks like a
thread-priority member and names what it used (`set to -7 via GPUThreadPriority`), or names the
type it searched when there is nothing to find. Worth reading: on the evidence so far,
`render_gpu` is the bigger lever anyway - putting the mirror on a different GPU from the game
removes the contention outright rather than ranking it.

### Repaired a bad splice

A settings-page edit in this release matched the wrong occurrence of its end marker and
duplicated `BuildSync` - brace-balanced, so every structural check I run passed it. Caught by
eye, fixed, and the checker now looks for duplicate member names within a class as well.

## v1.13.0 — settings that survive an update, and the lever that actually targets hitching

### Settings now live in your profile

`%LOCALAPPDATA%\RedrixMirror\` instead of next to the executable, which is why they had to be
entered again after every update: each version installs into its own folder and the old
settings stayed behind with the old build. `mirror_config.json`, `app_settings.json` and
`mirror.log` all move there. On first run anything left beside the executable by an older
version is **copied** forward - copied, not moved, so the old build still works if it is run
again - and an existing file in the profile is never overwritten.

Local rather than roaming on purpose: which monitor, which GPU, which cores are
machine-specific answers that would be wrong on another PC.

### I got the hitch diagnosis wrong, and here is the arithmetic

Last version's headline number was bandwidth, and it does not hold up. A 1440p FP16 copy at
60 fps is about 1.7 GB/s against a modern card's several hundred - well under 1% of it. That
is not what turns a 4 ms frame into 20 ms.

What does is two 3D applications taking turns on one GPU. Work from the mirror has to be
scheduled against work from the game, and a frame that arrives mid-preemption waits for the
other application's work to yield. The lever for that is not less bandwidth, it is **priority**.

**New `gpu_priority`, default -2.** Ranks this app's GPU work below everything else's, so when
the mirror and the game contend it is the mirror that waits - which is the whole point, since
a mirror can be a frame late and nobody minds. Range -7 to 7, 0 = the normal priority every
application gets; try -5 or -7 if -2 is not enough. The log reports whether the driver took it.

It is reached by reflection rather than a direct call, deliberately: the underlying
`IDXGIDevice::SetGPUThreadPriority` is surfaced differently by different versions of the
binding, and a wrong guess would be a build error rather than a quiet no-op. This way an
unavailable spelling just leaves the priority alone and says so.

### Render resolution, defaulting to 1920x1080

`output_width` / `output_height` are real settings now, and default to 1920x1080. The window
still covers the whole target display; what is *rendered* into it need not match. Shading a 4K
frame to feed a 1080p capture card is work thrown away - the pixel shader runs once per output
pixel of every presented frame - and the scale back up on the way out costs the display
controller nothing. Set both to 0 to render at the display's own resolution.

(These two keys existed as dead config in older builds and were removed in v1.9.0 for doing
nothing. They do something now.)

### Threading and pinning are no longer exclusive

Both can be on at once, as asked. The argument for excluding them still stands on one core -
two threads there can only take turns - so the log says as much when that is the combination,
but it is yours to measure rather than mine to refuse.

### Still open: `present_mode: off`

Reported as worse than vsync and still not reaching full rate. Worse is expected and I should
have been blunter about it: uncapped means the mirror copies and presents on *every* source
frame rather than 60 times a second, so at 240 fps it is doing four times the work and
contending four times as often. Not reaching full rate has a hard ceiling behind it - Desktop
Duplication cannot produce frames faster than the source display composites, so the maximum is
the source monitor's refresh rate and never more. If it is falling short of *that*, the
`Capture cost:` line now reports the measured source rate next to the presented one, which
separates "the mirror is slow" from "the source is not producing them".

## v1.12.0 — uncapped actually means uncapped, and a CPU grid

### Fixed: `present_mode: off` was never uncapped

A real bug, and mine. In the DXGI flip model a sync interval of 0 does **not** by itself let an
app present faster than the display refreshes - the compositor still takes one frame per
vblank unless the swap chain was created with `DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING` *and* the
present passes `DXGI_PRESENT_ALLOW_TEARING`. That flag went out with VRR in v1.5.4, so since
then "off" has quietly been vsync with worse latency. Both halves are back, and the log says
`uncapped` when the swap chain granted it (and says so plainly when the adapter would not).

### CPU affinity: a grid, and CPU 0 back

- **CPU 0 is selectable again.** You tested it and ruled it out, so refusing it was wrong. The
  warning stays in the notes and the log, because the reasoning has not changed - that core
  services most device interrupts and the deferred work behind them - but it is your call.
- **Tick boxes instead of one dropdown.** Every logical CPU gets a box, eight to a row; tick
  as many as you like and the selection is written as the list `cpu_affinity` already
  understood (`"4,5,6,7"`). None ticked means all of them. Owner-drawn to match the dark
  theme, since a WinForms checkbox cannot be themed.
- Still mutually exclusive with `multi_threaded`, each disabling the other live.

### New: the mirror reports what it costs

A few seconds into every session the log now states the one number that dominates the mirror's
cost to the rest of the machine:

```
Capture cost: 2560x1440 FP16 at 60 fps = about 1688 MB/s copied on the render GPU,
before the shader reads it back. Source is producing 240 fps.
```

The arithmetic is worth seeing, because it is where the frame-time spikes come from. Every
presented frame is one full-size copy out of the source, and the figure scales with resolution,
pixel format and rate:

| source | format | rate | copied |
|---|---|---|---|
| 3840x2160 | FP16 | 240 fps | ~15,200 MB/s |
| 3840x2160 | FP16 | 60 fps | ~3,800 MB/s |
| 2560x1440 | FP16 | 240 fps | ~6,750 MB/s |
| 2560x1440 | FP16 | 60 fps | ~1,690 MB/s |
| 1920x1080 | 8-bit | 60 fps | ~475 MB/s |

Going uncapped multiplies the top row by four. That is the trade being made, and the log now
states it rather than leaving it to be inferred from a stutter.

## v1.11.0 — the blown-out image was a real bug, and a capture thread you can switch on

### Fixed: an 8-bit buffer was being put through the HDR maths

`rgba8` blowing the picture out was not a trade-off, it was a bug, and it is worth saying what
it was because it also explains why the format change did nothing for performance.

When the source display is in HDR mode but the duplication is opened at 8-bit, what arrives is
**already an SDR conversion performed by the compositor** - sRGB encoded, with nothing above
white in it. The renderer was still asking the display whether it was HDR, so it scaled that
buffer by 80/paperwhite and rolled its highlights against a peak the buffer does not contain.
Wrong twice over, and visibly so. The buffer's own format now decides, not the display's mode.

### Why `auto` did nothing for you, and `rgba8` made it worse

If the source display is in HDR mode, `auto` picks FP16 - so there was no bandwidth saving to
be had, which is exactly "at best the same". And forcing `rgba8` does not remove work, it adds
it: the compositor has to tone map the HDR desktop down to 8-bit on every frame, on top of
everything else. The saving only exists when the source display is genuinely SDR.

The log line to check is `Capture format:` at the start of a session. Worth knowing: if you
are mirroring to an SDR capture card anyway, putting the **source display** into SDR mode while
streaming halves the capture traffic and removes the tone mapping entirely.

### New: `multi_threaded`

Off by default. Runs the capture on its own thread, and is mutually exclusive with
`cpu_affinity` - each control disables the other in the settings window, immediately.

What it does and does not do, since this has been asked a few times:

- It does **not** reduce CPU. The same work is split across two threads plus the handover, so
  the total goes very slightly up.
- What it buys is **overlap**. In the single-threaded loop the thread waits for a frame, copies
  it, draws, and then presents - and while it is inside the present it is not waiting on the
  source, so a frame arriving during that window is only picked up afterwards. Split, the
  capture is already waiting while the present is still in flight.
- That only pays when the present actually blocks, which means **vsync**. With `present_mode:
  off` the present returns immediately, there is nothing to overlap, and the honest expectation
  is no difference at all.
- Pinned to one CPU it can only lose, which is why the two are exclusive: two runnable threads
  on one core cannot overlap, they take turns and pay for the context switches.

Safety: the D3D11 device is deliberately not created with `SINGLETHREADED`, so the runtime
serialises the context itself. The lock in `CapturePump` is for ordering - keeping the next
copy out of the middle of recording a draw - and `Present` is deliberately left outside it,
since that is the call the split exists to overlap.

### CPU affinity

The picker lists every logical CPU the machine reports except 0, so on your 16-thread part
that is 1 through 15. CPU 0 stays out: you have ruled it out as the cause here, which is worth
knowing, but crowding the core that services the GPU driver's deferred work remains a bad bet
whatever else turns out to be going on.

## v1.10.0 — CPU 0 refused, and the mirror stops asking the GPU for twice what it needs

### CPU 0 is no longer selectable, and is refused if a config asks for it

This is the likeliest route from "pinned to CPU 0" to a kernel crash, and it is worth being
precise about, because it is not a CPU-usage problem.

CPU 0 is where Windows services most device interrupts and the deferred procedure calls behind
them. That includes the GPU driver's, and the USB stack a capture card arrives over. A render
thread confined to that core does not merely compete with other applications - it delays work
the whole system is waiting on. The near end of that is stuttering and input going astray. The
far end is the display driver missing its watchdog, which is a timeout, and a timeout that does
not recover cleanly is a bugcheck. A game's render thread waiting on a present that the driver
has not returned from is also exactly what a hung Unreal game thread looks like from inside the
game.

So CPU 0 is gone from the picker, and `ApplyCpuAffinity` refuses it with an explanation even if
a config file still names it. Every other core remains available. **If you have `cpu_affinity`
set to `0`, this build will ignore it** - that alone is worth testing before anything else here.

### The mirror was asking for twice the memory bandwidth it needed

Desktop Duplication was being opened with `R16G16B16A16_FLOAT` unconditionally - 8 bytes a
pixel, against the 4 the desktop natively is. At 4K that is **66 MB of copy per frame instead
of 33 MB**, plus a conversion the compositor has to perform to produce it, all on the same GPU
as the game. FP16 buys exactly one thing: values above the white point. Only an HDR source has
any.

`capture_format` (default `auto`) now opens the duplication at 8-bit `B8G8R8A8_UNORM` while the
source display is SDR, and FP16 only when it is actually HDR. Half the per-frame traffic, and
nothing for the compositor to convert. `fp16` forces the old behaviour; `rgba8` forces 8-bit.
Switching the source display's HDR state ends the session so it rebuilds at the matching
format, rather than clipping everything above white.

**A third pixel shader comes with it.** An 8-bit sRGB desktop going to an sRGB output with
neutral settings needs no colour work at all - decoding to linear and encoding straight back is
the identity - so `PSBlit` is a texture read and nothing else. Not even dither, because nothing
has been requantised. For an SDR desktop with default settings the mirror is now a
format-preserving blit, which is as cheap as it can be made.

If the picture comes out too bright or too dark after this, set `capture_format` to `fp16` and
say so: that would mean the buffer's encoding and the shader disagree, and it is one setting to
rule out.

### Other

- The CPU 0 warning text now says what is actually at stake, and the settings page explains the
  interrupt/DPC mechanism rather than just calling it a bad idea.

## v1.9.0 — the stuck key, and vsync that actually paces

Two bugs, both mine, both introduced in the last two releases.

### The cursor lock was injecting mouse input a hundred times a second

This is the likely cause of a key sticking down in a game, and it only appears in
`fullscreen_block`.

v1.7.0 replaced the global mouse hook with cursor polling, which was the right move - but the
poll acted on *position*, where the hook had only ever run on actual mouse *events*. So a
cursor sitting inside the blocked display was pushed out again on every tick, a hundred times
a second, for as long as it sat there. Each push is a `SetCursorPos`, and each `SetCursorPos`
injects a mouse event into the system.

Worse, the push had nowhere to go. It aimed one pixel past the nearest edge - and a capture
card is usually the last monitor in the layout, so just past its right edge is off the desktop
entirely. Windows clamps the cursor straight back inside, the next tick pushes again, and the
two fight forever at 100 Hz. A continuous synthetic input storm is exactly the sort of thing
that disturbs another application's input handling.

Fixed on three counts: every candidate position is now checked against the real monitor layout
with `MonitorFromPoint` and only a destination that is actually on another display is used; if
there is nowhere to push to, it stops rather than fighting; and a cursor that has not moved
since the last look is left alone, which restores the hook's event-driven behaviour without
the hook.

**Also in the same area:** the window procedure returned 0 for *every* `WM_KEYDOWN` while
letting every `WM_KEYUP` fall through to `DefWindowProc`. That asymmetry is its own way to
strand a key down, and the case is gone - the mirror window has no business consuming
keyboard input at all. (Escape over the mirror no longer stops it; it had not worked since
`WS_EX_NOACTIVATE` in v1.7.0 anyway. Use the tray.)

### vsync was not holding the mirror to the target's refresh rate

Reported running at 190-240 fps against a 60 Hz capture card, fluctuating. `Present(1)` is
supposed to return on the target's vblank and pace the mirror for free, and on a real monitor
it does - but a USB capture card, a dummy plug or any other virtual display frequently
completes the present immediately instead, and the mirror free-runs. The fluctuation was the
tell: a vblank-locked rate is rock steady.

So under vsync the target's reported refresh rate is now enforced in the app as well, by
dropping source frames **before they are copied**. Frames the sink could never have shown now
cost no GPU copy, no draw and no present:

| source | target | presented | frames copied/s | was |
|---|---|---|---|---|
| 240 | 60 | 60.00 fps, 16.7 ms flat | 61 | 240 |
| 165 | 60 | 60.00 fps, 12.1-18.2 ms | 61 | 165 |
| 120 | 60 | 60.00 fps, 16.7 ms flat | 61 | 120 |
| 60 | 60 | 60.00 fps | 60 | 60 |
| 59.94 | 60 | 59.94 fps, nothing dropped | 60 | 60 |

A quarter of the work at 240 into 60. The 165 row shows the one unavoidable artefact: 165 is
not a multiple of 60, so the chosen frames alternate between 2 and 3 source frames apart.

This is **not** `fps_cap` returning. There is no arbitrary rate to choose - the only rate is
the one the target display reports. A source already at or below that rate has nothing dropped
at all, and with `present_mode: off` nothing is dropped ever.

### Pinned to one core

- **The render thread is held at normal priority when `cpu_affinity` names a single CPU**,
  whatever `render_priority` says, and the log explains why. On one core an above-normal
  render thread is not sharing a machine - it is contending with everything Windows has put
  on that core, and on CPU 0 that includes the interrupt and DPC work that delivers keyboard
  and mouse input. Pin to two cores, or none, if the priority is wanted.
- **`render_priority` gained `below`** for giving way to everything else: the mirror hitches
  first, the game last.
- The CPU 0 warning now says what is actually at stake - input delivery - rather than just
  frame times.

### Also

- **`output_width` and `output_height` removed.** They were declared, listed as structural
  keys and documented, and read by absolutely nothing. A setting that silently does nothing is
  worse than no setting.

## v1.8.0 — new icon, no cap, no HAGS

- **New icon.** Two overlapping wireframe windows, on a fully transparent background - no
  plate, no rounded square. The whole mark is drawn in one colour, which is what lets it carry
  the mirroring state, and there are now **three** states instead of two:
  **red** stopped · **orange** mirroring is on but nothing is reaching the target yet (a
  session still starting, or one recovering from a lost capture source) · **green** mirroring
  with frames flowing. Orange is the new one, and the useful one: a stalled session used to
  look exactly like a healthy one. The `.ico` files carry a separate drawing for the sizes at
  or below 32 px, with the finer details left out, because a tray icon that is a coloured
  smudge cannot report anything.
- **Hardware-accelerated GPU scheduling removed.** The app no longer reads or writes
  `HwSchMode`, and the card is gone from the GPU page. It was a machine-wide Windows setting
  wearing an app setting's clothes, and it needed elevation and a reboot to do anything.
- **The frame cap is gone.** There are now exactly two rates, and each is set by something
  that has to happen anyway: `vsync` holds the mirror to the target display's refresh rate
  (that is just what `Present(1)` does), and `off` presents every frame the source produces.
  `fps_cap` and `auto_cap` are removed, and `FrameLimiter` is now `FrameMeter` - it measures
  and decides nothing. A cap could only ever sit between those two endpoints, and getting
  there means dropping whole frames to hit a rate the source never produces.
- **Idle skipping backs off.** The capture wait used to be a flat 50 ms, so a static source
  woke the render thread twenty times a second to be told nothing had changed. It now starts
  at 16 ms and doubles each time it expires, up to 250 ms: **four wake-ups a second** on a
  quiet source, and still instant when a frame arrives, because the wait ends on the frame and
  not on a timer. With `idle_skip` off the back-off is held to 50 ms, since the whole point of
  that mode is to keep feeding a device that dislikes a still signal.
- **A dedicated fast shader for the normal case.** An SDR source with neutral grading - which
  is what the mirror does nearly all of the time - needs none of the HDR machinery, so rather
  than branching past it on every pixel there is now a second pixel shader with none of it
  present at all: sample, clamp, scale, encode, dither. No exposure `exp2`, no tone map, no
  grading branches, fewer registers and so more waves in flight. It is only selected when the
  result is bit-identical to the full shader, so it is an optimisation and never a different
  picture. The two CPU-side `pow()` calls for the BT.2390 constants are skipped with it.
- **The Windows GPU preference is no longer a setting of its own.** It is written only when
  `high_perf_gpu` is on **and** `render_gpu` is set to `high_performance`, so the GPU choice
  is made in one place rather than two, and it defaults to **off** - nothing is forced. Turning
  it off clears the entry again rather than leaving it behind. To be clear about what it is
  not: there is no switch for turning GPU acceleration off altogether, because the mirror
  draws with Direct3D and cannot run without a GPU.
- **Layout mode now says when it can do anything.** Both output modes cover the target display
  exactly, so the layout mode was never about the window - it is only ever about a *shape*
  difference between source and target. When they are the same shape, which is the usual case,
  every mode but `crop_region` gives the identical picture. The settings page now reads the two
  displays and says which situation you are in ("Your source and target are both 16:9 - so
  this setting has nothing to do"), and the log says the same at session start.
- **Autostart is reachable again.** The "start at sign-in" and "start mirroring on launch"
  toggles lived on the Remote & startup page, which went with the HTTP agent in v1.5.5 - and
  they went with it, leaving the app able to start itself at sign-in with no way to see or
  change that from inside it. They are back, on the About page.

## v1.7.0 — bare bones, and off the game's back

- **The scaling settings are gone.** Back to a single bilinear tap, as it was before v1.5.0.
  The `scaling` key, the point sampler, `ResolveSampling` and the 4-tap box and 9-tap
  Catmull-Rom paths are all removed; the constant buffer is down from 128 to 112 bytes and the
  pixel shader from up to 9 texture samples per output pixel to 1. A 1440p or 4K source going
  to a 1080p card will alias a little more than the box filter did - that is the trade, and it
  returns the whole of that per-pixel cost to whatever else is running on the GPU.
- **Two output modes, not four.** `fullscreen_block` (now the default) and `borderless`, both
  borderless full screen covering the target display exactly; the only difference between them
  is the cursor lock. `windowed` was a test harness, and `exclusive` needed a swap-chain
  configuration no other mode used while failing outright on a cross-adapter target - with it
  go `TrySetExclusiveFullscreen`, `ExitFullscreen`, the exclusive keep-alive branch in the
  render loop and the `window_width` / `window_height` / `windowed` keys. Any config naming a
  removed mode resolves to `fullscreen_block`. The swap chain now always asks for no scaling.

### Two things in `fullscreen_block` that were costing game frames

Neither showed up as this process using much CPU, which is why they survived this long.

- **The global mouse hook is gone.** `fullscreen_block` kept the cursor off the target display
  with a `WH_MOUSE_LL` hook - and that is not a callback in this process, it is a hook in the
  *system's* input path. Windows marshalled every mouse event, from every application, into
  this process and waited for the callback to return before letting the event continue to
  whoever it was actually for. With a 1000 Hz mouse that was a thousand cross-process round
  trips per second, each one adding latency to the input of the game being mirrored. This is
  the same mechanism that gets overlays and peripheral utilities blamed for micro-stutter.
  Replaced by polling the cursor position at 100 Hz on a dedicated below-normal thread: a
  tenth of the wake-ups, nothing serialised system-wide. The only loss is that the cursor can
  now stray onto the target display for up to one tick (~10 ms) before being pushed back out,
  instead of being stopped exactly at the boundary.
- **The mirror window no longer steals focus.** Creating and showing a topmost window activates
  it by default, so starting the mirror - or rebuilding it after any reinit - took focus away
  from whatever was running on the source display. A full-screen game losing focus is not a
  small event: it can drop out of its own full-screen presentation path, or minimise. Fixed
  with `WS_EX_NOACTIVATE` and `SW_SHOWNOACTIVATE`. **Note the cost:** the window can no longer
  take keyboard focus, so Escape-over-the-mirror no longer stops it. Use the tray icon.

### Other

- **`cpu_affinity`** (default `off`): confine the process to one logical CPU, or a list of them
  (`"6,7"` in `mirror_config.json`). This does not make the mirror cheaper, it makes it
  predictable - pinned to one core it can only ever preempt threads on that core. It pays off
  together with keeping the game off that core, which is Windows' own affinity settings or
  Process Lasso, not this app. The settings window warns about CPU 0, which is where Windows
  sends most device interrupts and a good deal of its own work, and is therefore normally the
  worst core to pick.
- **The render target is only cleared when it needs clearing** - that is, when the image does
  not cover the whole back buffer (a letterboxed `fit` layout). When the viewport covers the
  output edge to edge, the clear was a full-screen write of pixels the draw immediately
  overwrote.
- Considered and rejected: `D3D11_CREATE_DEVICE_SINGLETHREADED` for the monitor path. It saves
  one uncontended lock per D3D11 call - about 15 calls a frame, so roughly 20 microseconds of
  CPU per second. That is noise, and it is not worth buying with an API spelling that has to
  compile. The reasoning is left in a comment at the device-creation site.

### On making it multi-threaded

Asked for conditionally - "if this would in fact reduce CPU load" - and the honest answer is
that it would not. Threads do not reduce total CPU work; they spread it, and add
synchronisation of their own. The render loop is already asleep almost all of the time (it
blocks waiting for a source frame and does nothing else), so there is no serial work left
worth parallelising: the per-frame cost is a GPU copy, one draw and a present.

The problem being described - frame drops in a game whenever the CPU is busy - is a
*scheduling* problem, not a throughput one. More threads would make it slightly worse, because
each additional runnable thread is another thing competing to preempt the game. The things
that actually help are the ones above: fewer wake-ups, less work per wake-up, no global input
hook, no focus theft, and - if it is still not enough - `render_priority: highest` so the one
thread that matters is woken promptly, or `cpu_affinity` to confine where it can interrupt.

## v1.6.0 — one clock, and nothing waits but the source

The headline is a diagnosis, not a feature: **capping and vsync stuttered because the render
loop had two clocks.** The source produced frames on its own schedule, and the loop
independently slept to a deadline (a cap) or blocked on the target's vblank (vsync). Two
clocks of similar period beat against each other, and the beat is paid in periodic
double-length frames. Running uncapped at roughly the source's rate was smooth because it is
the one configuration with a single clock. So the loop now works that way always.

- **The pacer no longer waits for anything.** `FrameLimiter.Pace()` is gone. The loop blocks in
  exactly one place - waiting for the capture source to produce a frame - and the cap has
  become an arithmetic decision about which of those frames go out. It cannot drift, costs no
  latency, and leaves the thread asleep the rest of the time.
- **Gone with it: the spin tail and the 1 ms system timer.** The old pacer slept in 4 ms steps,
  span the final 1.2 ms of every frame, and raised the process-wide timer resolution so those
  sleeps would land. At a 58 fps cap that was about **290 thread wake-ups and 70 ms of pure
  busy-wait per second** - 7% of a core burnt doing nothing, on a machine that had none spare.
  Now: one wake-up per source frame, no spin, and the global timer resolution left alone.
- **A cap close to the source rate now stands aside entirely.** This was the actual cause of
  "capped stutters". Frames only exist at source instants, so a cap slightly below the source
  rate cannot shave off the difference smoothly - it pays it in whole dropped frames, roughly
  one doubled frame every few seconds. A 60 Hz source under the old automatic 58 fps cap did
  exactly that. Within about 5% of the measured source rate the cap now drops nothing at all.
- **`auto_cap` targets the refresh rate exactly, not two under it.** The old `-2` margin existed
  to keep a *sleeping* pacer clear of the refresh rate; a pacer that drops instead of sleeping
  does not need it, and the margin was itself putting the cap into the hitch zone above.
- **Window capture no longer busy-polls a core.** WGC has no blocking "next frame" call, and
  `TryGetNextFrame` returns immediately when the queue is empty - so with no cap and
  `present_mode: off`, the loop polled it as fast as the CPU allowed: **one core pinned at
  100%**, purely to keep asking whether the picture had changed. It now waits on the frame
  pool's `FrameArrived` signal.
- **Cursor movement no longer costs a full frame.** Desktop Duplication also returns from
  `AcquireNextFrame` for a cursor move on its own, with `LastPresentTime` left at 0, and a
  1000 Hz mouse can produce a thousand of those a second. Each one was taking a full-screen
  GPU copy, a draw and a present. Now a cursor-only wake-up copies nothing (the desktop image
  in the SRV is still correct), and is skipped entirely when the cursor is not being drawn.
- **Frames the cap drops cost no GPU copy.** `ICaptureSource.TryAcquire` takes a gate that is
  asked after the wait and before the copy. At a 240 Hz source under a 60 fps cap that is three
  full-screen copies saved out of every four.
- **Under vsync the swap chain queues two frames instead of one.** With a queue of one,
  `Present(1)` cannot return until the previous frame has been scanned out, so the render thread
  spent most of every refresh period blocked *inside Present* - and therefore not blocked in the
  capture wait, where the next source frame was arriving without it. That is a source frame
  missed on every unlucky phase. `present_mode: off` still uses a queue of one, where it costs
  nothing. Switching present mode retunes it live.
- **Config and HDR polling are on a wall clock** (250 ms and 2 s) rather than every 32nd and
  256th frame, which at 240 fps meant re-reading the config eight times a second and at idle
  meant noticing an HDR switch two seconds late.
- The capture wait is 50 ms, so a static source wakes the render thread 20 times a second
  rather than 62.

## v1.5.5 — no agent, no listener, and a GPU page

- **The HTTP control agent is removed entirely.** `ControlAgent.cs` and the embedded OBS browser
  dock page are deleted, the app no longer creates an `HttpListener`, and `app_settings.json` has
  no `agent_bind` / `agent_port` / `agent_enabled` keys (leftovers in an existing file are
  ignored, and dropped the next time the file is written). Nothing in the app listens on a port
  now, so there is no URL ACL to reserve and no firewall rule to grant: `install.ps1` has lost
  its `-AgentPort` and `-NoNetwork` switches, and when run as administrator it *deletes* the ACL
  and the inbound rule an older install left behind. The tray tooltip, which used to show the
  bind address, shows the measured frame rate instead.
- **New GPU page in the settings window**, with four things on it:
  - **Which adapter is drawing the output.** Every adapter DXGI reports, with the one the running
    session renders on marked. Every session also logs it: `Output rendered by: ... [reason]`.
  - **A software-renderer warning.** Microsoft's PCI vendor ID (0x1414) means the Basic Render
    Driver, WARP or the Remote Display Adapter - all three of which have the **CPU** drawing
    every pixel. That is worth saying out loud, because from the outside it is indistinguishable
    from a slow GPU: a low frame rate while the GPU sits idle. No setting in the app can fix it;
    the driver has to be installed or repaired.
  - **`render_gpu`** (`auto` | `high_performance` | an adapter index). This only has an effect
    with `capture_mode: window`, where WGC hands the image over through the DWM and the render
    device is therefore free to sit on any adapter. `auto` (default, unchanged behaviour) uses
    the **target's** adapter so the present is same-adapter and no finished frame is copied
    between GPUs; `high_performance` forces the adapter with the most dedicated video memory.
    With `capture_mode: monitor` it is ignored and the log says why - Desktop Duplication only
    works from a device on the adapter that drives the source monitor.
  - **Windows' per-app graphics preference** (`UserGpuPreferences` under HKCU). No administrator
    rights, and it is read when the app next starts, which the app says rather than leaving it
    looking as though nothing happened. On a single-GPU desktop it changes nothing; on a hybrid
    laptop it is what keeps the app off the integrated GPU.
- **Hardware-accelerated GPU scheduling moved** from Sync & frames to the GPU page, unchanged.
- **The output swap chain asks for no scaling** (`DXGI_SCALING_NONE`) in the borderless and
  full-screen modes, where the window covers the target display exactly and cannot be resized.
  No scaling is one of the conditions for the display controller scanning the buffer out directly
  instead of the desktop compositor copying it first. Windowed mode keeps `DXGI_SCALING_STRETCH`,
  because the window there is resizable and there is no `ResizeBuffers` path.

## v1.5.4 — simplified, lower latency, GPU scheduling toggle

- **VRR / `present_mode: vrr` is gone.** It needed its own swap chain configuration
  (`DXGI_SWAP_CHAIN_FLAG_ALLOW_TEARING`), which is a different setup from the one every other
  mode uses, and it only did anything when the mirror also bypassed the compositor. Present mode
  is now `vsync` (default) or `off`. A config still saying `vrr` resolves to `vsync`.
  `GET /status` no longer carries `tearing`.
- **Borderless latency: the swap chain now queues ONE frame instead of DXGI's default three**
  (`IDXGIDevice1.MaximumFrameLatency = 1`). Every queued frame is a frame of delay between
  grabbing the picture and it reaching the target, so the default queue was most of what made
  borderless feel behind the source. Removing the tearing swap chain helps here too - it is no
  longer a non-standard configuration that a driver might composite differently.
- **Exclusive full screen now always presents**, even when `idle_skip` would otherwise skip the
  frame. A DXGI exclusive swap chain that is not presented to can be left showing a stale or
  blank image, and that is a plausible cause of "exclusive is broken". The guard that refused
  exclusive on a tearing swap chain is also gone with VRR.
- **Hardware-accelerated GPU scheduling toggle** on the Sync & frames page. Being honest about
  what it is: a **Windows** setting (`HwSchMode` under `GraphicsDrivers`), not an app one. It
  applies to the whole PC, needs administrator rights, and only takes effect after a restart.
  The page shows the current state, and the button writes it through an elevated `reg.exe` and
  tells you to reboot. If you decline the prompt it points you at Settings > System > Display >
  Graphics instead.
- **The Remote & startup page is removed** from Settings. The HTTP agent itself still runs, so
  the OBS dock keeps working; its bind address, port and the autostart-on-launch flag now live
  only in `app_settings.json`.

## v1.5.3 — the stutter was CPU scheduling, not the GPU

Evidence that settled it: raising the process priority externally made the stutter stop while the
GPU sat almost idle. That rules the GPU out. The render thread is blocked almost all of the time
- waiting for a frame in `AcquireNextFrame`, or waiting on the present - so what matters is
whether Windows wakes it **on time**. At normal priority, on a machine whose CPU a game has
saturated, it does not, and every late wake is a dropped or doubled frame.

- **The render thread now runs at above-normal priority** (`render_priority`: `above` by default,
  `normal` or `highest` available, live-switchable). The thread does not spin, so a higher
  priority costs nothing - it only buys a prompter wake. Raise it to `highest` if frame times are
  still uneven while the GPU is barely busy. The session log now reports the priority in force.
- **`auto_cap` no longer applies under vsync, which was my own doing.** `Present(1)` already
  blocks until the next vblank and paces perfectly; the cap I added in 1.5.2 put a sleep-based
  clock of the *same period* on top of it. Two independent clocks of nearly equal period drift
  against each other, so every so often the sleep lands just after a vblank, the present waits
  for the next one, and the frame time doubles - a textbook beat, and a textbook stutter.
  `auto_cap` now only takes effect with `present_mode` `off` or `vrr`, where nothing else bounds
  the rate, and it caps 2 fps **below** the refresh rate to stay clear of the sink's cadence.
- **A cap close to the refresh rate under vsync is now warned about in the log**, with what to do
  about it, since the same beat applies to a cap set by hand.
- **The frame limiter sleeps in short steps instead of one long one.** A single `Sleep(14)` on a
  saturated CPU can return 10 ms late; capping each sleep at 4 ms and re-checking bounds how far
  one overshoot carries past the deadline.

If stutter persists, in order: set `render_priority` to `highest`; then try `present_mode: off`
with an explicit `fps_cap` of 60, which decouples the mirror from the target's vblank entirely.

## v1.5.2 — performance fix for the 1.5.1 shader

1.5.1 made the pixel shader far more expensive than it needed to be, which showed up as lower
frame rates and stutter in whatever was running on the source machine. Fixed:

- **Six of the eight `pow()` calls per pixel were computing frame constants.** The BT.2390
  roll-off worked out the PQ-encoded source peak, target peak, knee position and white point
  *for every single pixel*, although all four depend only on `source_peak_nits` and
  `target_paperwhite`. They are now computed once per frame on the CPU and handed over in the
  constant buffer: 8 pow per pixel down to 4.
- **The uniform `if`s are now `[branch]`.** Without the hint the compiler is free to flatten
  them and evaluate every path on every pixel - all four tone curves (so every pixel paid for
  bt2390's pow() calls even with `hable` selected) and all three sampling paths (1 + 4 + 9 = 14
  texture samples instead of the one the mode actually asked for).
- **Grading steps that are set to neutral are skipped.** Gamma is three `pow()` calls and sits
  at 1.00 unless deliberately moved; same for saturation and contrast at 1.00.
- **`auto` scaling no longer reaches for Catmull-Rom.** Nine samples per pixel is real GPU time
  taken off the game, and bilinear upscaling is only mildly softer. `auto` is now point at 1:1,
  a 4-tap box when downscaling and bilinear when upscaling; `scaling: bicubic` still selects
  Catmull-Rom explicitly.
- **New `auto_cap`** (on): with `fps_cap` at 0 the mirror is held to the **target display's
  refresh rate**. A mirror cannot usefully show more than its sink can display, and with
  `present_mode` `off` or `vrr` nothing else bounded it - a game running at 200 fps was being
  mirrored 200 times a second, each one a full-screen pass and a present on the same GPU.
- **The Settings window remembers where it was**: the page that was open, and its size and
  position, in `app_settings.json`. A saved position is ignored when no connected screen contains
  it any more.

Tuning for maximum performance, in order of effect: set an explicit `fps_cap` (60 is plenty for a
capture card), keep `auto_cap` on, leave `scaling` on `auto`, and pick `hable` or `reinhard` as
the operator - those two are rational functions and use no `pow()` at all, where `bt2390` costs
four per pixel for its PQ round trip.

## v1.5.1 — better picture, cleaner HDR→SDR, far less GPU when idle

- **The HDR→SDR curve was darkening the whole picture, not just the highlights.** `bt2390` was
  an extended Reinhard curve, which compresses everywhere: with a 1000-nit source and a 200-nit
  white point it pulled 18% grey down to 0.154 and diffuse white to 0.52. It is now the real
  ITU-R BT.2390 EETF, done in PQ with the standard Hermite knee - below the knee nothing is
  touched (18% grey stays at 0.180, diffuse white sits at 0.78) and only the top is rolled, so
  highlight detail survives *and* the image keeps its mid-tone contrast.
  - **If you had raised exposure, contrast or gamma to compensate for the old darkening, reset
    them to 0 / 1.00 / 1.00 first** - the picture is legitimately brighter now.
  - `reinhard`, `hable` and `aces` are all normalised to the configured source peak now. `aces`
    previously ignored it completely, so a 600-nit and a 4000-nit source tone mapped identically.
- **New `tonemap_mode`** (`luminance`, default): the curve runs on luminance and RGB is scaled by
  the result, so colours keep their hue and only get dimmer. The old per-channel behaviour
  (`channel`) compresses each channel by a different amount, which is what makes bright reds
  drift orange and skin tones go waxy. **New `highlight_desat`** (0.25) walks the most compressed
  highlights towards neutral.
- **New `scaling`** (`auto`): a single bilinear tap only ever reads 2x2 texels, so a 1440p or 4K
  desktop going to a 1080p capture card was throwing most of the source away and shimmering on
  text and foliage. `auto` now point-samples at 1:1 (exact texels, no filtering), uses a 4-tap
  box over the pixel's source footprint when downscaling, and Catmull-Rom when upscaling.
- **New `dither`** (on): triangular-PDF noise of one output LSB, added right before the hardware
  quantises. Removes the banding that smooth gradients show at 8-bit.
- **New `idle_skip`** (on): the render loop was discarding `TryAcquire`'s result and re-rendering
  and re-presenting even when the source had produced nothing. A mirror of a static desktop now
  costs almost no GPU; the capture card keeps showing the last frame either way. Live config
  changes, HDR mode changes and the first frame still force a redraw.
  - The measured frame rate now counts **presents**, not loop passes, and reads `idle` when the
    source is static rather than showing a stale number.
- scRGB's out-of-BT.709 colours (which arrive as negative components) are clamped before the
  luminance maths rather than being fed into `pow()`.
- All five new keys are **live** - no render restart - and are in Settings, the OBS dock and the
  HTTP API.

## v1.5.0 — Redrix Mirror: Windows 11 dark UI, rebrand, English throughout

- **Renamed to Redrix Mirror.** Window titles, tray, balloons, log lines, the exe
  (`RedrixMirror.exe`), the install folder (`%LOCALAPPDATA%\RedrixMirror`), shortcuts, the
  firewall rule, the HKCU autostart value and the installer all carry the new name; the
  namespace is `RedrixMirror` and the project file is `RedrixMirror.csproj`. The installer uses a
  **new AppId**, so a 1.4.0 install is not upgraded in place but sits alongside it until you
  uninstall it from Windows Settings.
  - `build.bat`, `publish.ps1`, `install.ps1` and `installer\build_installer.ps1` are the
    **working 1.4.0 scripts with the names changed and nothing else** - same structure, same
    logic. Nothing migrates a previous RitschyMirror install automatically: copy
    `%LOCALAPPDATA%\RitschyMirror\mirror_config.json` over to `%LOCALAPPDATA%\RedrixMirror\`
    if you want your old settings, and delete the old autostart shortcut from
    `shell:startup` (plus the `RitschyMirror` value under
    `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` if the Settings checkbox created
    one) so both builds do not start at sign-in.
  - The update check still points at the upstream repository, so a new upstream release is still
    noticed. The author is Redrix; LICENSE keeps the original RitschyRigz notice, because the MIT
    terms require it to travel with the code.
- **The settings window is a Windows 11 dark-mode app now.** A navigation rail on the left
  (Source & target, Image, Sync & frames, Crop, Remote & startup, About), one scrolling page per
  section, settings grouped into rounded cards, and an action bar along the bottom.
  - **Live status pill** in the action bar: a green/red dot plus the measured frame rate, the
    present mode in force, whether VRR is actually tearing, and the cap - updated every second
    from the engine, so you no longer have to read the log to see what the mirror is doing.
  - Dark title bar and rounded window corners via DWM; the system **accent colour** drives the
    highlights (lightened automatically if yours is too dark to read on a dark surface), with
    Segoe UI Variable where Windows 11 has it.
  - **Sliders and toggles are drawn by the app.** WinForms' TrackBar paints its own light
    background and cannot be themed, and CheckBox is no better, which is what kept the old window
    looking like a 2009 dialog. They are replaced by a Windows 11 slider and pill toggle, so the
    window looks the same on Windows 10 and 11.
  - The painted controls carry `[DesignerSerializationVisibility(Hidden)]` on their public
    properties: .NET 9's WinForms analyzer (WFO1000) treats a public property on a `Control`
    that says nothing about designer serialization as a build **error**, and these controls are
    built in code and never opened in the designer.
  - The crop region is four sliders instead of four spin boxes - drag them while the mirror runs.
  - Where the running .NET offers it, the framework's own dark mode is switched on too (reached by
    reflection, so there is no compile-time dependency on an experimental API). That covers the
    native bits an app cannot paint: combo box drop-downs, spin buttons, context menus, scroll bars.
- **Everything is in English.** The remaining German comments, log lines and UI strings across
  every source file, the csproj, the manifest, the installer script, `publish.ps1`, the icon
  generator and the dock are translated. (`RitschyBot` still appears in the docs where it names
  the separate cockpit project, which is not this app.)
- No change to the render pipeline, the config format or the HTTP API: `mirror_config.json` from
  1.4.0 is read unchanged, and every key, route and response shape is the same.

## v1.4.0 — FPS cap + VRR present mode (instead of a single VSync switch)

- **New: `present_mode` replaces the VSync checkbox** with three choices, all switchable while
  the mirror runs:
  - `vsync` — what the old checkbox did when ticked: wait for the target display's vblank,
    tear-free (still the default).
  - `off` — what it did when unticked: present immediately, lowest latency, may tear.
  - `vrr` — **new**: a tearing-allowed present, which is what lets a **G-Sync / FreeSync**
    target follow the source's frame rate instead of a fixed refresh. Previously the mirror
    always presented vblank-bound or plain-immediate, so a VRR target had nothing to sync to.
- **New: `fps_cap`** — an upper bound on the present rate in fps, `0` = unlimited, fractional
  values allowed (`59.94` for an NTSC-rate capture card). Two things it fixes: a capture card
  that wants exactly 60 no longer has to be fed whatever the source happens to produce, and
  `off`/`vrr` no longer render as fast as the GPU can just because nothing is blocking.
  - The cap waits **before** the frame grab, not between grab and present, so it does not add
    latency — the wait ends, then the freshest frame goes straight out.
  - Pacing is a deadline chain with a 1 ms timer period and a short spin tail, so a 60 fps cap
    actually sits at 60 (a plain `Thread.Sleep` would land near 45 on Windows' default ~15.6 ms
    timer granularity) and a late frame never triggers a catch-up burst.
- **New: measured frame rate** in the OBS dock's status pill, in `GET /status` (`fps`), and in
  the log; `/status` also reports `tearing`, i.e. whether `vrr` can actually tear in this
  session. `GET /displays` and both monitor dropdowns now show each display's **refresh rate**,
  which is what an FPS cap is judged against.
- **Old configs and API clients keep working.** `present_mode` is derived from the legacy `vsync`
  bool when it's absent or empty (`true` → `vsync`, `false` → `off`), and the GUI/dock write both
  keys, so anything that only knows `vsync` (e.g. an older Cockpit) stays consistent.
- **Fixed: `install.ps1`, `publish.ps1` and `installer\build_installer.ps1` would not run on
  Windows PowerShell 5.1** - they failed with `Unexpected token 'run' in expression or statement`
  pointing at a line that was perfectly valid. The files are UTF-8 without a byte-order mark, so
  PowerShell 5.1 read them in the ANSI code page: the em dash in a message became three
  characters, the last of which is a smart closing quote, which the parser accepted as the end of
  the string - everything after it was parsed as code. All three scripts (and
  `installer\RedrixMirror.iss`, which Inno Setup read the same way) are ASCII-only again, as
  `install.ps1`'s own header always said they should be, and `build.bat` now warns if a non-ASCII
  character creeps back in.
- **New: `build.bat`** — double-click to build. Checks for the .NET SDK (and names the `winget`
  command if it's missing or older than 9) and then calls the existing PowerShell scripts, so
  the publish flags still live in exactly one place. Targets: `app`, `installer`, `install`,
  `debug`, `clean`; a menu when double-clicked; exit codes for CI.
- **Note on `exclusive` output mode:** a tearing swap chain and DXGI exclusive fullscreen are
  mutually exclusive, so `vrr` is unavailable there and presents like `off` (the log says so).
  In exclusive fullscreen the driver handles VRR itself. Every other output mode gets the
  tearing-capable swap chain at start, which is why `present_mode` needs no restart.

## v1.3.2 — fix a badly darkened picture when the source monitor is in SDR mode

- **Fixed: with HDR turned off on the source monitor, the mirrored picture came out far too dark.**
  Highlights survived, but midtones and shadows were crushed — a mid-grey left the mirror at roughly
  40 % of its real brightness, a dark grey at 20 %. Games looked murky and washed out. Turning the
  tone mapper off did **not** help, because the darkening happened before tone mapping.
- **Root cause: one gamma too many.** Screen capture (both the monitor and the window source) hands
  us 16-bit float frames, and those are **always in a linear colour space — including when the
  display is in SDR mode**. The renderer assumed an SDR display meant gamma-encoded pixels and
  decoded them a second time, so every value was effectively raised to the power of 2.2.
- **Fixed: the tone mapper no longer squashes an SDR source.** It used to roll highlights against
  the configured HDR source peak even when the source had no HDR range at all, dimming pure white
  to about 75 %. It now derives its range from the source that is actually connected: HDR source →
  roll off as before, SDR source → pass the picture straight through, untouched.
- **Fixed: switching HDR on or off is now noticed while the mirror is running.** Previously the
  source's HDR state was only read when the mirror started, so toggling HDR mid-session kept the
  wrong colour maths running until you restarted the mirror. It is now re-checked continuously and
  after every capture recovery, and the change is written to the log.
- **Nothing changes for an HDR source** — that path is mathematically identical to v1.3.1. The one
  exception: if you set the source peak at or below the white point, tone mapping is now skipped
  instead of applied at a neutral setting (with the `hable` and `aces` operators that was never
  truly neutral).
- **Note:** `source peak` and `white point` only affect an HDR source. With an SDR source the
  picture is passed through 1:1 and those two sliders do nothing — use exposure, contrast, gamma
  and saturation to grade it.

## v1.3.1 — fix a rare mid-stream crash (window message pump)

- **Fixed a rare hard crash that could kill the mirror mid-stream.** On long sessions the app could
  vanish instantly (no error dialog, you had to relaunch it), most often after the render pipeline
  had been rebuilt one or more times. This is *not* the capture-loss crash fixed in v1.2.2 — it was
  a separate issue in the window message loop.
- **Root cause.** The window procedure is handed to Windows as a native callback, but the delegate
  backing it could be garbage-collected while Windows was still dispatching messages to the window
  (window and delegate referenced only each other — a cycle the GC is free to collect). When that
  happened, the next window message invoked a freed callback and .NET terminated the process
  immediately (`FailFast: callback on a garbage collected delegate`). A second, related flaw meant
  every window after the first silently reused the first window's callback, so once that first
  window's session ended the pointer could dangle for all later windows.
- **The fix.** The window class is now registered **once per process** against a **static** window
  procedure that lives for the entire process and dispatches to the right window by its handle. The
  collectible cycle is gone, so this class of crash can no longer occur — no matter how many times
  the pipeline rebuilds during a stream.

## v1.3.0 — mirror a single window or fullscreen app (not just the whole screen)

- **New "window" source mode.** Instead of mirroring a whole monitor, you can now mirror **one
  specific window or fullscreen app** — e.g. just your game, not your whole desktop. Pick it from
  a dropdown in **Settings**, the **OBS dock**, or the RitschyBot Cockpit. The old whole-monitor
  mode is unchanged and stays the default.
- **Safer for streaming.** A window source shows *only that window* — when you alt-tab away, the
  mirror keeps showing the app, **never your desktop**. No more accidentally flashing something
  private into the capture card.
- **Built on Windows.Graphics.Capture** — the same modern API OBS uses for its "Windows 10 (1903+)"
  window capture, *not* injection. So: no anti-cheat risk, no admin/elevation mismatch, and it's
  robust across two GPUs (the classic reason OBS' Game Capture goes black on a multi-GPU rig).
- The chosen window is remembered by **app + title**, so it's re-selected automatically next time
  even though Windows hands out fresh window handles on each launch — the same replug-proof
  approach as the monitor selection. If the app isn't running, the mirror refuses to start with a
  clear message instead of mirroring the wrong thing.

## v1.2.2 — self-healing capture (no more crash when the capture drops)

- **The mirror now recovers on its own when the screen capture is lost.** Certain events on the
  source PC (a resolution/refresh change, a game switching to fullscreen, a UAC prompt, or a
  cross-GPU hiccup) make Windows drop the capture session. This is rare — it doesn't happen every
  frame, only when one of those events fires. Previously, when it did, a failed re-grab left the
  app holding a dead capture; the next call into the graphics driver touched freed memory and the
  **whole app crashed and disappeared** — you had to relaunch it mid-stream. Now it retries the
  capture a few times and, if that's not enough, **fully rebuilds the whole render pipeline**
  automatically (with a short, growing back-off), so the picture comes back on its own.
- **No more crash, no silent hang.** If recovery genuinely can't succeed after several attempts,
  the mirror stops cleanly with a clear status instead of crashing — and it never blocks your PC
  from sleeping in that state.

## v1.2.1 — smooth cursor in `fullscreen_block` (mouse-lock)

- **Fixed the laggy/stuttery cursor in `fullscreen_block` mode.** The mouse-lock used a global
  low-level mouse hook that ran on the render thread — which spends most of its time waiting on
  vsync, so every mouse movement system-wide was throttled to the render cadence and felt heavy
  (even though the display stayed at full refresh / G-Sync). The hook now runs on its own
  dedicated, fast-pumping thread, so the cursor stays smooth at full polling rate while the
  display is still mirrored. The mouse is still locked out of the target display — just fluffy
  again.
- No effect on controller/gamepad input (it never went through the hook). Mouse-driven games
  (e.g. shooters) no longer inherit the added input latency while the mirror is running.

## v1.2.0 — keep the PC awake while mirroring

- **Prevent sleep / monitor power-off while mirroring.** As long as the mirror is running, the
  PC no longer dims, blanks, or goes to sleep — just like a video player does during playback.
  No more capture-card display dropping out because Windows turned the screen off mid-stream.
- **On by default**, and you can turn it off: a *„Prevent sleep / display shutdown"*
  checkbox in **Settings** (Image / Tone Mapping) and in the **OBS browser dock**. It's a **live**
  setting — toggling it takes effect immediately, without restarting the mirror.
- The keep-awake hold is released automatically the moment mirroring stops (or if the render
  thread ever exits), so it can never leave your PC stuck awake.

## v1.1.0 — OBS browser dock (remote control for everyone)

- **Built-in OBS / browser control dock.** The app's HTTP agent now serves a small control page at
  `http://<host>:8788/` (and `/dock`). Add it to OBS as a **Custom Browser Dock** (or open it in any
  browser) to control the mirror remotely — no extra app needed:
  - status light (green = mirroring, red = stopped) + one-click **Start / Stop**
  - source / target monitor pickers (identity-stable, like the app)
  - layout & output mode
  - **live image sliders** (saturation / contrast / gamma / exposure / paper-white)
  - **live crop sliders** (on-the-fly crop region)
- Same-origin (served by the agent itself) → no CORS, no extra hosting. Works single-PC
  (`localhost:8788`) or two-PC (`<mirror-pc-ip>:8788`).

## v1.0.2 — status icon, single-instance, About, update check

- **Tray icon now shows status** — green when the mirror is running, red when it's stopped.
- **Single-instance guard** — launching a second copy (or a stray double autostart) no longer
  creates a second tray icon; it just brings the running instance's settings to the front.
- **Version in the settings title bar** (`… — Settings vX.Y.Z`).
- **About section** at the bottom of Settings — version, copyright, MIT license, GitHub link.
- **Update check** — the app checks GitHub for a newer release on start (best-effort) and shows a
  clickable tray notification; you can also check on demand from the About section. (Check only —
  it never downloads or installs anything by itself.)

## v1.0.1 — stable monitor selection (replug-proof)

Monitor selection now survives unplugging/replugging and display-reordering — important for
setups where the capture card isn't always connected.

- Source/target monitors are now remembered by a **stable identity** (EDID device path + name),
  not just the enumeration index. When your monitors come back, the right ones are picked again
  automatically, even if Windows reordered them.
- If a configured monitor is **not connected**, the app now **refuses to start with a clear
  message** (tray balloon / dialog) instead of silently mirroring the wrong screen.
- Settings window flags a saved source/target that's currently disconnected (the selection is
  kept, not lost).
- Fully backward compatible with v1.0.0 configs (falls back to the index until you re-pick once).

## v1.0.0 — first public release

First standalone release of Redrix Mirror — a Windows tray app that mirrors any monitor to a
capture card / target display with proper HDR → SDR tonemapping. Built for dual-PC streaming
setups.

**Highlights**
- Source/target monitor pickers with friendly EDID names; multi-GPU & HDR aware.
- GPU HDR → SDR tonemapping (`bt2390` / `reinhard` / `hable` / `aces`) with live image controls.
- Layout modes: `fit`, `stretch`, `top_strip`, `crop_region`.
- Output modes: `windowed`, `borderless`, `fullscreen_block` (mouse-lock), `exclusive`
  (with automatic fallback when source & target are on different GPUs).
- Lives in the system tray; optional auto-start at login; live config reload.
- Optional HTTP control agent (start/stop, config, displays) for remote/dashboard control.
- **Per-user installer** (`RedrixMirror-Setup-1.0.0.exe`) — no admin/UAC, clean uninstall.
