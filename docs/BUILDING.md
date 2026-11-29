# Building from source

- [What you need](#what-you-need)
- [Build](#build)
- [What the installer does](#what-the-installer-does)
- [Automatic builds on GitHub](#automatic-builds-on-github)
- [Making a release](#making-a-release)
- [Project layout](#project-layout)

---

## What you need

On Windows 10 or 11 (64-bit), install the build tools once:

```
winget install Microsoft.DotNet.SDK.9
winget install JRSoftware.InnoSetup
```

Inno Setup is only needed for the installer. The first build also needs an internet connection,
to download the NuGet packages (Vortice.Windows, and the Windows SDK 26100 projections the
capture limit needs).

The finished app is self-contained: the PCs you run it on don't need .NET installed.

---

## Build

Double-click **`build.bat`**. It creates:

- `dist\UCMIROR-x.y.z.exe` - the app, self-contained, so the PC doesn't need .NET installed.
- `dist\UCMIROR-x.y.z-Setup.exe` - the installer.

If Inno Setup isn't installed, it builds the app only and tells you how to get the installer too.

The version is the `set VERSION=` line at the top of `build.bat`. It's stamped into both the exe
(which the in-app update check reads) and the installer.

Behind the scenes it runs:

```
dotnet publish UCMIROR.csproj -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:Version=%VERSION% -o publish
ISCC /Q /DAppVersion=%VERSION% installer\UCMIROR.iss
```

> `build.bat` and `installer\UCMIROR.iss` are kept ASCII-only and checked out with Windows
> line endings (see `.gitattributes`): `cmd.exe` misreads a batch file with Unix line endings, and
> a stray non-ASCII character can break parsing somewhere that looks perfectly fine.

---

## What the installer does

The installer is Inno Setup (`installer\UCMIROR.iss`).

**First install**
- Asks whether to install **for all users** (needs admin, goes to `C:\Program Files\UCMIROR`)
  or **just for you** (no admin, goes to your user's programs folder).
- Lets you choose the folder, and whether to have a **desktop shortcut**, a **Start menu shortcut**
  and **start at sign-in**.
- Installs `UCMIROR.exe`, and a starting `mirror_config.json` beside it. The app copies that
  into `%LOCALAPPDATA%\UCMIROR` the first time it starts, if you have no settings there yet.
- Adds UCMIROR to Windows' Installed apps, with an uninstaller.

**Updating**
- Run a newer installer on a PC that already has the app. Its fixed `AppGuid` finds the existing
  install and **updates it in place**: same folder, same shortcuts and options, those pages skipped.
- If the app is running, setup closes it first and reopens it afterwards.
- Your settings live in `%LOCALAPPDATA%\UCMIROR`, not in the program folder, so they're kept.
- Running the same version again asks whether to reinstall it.
- **Coming from Redrix Mirror** (the name up to v1.23.0, in Program Files or, up to v1.21.0,
  per-user in `%LOCALAPPDATA%\Programs`): setup closes it and runs its uninstallers silently, so
  only UCMIROR is left. On first start the app copies the settings from
  `%LOCALAPPDATA%\RedrixMirror` (never overwriting), and moves start-at-sign-in to the new name.

**Start at sign-in**
- The installer's option and the app's own *Start UCMIROR when I sign in* setting write the
  same Windows entry, so they stay in step. The installer's checkbox always shows what is actually
  set right now.

**Uninstalling**
- Removes the program, its shortcuts and the start-at-sign-in entry, then asks whether to delete
  your settings and log too (no is the default).

Don't change the `AppGuid` in `installer\UCMIROR.iss`. It's how setup recognises an existing
install.

---

## Automatic builds on GitHub

[`.github/workflows/build.yml`](../.github/workflows/build.yml) runs `build.bat` on a
GitHub-hosted Windows machine:

- **On every push to `main` and every pull request** - so a change that doesn't compile is caught
  straight away. The built exe and installer are attached to the run as an artifact called
  `redrix-mirror`, downloadable from the run's page for a while.
- **When a release is published on GitHub** - the same build for that release's tag, then the
  installer and the portable exe are attached to the release. If the release was published
  without a description, that version's section of `CHANGELOG.md` is filled in as its notes.

---

## Making a release

1. **Set the version** in `build.bat` (`set VERSION=1.2.3`) and in `UCMIROR.csproj`
   (`<Version>1.2.3</Version>`).
2. **Add a section to the top of `CHANGELOG.md`** starting `## v1.2.3 - ...`. It becomes the
   release notes.
3. **Commit and push to `main`**, and wait for the build to go green.
4. **On GitHub, open Releases → Draft a new release:**
   - **Choose a tag** → type `v1.2.3` → *Create new tag on publish*, target `main`.
   - Title: `UCMIROR 1.2.3`.
   - Leave the description empty to have it filled in from the changelog, or write your own.
   - **Publish release.**
5. The workflow builds that version and attaches **`UCMIROR-1.2.3-Setup.exe`** and
   **`UCMIROR-1.2.3.exe`** (portable) to the release, a few minutes later. It **refuses** if the tag doesn't
   match `build.bat`'s version, or if the project file disagrees: the in-app update check compares
   the release tag with the version the app reports, so a mismatch would offer people the same
   release forever. If that happens, delete the release and its tag, fix the version, and publish
   again.

People running the app see the new version under **About → Check for updates**, and from the
quiet check at startup.

---

## Project layout

```
Assets/            icons (app, tray states), make_icon.py which draws them, starting config
Audio/             application audio capture and playback to the capture card
Capture/           monitor capture (Desktop Duplication), window capture (WGC), discovery
Render/            the render session, renderer and shaders, frame pacing, the output window
Shell/             tray icon and menu, app info, update check, settings folder
UI/                the theme and the painted controls
installer/         Inno Setup script, and the starting config it installs
docs/              this documentation
Program.cs         entry point: single instance, then the tray
SettingsForm.cs    the settings window
MirrorConfig.cs    every mirror and audio setting, with defaults and validation
AppSettings.cs     start-up and window settings
build.bat          builds the app and the installer
```

| File | What it is |
|---|---|
| `Render/MirrorEngine.cs` | The render session: devices, capture, pacing, presenting, recovery, live config reload. |
| `Capture/Capture.cs` | Monitor capture (DXGI Desktop Duplication). |
| `Capture/WindowCapture.cs` | Window capture (Windows Graphics Capture), including the capture limits. |
| `Capture/CapturePump.cs` | The optional separate capture thread. |
| `Render/FrameMeter.cs` | Measures the source and output rates, and decides which frames to keep. |
| `Render/Renderer.cs`, `Render/Shaders.cs` | The swap chain and the HLSL shaders: tone mapping, grading, layout, dithering. |
| `Render/Win32Window.cs` | The output window and the mouse block. |
| `Audio/AudioBridge.cs`, `Audio/WasapiInterop.cs` | Per-application audio capture and playback to the capture card. |
| `Shell/TrayContext.cs`, `Shell/TrayMenu.cs`, `Shell/AppIcon.cs` | The tray icon, its menu and state colours. |
| `UI/Theme.cs`, `UI/Controls.cs` | The look: Windows light/dark and accent colour, and the painted controls. |

How it all works inside is in [ARCHITECTURE.md](ARCHITECTURE.md).
