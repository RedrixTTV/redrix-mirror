# User guide

This guide covers setting Redrix Mirror up for a capture card, then every page of the settings
window in order. For problems and performance tuning, see
[Performance and troubleshooting](TROUBLESHOOTING.md).

- [How it fits into a streaming setup](#how-it-fits-into-a-streaming-setup)
- [First-time setup](#first-time-setup)
- [The tray icon](#the-tray-icon)
- [The settings window](#the-settings-window)
  - [Source & target](#source--target)
  - [Image](#image)
  - [Sync & frames](#sync--frames)
  - [GPU](#gpu)
  - [Crop](#crop)
  - [Audio](#audio)
  - [About](#about)
- [Which settings apply straight away](#which-settings-apply-straight-away)
- [Where your settings and the log are kept](#where-your-settings-and-the-log-are-kept)

---

## How it fits into a streaming setup

```
 Gaming PC                                                 Streaming PC
┌───────────────────────────────────────┐   HDMI    ┌──────────────────────┐
│ Game ──► your monitor                 │  video +  │ Capture card (USB)   │
│   │                                   │   audio   │   ──► OBS / Discord  │
│   └─► Redrix Mirror ──► capture card ─┼──────────►│        ──► stream    │
│        (tone map, fit,    "monitor"   │           └──────────────────────┘
│         game audio)                   │
└───────────────────────────────────────┘
```

On the gaming PC, the capture card's HDMI input appears as an extra monitor. Redrix Mirror draws
a cleaned-up copy of your game onto that monitor, full screen, and optionally plays the game's
audio to it as well. The streaming PC then sees exactly that picture and sound.

---

## First-time setup

### 1. Set the capture card's display mode

Open Windows **Settings → System → Display**, select the capture card's display, and set it to
**1920 × 1080** at **60 Hz**.

Many capture cards tell Windows they're a 4K display, but only send 1080p over USB. Left at 4K,
the picture is scaled down inside the card, which usually looks soft or shimmery, and many cards
only accept 4K at 30 Hz, so half your frames never arrive. At 1080p60 the picture passes
through untouched.

> If you move the card to a different port later, Windows treats it as a new display - set the
> mode again.

### 2. Pick what to mirror and where

Double-click the tray icon to open **Settings**. On the **Source & target** page:

- **Source mode**
  - **`window`** mirrors one application, such as your game. Only that window is shown, so
    alt-tabbing never puts your desktop on stream. This is also the only mode that lets you
    choose which GPU does the work (see [GPU](#gpu)).
  - **`monitor`** mirrors a whole screen, everything on it included.
- **Window** or **Source monitor** - the game, or the screen it runs on. **↻** refreshes the
  list if you started the game after opening Settings.
- **Target monitor** - the capture card.

### 3. Start it

Press **Start mirroring** at the top right of the window, or choose it from the tray menu. The
tray icon goes orange while it starts and green once frames are reaching the card. The status at
the foot of the sidebar shows the frame rate actually being delivered.

### 4. Tune the picture

If the game is in HDR, it will look different on the card than on your HDR monitor, because the
card only shows SDR. Use **Paper white** and **Exposure** on the **Image** page while watching
the stream preview on the streaming PC. Changes show immediately.

### 5. Add the game's audio (optional)

See [Audio](#audio). In short: turn on forwarding, pick the game, choose the capture card under
**Play to**, and press **Apply audio settings**.

### 6. Make it automatic (optional)

On **About**, turn on **Start Redrix Mirror when I sign in** and **Start mirroring automatically
when the app launches**. After that it's running whenever the PC is.

---

## The tray icon

| Colour | Meaning |
|---|---|
| Red | Stopped |
| Orange | Starting, or mirroring is on but nothing has reached the card yet |
| Green | Mirroring - frames are reaching the capture card |

- **Double-click** opens Settings.
- **Right-click** for **Start / Stop mirroring**, **Settings…**, **Open log** and **Exit**, plus
  quick settings so you rarely need the window:

  | Menu item | What it does |
  |---|---|
  | **Source monitor ▸** | Mirror this whole monitor. Picking one also switches the source mode to *monitor*. |
  | **Window ▸** | Mirror this window. Picking one also switches the source mode to *window*. |
  | **Target monitor ▸** | Draw the mirror on this display (your capture card). |
  | **60 fps / 30 fps** | The present mode (*vsync60* / *vsync30*). Applies live. |
  | **HDR tone mapping** | Tone mapping on or off. Applies live. |

  The current choice in each list is ticked. Changing the source, window or target while
  mirroring restarts the render for you, exactly like **Restart render**. If the settings window
  is open it reopens on the same page, so it shows the change. The menu is drawn in Creative
  Stage Arc's dark style.

The app also appears in the Start menu as **Redrix Mirror** and **Redrix Mirror Settings** (the
second opens straight into the settings window).

---

## The settings window

The pages are listed down the **sidebar** on the left. The window follows your Windows light or
dark mode and accent colour.

Each card is a list of settings: the name and a one-line hint on the left, the control on the
right. The hints in the window are kept short; the tables below have the full explanations.

At the **top right of every page**:

- **Start mirroring / Stop mirroring** turns the mirror on and off.
- **Restart render** rebuilds the mirror from scratch. Settings marked *needs a render restart*
  take effect when you press it.
- **Close** hides the window; the app keeps running in the tray.

At the **foot of the sidebar**, the status shows whether it's mirroring, the frame rate being
delivered, the present mode, and the audio route if audio is forwarding. Its dot matches the tray
icon: green when frames are reaching the card, orange while starting, red if it stopped with an
error, grey when stopped.

### Source & target

**Capture source** - what gets mirrored. Changes need a render restart.

| Setting | What it does |
|---|---|
| Source mode | `monitor` mirrors a whole screen; `window` mirrors one application. |
| Source monitor | The screen to mirror, in monitor mode. Remembered by the monitor itself, not its position, so it survives monitors being reordered. |
| Window | The application to mirror, in window mode. Remembered by its program name and title, so it's found again next time it runs. |
| Target monitor | The display to draw on - your capture card. |

**Output** - where the mirror is drawn and how the source is fitted in.

| Setting | What it does |
|---|---|
| Layout mode | How the source's shape is fitted to the card. **`fit`** shows all of it, with black bars if the shapes differ. **`stretch`** fills the frame, ignoring the shape. **`top_strip`** puts the source along the top with black below - useful for ultrawide. **`crop_region`** shows only the rectangle set on the Crop page. If source and card are the same shape, every mode except `crop_region` looks identical. |
| Keep the mouse off the target display | The mirror is a borderless window covering the card's display exactly. With this on (the default), your mouse is pushed back if it strays onto that display, so the cursor can't get lost in the capture card. Applies live. |
| Bit depth | **Leave this at 8 for a capture card.** The card's display is 8-bit, so 10-bit only makes Windows convert every frame for no benefit. 10 is for a display actually running 10 bits per colour. |
| Render width / height | The resolution the mirror draws at. 1920 × 1080 by default. Ideally the same as the card's display mode; if it isn't, every frame is scaled on the way out. |

### Image

**Tone mapping** - only used when the source is **HDR**. An SDR source is passed through
unchanged, and the app notices if you switch HDR on or off while it runs.

| Setting | What it does |
|---|---|
| Tone mapping enabled | Turns HDR → SDR conversion on. Leave it on for HDR sources. |
| Operator | The curve used to squeeze HDR brightness into SDR. **`bt2390`** (default) leaves mid-tones alone and only rolls off the highlights - the most natural. `reinhard`, `hable` and `aces` are alternatives with different contrast and colour. |
| Applied to | **`luminance`** (default) tone maps brightness only, so colours keep their hue. **`channel`** maps red, green and blue separately: punchier, but very bright colours drift towards white or yellow. |
| Highlight desaturation | How much very bright colours fade towards white, as they would on a real display. Only used with `luminance`. |
| Paper white (nits) | How bright normal white should be. **The main brightness control** for an HDR source: raise it if the stream looks dark. |
| Source peak (nits) | The brightest the source gets. Set it near your game's or monitor's peak brightness so highlights roll off at the right point. |

**Grading** - applies to any source, HDR or not.

| Setting | What it does |
|---|---|
| Exposure (stops) | Overall brightness. +1 doubles it, -1 halves it. |
| Saturation | Colour intensity. 1 is unchanged. |
| Contrast | 1 is unchanged. |
| Gamma | Mid-tone brightness. 1 is unchanged. |

**Output quality**

| Setting | What it does |
|---|---|
| Dither the output | Adds invisible noise before rounding to 8 bits, so smooth gradients like skies don't band. Leave it on. |

**While mirroring**

| Setting | What it does |
|---|---|
| Vertical offset (px) | Moves the picture up or down, for a card that crops the top or bottom edge. |
| Show mouse cursor | Draws the cursor into the mirrored picture. Off by default. |
| Prevent sleep and display power-off | Keeps the PC and displays awake while mirroring, so the card can't drop out. On by default. |

### Sync & frames

**Present mode** - how many frames a second go to the card.

| Setting | What it does |
|---|---|
| Present mode | **`vsync60`** - 60 frames a second, the right choice for a 60 Hz capture card. **`vsync30`** - 30 a second, which halves the mirror's work if 30 fps on stream is acceptable. |

The rate is fixed rather than read from the display, because many capture cards report one
refresh rate and accept frames as fast as they're sent.

**While mirroring**

| Setting | What it does |
|---|---|
| Skip frames that did not change | When the source hasn't changed, nothing is redrawn - a static scene costs almost nothing. The card keeps showing the last frame either way. Leave it on. |
| Render thread priority | How promptly Windows wakes the mirror when a frame is ready. `above` (default) suits most setups; `below` puts the game first at the mirror's expense; `highest` is for uneven frame times when the GPU is barely busy. |

**Capture limit** - window mode on Windows 11 24H2 or later.

| Setting | What it does |
|---|---|
| Tight capture limit | Off: Windows sends the mirror at most twice as many frames as it shows, which can never make it miss one. On: the mirror briefly measures how the game is delivering frames, then holds Windows to the fewest that keep 10% above the output rate. That's roughly a third fewer frames copied off the game's GPU when the game runs at 200 fps or more; below that there's nothing to gain, so it stays on the safe limit. If delivery ever falls short, it goes back to the safe limit at once. The log shows what it measured and chose. |

**Threading** - needs a render restart.

| Setting | What it does |
|---|---|
| Run capture on its own thread | Splits capturing and presenting onto two threads so they overlap. Uses slightly more CPU in total, but can smooth delivery, because presenting waits for vsync. |

**CPU affinity** - needs a render restart.

Tick the CPU cores the mirror is allowed to run on. None ticked means all of them, which is
right unless you're also keeping the game off particular cores (with Windows' own affinity or a
tool such as Process Lasso). Pinning doesn't make the mirror cheaper; it makes it predictable,
because it can then only interrupt threads on those cores. CPU 0 handles most of Windows' device
work, so avoid relying on it alone.

### GPU

**Graphics adapters** - every GPU Windows reports, with the one currently drawing the mirror
marked. If that turns out to be the *Microsoft Basic Render Driver*, the CPU is drawing every
pixel: the graphics driver needs installing or repairing.

| Setting | What it does |
|---|---|
| GPU priority | Where the mirror's GPU work ranks against other applications', from -7 to 7. Negative gives way to the game. Default -7, the lowest. |
| Capture format | `auto` (default) picks the right format for the source. `fp16` always captures in HDR-capable 16-bit float. `rgba8` captures in 8-bit, half the memory traffic, but only for an SDR source - an HDR source always uses `fp16`, because 8 bits can't hold its highlights. Needs a render restart. |
| Render GPU | Window mode only - monitor mode always renders on the GPU driving the source monitor. **`auto`** renders on the GPU driving the capture card. **`high_performance`** uses the GPU with the most video memory. A number picks that adapter from the list above. **Choosing your integrated graphics here keeps the mirror's drawing off your game's GPU** - see [Performance](TROUBLESHOOTING.md#keeping-the-game-smooth). |
| Ask Windows for the high-performance GPU | Sets Windows' per-app graphics preference. Only takes effect with Render GPU set to `high_performance`, and is read when the app starts. |

### Crop

Only used when **Layout mode** is **`crop_region`**. The four sliders set the rectangle of the
source to show, as fractions of its size: **X** and **Y** are the top-left corner (0 is the
left or top edge), **Width** and **Height** its size (1 is the full width or height). For
example, X 0.25, Y 0, Width 0.5, Height 1 shows the middle half of the screen. Changes show live.

### Audio

Sends an application's audio to the capture card's HDMI audio, while it keeps playing to your
speakers as usual.

This is different from Windows' **"Listen to this device"**. Listen can only forward an
*input*, so the audio has to leave your PC through a DAC and come back in, and the card gets
your DAC's processed output. Redrix Mirror takes the application's audio from inside Windows,
before any hardware, so the card gets the exact samples the game produced.

**Audio forwarding**

| Setting | What it does |
|---|---|
| Forward audio to the capture card | Turns it on. Off by default. |
| Audio source | **`process`** - one application's audio and nothing else. **`device`** - everything your default output device plays: notifications, browser and voice chat included. |
| Application | The program to capture in `process` mode: its name without `.exe`, or a process ID. The list shows what's running; you can also type a name for something not started yet. |
| Include the application's child processes | Leave this on. Many games, and almost every launcher, play their audio from a different process than the one with the window. |
| Play to | The capture card's playback device - usually named after the card. Not your speakers. |

**Quality and timing** - only change these if something sounds wrong.

| Setting | What it does |
|---|---|
| Buffer (ms) | How much audio is held in hand. Your PC and the capture card run on separate clocks, and this absorbs the difference. Too little causes clicks; too much makes the audio lag the picture. 80 ms suits most setups. |
| Sample format | `32` (float) is what Windows mixes in, so nothing is converted. `16` is for the rare device that refuses float. |

**Apply audio settings** restarts only the audio, never the picture. If the application isn't
running when mirroring starts, the log says so; start it, then press **Apply audio settings**.

Audio problems are written to the log and never interrupt the picture.

### About

| Setting | What it does |
|---|---|
| Check for updates | Asks GitHub whether a newer release exists, and offers to open it. Never installs anything by itself. |
| Start Redrix Mirror when I sign in | Starts the app in the tray at sign-in. |
| Start mirroring automatically when the app launches | Begins mirroring as soon as the app starts, with your saved settings. |
| Open the log | Opens `mirror.log` - the first place to look when something isn't right. |

---

## Which settings apply straight away

- **Live** - shown immediately while mirroring: everything on Image and Crop, present mode,
  skip-unchanged-frames, render thread priority, tight capture limit, GPU priority, layout, and
  keeping the mouse off the target display.
- **Needs a render restart** - press **Restart render**: source mode, monitors and window,
  bit depth, render size, capture format, render GPU, threading and CPU affinity.
- **Audio** - applied by **Apply audio settings**, which never touches the picture.

---

## Where your settings and the log are kept

Everything is in **`%LOCALAPPDATA%\RedrixMirror\`** (paste that into Explorer's address bar):

| File | Contents |
|---|---|
| `mirror_config.json` | All the mirror and audio settings. See the [configuration reference](CONFIGURATION.md). |
| `app_settings.json` | Start at sign-in, automatic mirroring, and the settings window's position. |
| `mirror.log` | What the mirror did and why: devices found, formats chosen, and any problems. |

These are kept outside the program folder, so updating or reinstalling never resets them.
Uninstalling leaves them too; delete the folder to remove them.
