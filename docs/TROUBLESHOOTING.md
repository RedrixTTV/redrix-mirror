# Performance and troubleshooting

- [Keeping the game smooth](#keeping-the-game-smooth)
- [Reading the log](#reading-the-log)
- [Picture problems](#picture-problems)
- [Audio problems](#audio-problems)
- [Starting and running problems](#starting-and-running-problems)
- [Resetting everything](#resetting-everything)

---

## Keeping the game smooth

When the mirror runs on the same PC as the game, they share a CPU and usually a GPU. These are
the changes that make the most difference, biggest first. Most were found tuning a real
setup - an RTX 4080 SUPER, a 1440p HDR monitor and a 1080p60 USB capture card.

### 1. Mirror the window, and render on the integrated graphics

In **window** mode the mirror can draw on any GPU (**GPU → Render GPU**). If your CPU has
integrated graphics, choose that adapter. The mirror's drawing then never competes with the
game for the main GPU, which is what causes frame-time spikes in game. In testing this removed
in-game frame drops entirely.

The trade-off is that frames have to travel between the two GPUs. The next two steps keep that
cheap.

### 2. Plug the capture card into the motherboard

If the mirror renders on the integrated graphics but the capture card is plugged into the main
GPU, every finished frame is copied back to the main GPU and Windows composites it there. Plug
the capture card into the **motherboard's** HDMI or DisplayPort output instead: the display then
belongs to the integrated graphics, and the main GPU drops out of the output side completely.

### 3. Match the capture card's mode to the render size

Set the capture card's display to **1920 × 1080 at 60 Hz** in Windows display settings, and leave
**Render width / height** at 1920 × 1080. If they differ, every frame is scaled on its way out,
which can keep Windows compositing that display. The log warns you when they don't match.

### 4. Leave bit depth at 8

A capture card's display is 8-bit SDR. A 10-bit output makes Windows (`dwm.exe`) convert every
frame before showing it, on the GPU driving the card, for no visible gain. Releases before
v1.19.1 defaulted to 10, and saved settings carry over between versions, so check **Source &
target → Bit depth** if you've used an older one. The log warns you if it's still 10.

### 5. Let the capture limit work (Windows 11 24H2 or later)

By default, Windows hands the mirror every frame the game draws - 150 or 240 a second - while
the mirror only shows 60. On Windows 11 24H2 and later, Redrix Mirror tells Windows to send at
most twice the output rate, so most of those frames are never copied off the game's GPU at all.
Look for **"Capture throttled"** in the log to confirm.

If your game runs at **200 fps or more**, also turn on **Sync & frames → Tight capture limit**.
It measures how the game is delivering frames and trims the limit further - roughly a third
fewer frames copied - while backing off at once if delivery ever falls short.

### 6. Cap the game's frame rate

To capture a game, Windows may have to composite every frame it draws instead of letting the
game send them straight to the monitor. That work happens on the main GPU, once per game frame,
so a game at 240 fps costs four times as much as one at 60. A cap even a little below your
current frame rate gives back headroom directly. [PresentMon](https://github.com/GameTechDev/PresentMon)
shows whether this is happening: the game's present mode changes from *Hardware: Independent
Flip* to *Composed: Flip* while mirroring.

### 7. Use vsync 30 if 30 fps on stream is acceptable

**Sync & frames → Present mode → vsync30** halves every per-frame cost of the mirror, and with
the capture limit, the number of frames copied off the game's GPU too.

### 8. Smaller settings

- **GPU priority** (GPU page) defaults to -7, the lowest, so the game's GPU work always goes first.
  Leave it there.
- **Skip frames that did not change** - keep it on.
- **Show mouse cursor** - keep it off unless you need it; drawing it costs a little per frame.
- **Render thread priority** - `below` puts the game first at the mirror's expense, if the mirror
  is the one that should give way.
- **CPU affinity** - if you keep the game off certain cores (with Windows or Process Lasso), pin
  the mirror to those cores so it can only interrupt itself.

### What can't be removed

Windows has to touch each frame on the game's GPU to hand it over, so capturing always costs
something there. The only way around it would be hooking into the game itself, which is exactly
what anti-cheat looks for, so Redrix Mirror doesn't.

---

## Reading the log

**About → Open the log**, or **Open log** in the tray menu. It's
`%LOCALAPPDATA%\RedrixMirror\mirror.log`. Each session starts with what was found and chosen.
Lines worth knowing:

| Log line | Meaning |
|---|---|
| `Output rendered by: ...` | Which GPU is drawing the mirror, and why that one. |
| `WARNING: that is a SOFTWARE renderer` | The CPU is drawing every pixel. The graphics driver needs installing or repairing. |
| `This is NOT the adapter driving the target display` | Rendering on one GPU and showing on another. Expected with integrated-graphics rendering; see [step 2](#2-plug-the-capture-card-into-the-motherboard). |
| `Direct scan-out: possible` | Windows shows the mirror without compositing it - the cheapest way to the card. |
| `Direct scan-out: not possible, because ...` | Names what makes Windows composite each frame in `dwm.exe`, and so what to change. Rendering on integrated graphics with the card on the main GPU is expected here; see [step 2](#2-plug-the-capture-card-into-the-motherboard). |
| `Capture throttled: ...` | The capture limit is working. |
| `Capture throttle unavailable on this Windows build` | Windows is older than 11 24H2; the limit can't be used. |
| `Tight capture limit: delivery step ... -> limit ...` | What the tight limit measured and chose. |
| `Tight capture limit: ... back to the safe limit` | The game slowed down or became uneven; it backed off, and will measure again. |
| `output_bit_depth is 10 but the target display is SDR` | Set Bit depth to 8 ([step 4](#4-leave-bit-depth-at-8)). |
| `Render size ... differs from the target's mode` | Match them ([step 3](#3-match-the-capture-cards-mode-to-the-render-size)). |
| `Capture format: FP16 linear` / `8-bit sRGB` | The format frames are captured in. FP16 for HDR. |
| `Audio: capturing process "..."` / `Audio: ... -> "..."` | Audio is forwarding, and to which device. |
| `Audio: no running process matches "..."` | The application wasn't running. Start it, then *Apply audio settings*. |

---

## Picture problems

**Grey or washed-out picture.** The source is HDR and isn't being tone mapped. Check **Image →
Tone mapping enabled** is on.

**Too dark, or too bright.** Adjust **Paper white** first; it's the main brightness control for
an HDR source. Then **Exposure** for overall brightness.

**Bright colours look odd - neon or shifted towards yellow.** Use **Applied to: luminance**, and
raise **Highlight desaturation** a little.

**Banding in skies and gradients.** Turn on **Dither the output**.

**Pixelated or blocky on the streaming PC.** Usually not the mirror:

1. Set the capture card's display to **1920 × 1080 at 60 Hz**. At 4K the card scales down
   internally, and many cards only accept 4K at 30 Hz.
2. On the streaming PC, plug the card into a **USB 3** port (usually blue). On USB 2, most cards
   can only send 1080p as heavily compressed JPEG.
3. Test the card locally on the streaming PC - for example, open it in OBS's video capture
   device or another viewer. If it's clean there but blocky in a call or stream, the blockiness
   comes from that app's video encoder and bitrate, not the capture.

**Picture is shifted, or the card cuts off an edge.** Use **Image → Vertical offset**.

**Wrong shape or black bars.** Pick a different **Layout mode**. If the source and card are the
same shape, all modes except `crop_region` look identical.

**Occasional repeated frames or stutter on stream.** Turn **Tight capture limit** off and see if
it stops. Otherwise check the game's own frame rate is above 60 - the mirror can't show frames
the game didn't draw.

---

## Audio problems

**No game audio on the stream.** Check in this order:

1. **Audio → Forward audio to the capture card** is on, and you pressed **Apply audio settings**.
2. The game is running, and **Application** matches it. Try picking it from the list rather
   than typing it. Leave **Include the application's child processes** on - many games play
   sound from a separate process.
3. **Play to** is the capture card, not your speakers.
4. On the streaming PC, the capture card is selected as the audio source in OBS or whichever app
   you use.
5. Check the log for `Audio:` lines. Per-application capture needs Windows 10 2004 or later; if
   it fails there, try **Audio source: device**.

**Audio crackles or drops out.** Raise **Buffer (ms)**, to 120 or 150. The PC and the capture
card run on separate clocks, and a larger buffer absorbs more difference between them.

**Audio lags behind the picture.** Lower **Buffer (ms)**. 80 ms is the default; much below 40
risks crackling.

**Audio is doubled or echoes.** Windows' **Listen to this device** is probably still on as
well, sending the same audio a second way. Turn it off: *Settings → System → Sound → More sound
settings → Recording*, open your device's properties, then **Listen**, and untick **Listen to
this device**.

**Notifications, music or voice chat are on the stream.** Use **Audio source: process**, which
captures only the chosen application. `device` captures everything on that output.

---

## Starting and running problems

**Mirroring won't start, or keeps restarting.** Open the log. The last lines say what failed.
Common causes:

- *Window '...' not found (is the application running?)* - the game isn't running, or was picked under a different name. Start it,
  press **↻** next to **Window**, pick it again, and press **Restart render**.
- *Duplication* errors in monitor mode - Windows limits how many programs can capture the same
  monitor at once, and some overlays and recorders use that slot. Close other capture software
  and press **Restart render**, or use window mode.
- A monitor was unplugged or renumbered - choose it again on **Source & target**.

**"It says it's mirroring, but the card shows nothing."** Check **Target monitor** is the
capture card. The tray icon stays orange until the mirror is actually delivering frames.

**The mouse disappears.** With **Keep the mouse off the target display** on, the mouse is kept
off the capture card's display. If it seems lost, move it back the way it came; if a game left it there, alt-tab.

**`dwm.exe` uses a lot of CPU or GPU while mirroring.** `dwm.exe` is the Windows component that
hands captured frames over and draws the desktop. Steps 2-7 of
[Keeping the game smooth](#keeping-the-game-smooth) all reduce its work; steps 4 and 5 most.

**Windows protected your PC.** The installer isn't code-signed. Click **More info → Run anyway**.

**Check for updates says it failed.** You're offline, or GitHub's rate limit was hit. It
retries next time; nothing else is affected.

**Is it safe with anti-cheat?** It uses documented Windows capture APIs and never injects into a
game, hooks it, or reads its memory. Nobody outside an anti-cheat vendor can promise how their
software behaves, but there's nothing here of the kind anti-cheat looks for.

---

## Resetting everything

1. **Exit** from the tray menu.
2. Delete `%LOCALAPPDATA%\RedrixMirror\mirror_config.json` (and `app_settings.json`, to reset
   start-up options too).
3. Start Redrix Mirror again. It starts with the defaults.
