<p align="center">
  <img src="docs/icon.png" width="112" alt="UCMIROR logo">
</p>

<h1 align="center">UCMIROR</h1>
<p align="center"><b>Universal Capture Mirror</b> · formerly Redrix Mirror</p>

<p align="center">
  <b>Mirror a monitor, or just your game window, to a capture card - with proper HDR&nbsp;→&nbsp;SDR tone mapping and the game's own audio.</b>
</p>

<p align="center">
  A lightweight Windows tray app for <b>dual-PC and capture-card streaming setups</b>.
</p>

<p align="center">
  <a href="https://github.com/RedrixTTV/redrix-mirror/releases/latest"><img src="https://img.shields.io/github/v/release/RedrixTTV/redrix-mirror?color=2ea0c9" alt="Latest release"></a>
  <a href="https://github.com/RedrixTTV/redrix-mirror/actions/workflows/build.yml"><img src="https://github.com/RedrixTTV/redrix-mirror/actions/workflows/build.yml/badge.svg" alt="Build"></a>
  <img src="https://img.shields.io/badge/platform-Windows%2010%20%2F%2011%20(x64)-2ea0c9" alt="Windows 10 / 11 x64">
  <img src="https://img.shields.io/badge/license-MIT-3aa757" alt="MIT license">
</p>

---

## What it's for

In a **two-PC streaming setup**, the gaming PC sends its picture through an HDMI capture card
into a second PC, which does the encoding and streaming. The capture card shows up on the
gaming PC as just another monitor, so the question is what to put on that monitor.

The usual answers all have a catch:

- **Mirroring or duplicating a display in Windows** forces both displays into the same mode, and
  an HDR game arrives on the capture card **washed-out and grey**, because the card captures SDR.
- **OBS's Fullscreen Projector** needs OBS running on the gaming PC, eats a whole display, and
  your mouse keeps wandering into it mid-game.
- **Windows' "Listen to this device"** for audio can only forward an *input*, so the game's
  sound has to go out through your DAC and back in again - the capture card gets your DAC's
  processed output, not the game's own audio.

**UCMIROR** does this one job properly. It takes a monitor, or a single window such as
your game, **tone maps HDR to SDR on the GPU**, fits it to the capture card's resolution, keeps
your mouse out of that display, and sends the result to the capture card. It can also send the
**game's own audio**, taken from inside Windows before any hardware touches it, to the capture
card's HDMI audio.

It runs from the system tray, applies most changes while it's running, and is built to cost
the game as little as possible.

<p align="center">
  <img src="docs/ui-mockup.png" width="720" alt="UCMIROR settings window">
</p>
<p align="center">
  <sub>The settings window, laid out from the exact positions, sizes and colours in the code. It
  follows your Windows light or dark mode and accent colour, and uses Segoe UI, so yours will
  differ a little.</sub>
</p>

---

## Features

**Picture**
- **Mirror a whole monitor or a single window.** Window mode shows only that window, so
  alt-tabbing never flashes your desktop onto the stream.
- **HDR → SDR tone mapping** (BT.2390, Reinhard, Hable, ACES), with live exposure, saturation,
  contrast, gamma and paper-white controls. An SDR source passes straight through untouched.
- **Fits any shape onto the card**: fit with black bars, stretch, a top strip for ultrawide, or
  a cropped region.
- **Renders at 1920×1080 by default**, whatever the capture card claims to be - shading 4K to
  feed a 1080p card is work thrown away.
- **Locks the mouse out** of the capture card's display, so it can't get lost there mid-game.

**Audio**
- **Forwards one application's audio** (or a whole output device's) to the capture card's HDMI
  audio. The app keeps playing to your speakers as normal; the card gets the same samples,
  digitally, with no DAC round trip.

**Light on the game**
- **Renders on any GPU in window mode** - including the integrated graphics - so the mirror's
  drawing stays off the GPU your game is using.
- **Never copies frames it won't show**, and on Windows 11 24H2 asks Windows not to hand them
  over in the first place. An optional tight limit measures the game and trims further.
- **Waits for frames instead of polling for them**, never spins a CPU core, never raises the
  system timer resolution, and skips redraws when nothing changed.
- **CPU affinity, thread priority and GPU priority** controls for when the game and the mirror
  share a machine.

**Everyday**
- **System tray app** with a coloured icon: red when stopped, orange while starting, green while
  mirroring. Its menu has quick settings for the source monitor, window, target monitor, 60/30 fps
  and HDR tone mapping. Optional start at sign-in and automatic mirroring on launch.
- **Looks at home on Windows 11**: follows your light or dark mode and accent colour.
- **Installs to Program Files** and **updates in place**: each new installer finds the existing
  install, closes the app, updates it and reopens it.
- **Settings survive updates**, kept in your user profile rather than next to the program.
- **Keeps the PC awake** while mirroring, so the capture card can't drop out mid-stream.
- **No network listener**: it opens no ports. The only network request is an optional check
  for new releases.

---

## Requirements

| | |
|---|---|
| **Windows** | Windows 10 version 2004 or later, 64-bit. Windows 11 24H2 or later for the capture limits (see below). |
| **Graphics** | Any DirectX 11 GPU. Integrated graphics are fine, and often the best place to render. |
| **.NET** | Nothing to install - the app is self-contained. |
| **Capture card** | Anything that shows up in Windows as a display. 1080p60 cards work best set to 1920×1080 at 60 Hz. |

Some features need a newer Windows:

| Feature | Needs |
|---|---|
| Mirroring a single window | Windows 10 2004 or later |
| Forwarding one application's audio | Windows 10 2004 or later; officially Windows 11 / build 20348 |
| Capture limit and tight capture limit | Windows 11 24H2 (build 26100) or later |

On older builds those features switch themselves off and say so in the log; everything else
works as normal.

---

## Install

1. Go to the [**latest release**](https://github.com/RedrixTTV/redrix-mirror/releases/latest)
   and download **`UCMIROR-x.y.z-Setup.exe`**.
2. Run it, and choose whether to install **for all users** (into `C:\Program Files\UCMIROR`,
   with an admin prompt) or **just for you** (no admin).
3. Choose the folder if you like, whether you want **desktop** and **Start menu** shortcuts, and
   whether it should **start when you sign in**. Then finish - the app starts in your system tray,
   running `UCMIROR.exe` from the folder it was installed to.

> **Windows SmartScreen:** the installer isn't code-signed, so Windows may show *"Windows
> protected your PC"*. Click **More info → Run anyway**.

**Portable instead:** each release also has `UCMIROR-x.y.z.exe` on its own. Put it anywhere and
run it - no installer, nothing else needed. Settings are kept in the same place either way.

---

## Quick start

For the usual dual-PC setup - mirroring your game to an HDMI capture card:

1. **Set the capture card's display to 1920×1080 at 60 Hz** in Windows *Settings → System →
   Display*. Many cards advertise 4K but only send 1080p over USB, and scaling down inside the
   card looks worse and can halve the frame rate.
2. **Double-click the tray icon** to open Settings.
3. On **Source & target**:
   - **Source mode** - `window` to mirror just the game, or `monitor` for a whole screen.
   - **Window** (or **Source monitor**) - pick your game, or the screen it runs on.
   - **Target monitor** - the capture card.
   - Leave **Bit depth** at `8` and the render size at **1920×1080**.
4. Press **Start mirroring**. The tray icon turns green and the picture appears on the card.
5. If your game is **HDR**, adjust **Paper white** and **Exposure** on the **Image** page until
   it looks right on the stream. Changes show straight away.
6. For **game audio on the stream**, open the **Audio** page: turn on forwarding, pick your
   game under **Application**, set **Play to** to the capture card, and press **Apply audio
   settings**.

The [**User guide**](docs/USER_GUIDE.md) walks through every page and setting.

---

## Updating

Download and run the newer installer. It **finds your existing install and updates it in place**
- same folder, same shortcuts, same startup option - closing UCMIROR first if it's running
and reopening it afterwards. **Your settings are kept**: they live in
`%LOCALAPPDATA%\UCMIROR`, not in the program folder.

**Coming from Redrix Mirror** (this app's name up to v1.23.0): run the UCMIROR installer as
normal. It closes and removes Redrix Mirror - from Program Files, or the per-user copy v1.21.0
and earlier installed - and installs UCMIROR in its place. Your settings are copied over from
`%LOCALAPPDATA%\RedrixMirror` on first start, and if it started at sign-in, it still does. The
old settings folder is left alone; delete it once you're happy.

To see whether there's a newer version: **Settings → About → Check for updates**. The app also
checks quietly once at startup. It only ever tells you; it never downloads or installs anything
by itself.

## Uninstalling

*Settings → Apps → Installed apps → UCMIROR → Uninstall.* This removes the program, its
shortcuts and the start-at-sign-in entry, then asks whether to **delete your settings too**. Say
no (the default) and a reinstall picks up where you left off.

---

## Documentation

| | |
|---|---|
| [User guide](docs/USER_GUIDE.md) | Setting it up for a capture card, and every page and setting explained. |
| [Performance and troubleshooting](docs/TROUBLESHOOTING.md) | Keeping the game smooth, reading the log, and fixes for common problems. |
| [Configuration reference](docs/CONFIGURATION.md) | Every key in `mirror_config.json`, its default, and whether it applies live. |
| [Building from source](docs/BUILDING.md) | Building the exe and installer yourself, and how releases are made. |
| [Architecture](docs/ARCHITECTURE.md) | How the capture, pacing, tone mapping and audio work inside. |
| [Changelog](CHANGELOG.md) | What changed in each version, and why. |

---

## Building from source

On Windows, install the build tools once:

```
winget install Microsoft.DotNet.SDK.9
winget install JRSoftware.InnoSetup
```

Then double-click **`build.bat`**. It creates:

- `dist\UCMIROR-x.y.z.exe` - the app, self-contained, so the PC doesn't need .NET installed.
- `dist\UCMIROR-x.y.z-Setup.exe` - the installer.

Every push is also built on GitHub's Windows machines, and publishing a release on GitHub builds
that version and attaches the installer to it automatically. Details in
[docs/BUILDING.md](docs/BUILDING.md).

---

## Is it safe with anti-cheat?

UCMIROR uses documented Windows APIs to capture: Desktop Duplication for monitors,
Windows Graphics Capture for windows, and Windows' own per-application audio loopback - the
same one OBS's application audio capture uses. It never injects into a game, hooks it, or reads
its memory. Nobody outside an anti-cheat vendor can promise how their software will behave, but
there is nothing here of the kind anti-cheat looks for.

---

## Credits and license

UCMIROR is based on [**RitschyMirror**](https://github.com/RitschyRigz/ritschy-mirror)
by **RitschyRigz**, released under the MIT license. About a third of today's code is still
theirs, and their copyright notice is kept in [LICENSE](LICENSE) as the license requires.

Built with C# / .NET 9 and [Vortice.Windows](https://github.com/amerkoleci/Vortice.Windows)
(Direct3D 11 / DXGI).

[MIT](LICENSE) © 2026 RitschyRigz, © 2026 Redrix.
