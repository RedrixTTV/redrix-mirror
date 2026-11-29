# Building from source

- [What you need](#what-you-need)
- [The quick way: build.bat](#the-quick-way-buildbat)
- [The scripts behind it](#the-scripts-behind-it)
- [Automatic builds on GitHub](#automatic-builds-on-github)
- [Making a release](#making-a-release)
- [Project layout](#project-layout)

---

## What you need

- **Windows 10 or 11, 64-bit.**
- **[.NET 9 SDK](https://dotnet.microsoft.com/download/dotnet/9.0)** -
  `winget install Microsoft.DotNet.SDK.9`
- **[Inno Setup 6](https://jrsoftware.org/isinfo.php)**, only for building the installer -
  `winget install JRSoftware.InnoSetup`
- **An internet connection for the first build**, which downloads the NuGet packages:
  Vortice.Windows, and the Windows SDK 26100 projections the capture limit needs.

The finished app is self-contained: the PCs you run it on don't need .NET installed.

---

## The quick way: build.bat

Double-click **`build.bat`** for a menu, or run it from a console with a target:

```bat
build.bat             :: self-contained publish\RedrixMirror.exe (the default)
build.bat installer   :: app + installer -> installer\out\Redrix-Mirror-Setup-x.y.z.exe
build.bat install     :: app, then install it for the current user (no installer)
build.bat debug       :: quick Debug build into bin\ (needs .NET installed to run)
build.bat clean       :: delete bin, obj, publish and installer\out
```

If a prerequisite is missing, it prints the `winget` command to install it instead of failing
with a wall of build output. Exit codes: `0` success, `1` build failed, `2` bad usage, `3`
prerequisite missing.

---

## The scripts behind it

`build.bat` only checks prerequisites and calls these, which hold the actual build steps and can
be run directly:

```powershell
# Self-contained single-file exe -> publish\RedrixMirror.exe
powershell -ExecutionPolicy Bypass -File publish.ps1

# The exe, then the installer -> installer\out\Redrix-Mirror-Setup-x.y.z.exe
powershell -ExecutionPolicy Bypass -File installer\build_installer.ps1

# Copy the published app into place and create shortcuts, without an installer
powershell -ExecutionPolicy Bypass -File install.ps1
```

`publish.ps1` runs:

```
dotnet publish -c Release -r win-x64 --self-contained -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o publish
```

> The `.bat`, `.ps1` and `.iss` files are kept ASCII-only and checked out with Windows line
> endings (see `.gitattributes`). Windows PowerShell 5.1 reads a script without a byte-order mark
> in the ANSI code page, so a single non-ASCII character - a typographic dash, say - can break
> parsing somewhere that looks perfectly fine.

---

## Automatic builds on GitHub

[`.github/workflows/build.yml`](../.github/workflows/build.yml) builds the app and installer on a
GitHub-hosted Windows machine:

- **On every push to `main` and every pull request** - so a change that doesn't compile is caught
  straight away. The built exe and installer are attached to the run as an artifact called
  `redrix-mirror`, downloadable from the run's page for a while.
- **When a release is published on GitHub** - the same build for that release's tag, then the
  installer and the portable exe are attached to the release. If the release was published
  without a description, that version's section of `CHANGELOG.md` is filled in as its notes.

It runs the same `installer\build_installer.ps1` as `build.bat`, so a green build there means the
local build works too.

---

## Making a release

1. **Set the version in both places:**
   - `RedrixMirror.csproj` → `<Version>1.2.3</Version>`
   - `installer\RedrixMirror.iss` → `#define MyAppVersion "1.2.3"`
2. **Add a section to the top of `CHANGELOG.md`** starting `## v1.2.3 - ...`. It becomes the
   release notes.
3. **Commit and push to `main`**, and wait for the build to go green.
4. **On GitHub, open Releases → Draft a new release:**
   - **Choose a tag** → type `v1.2.3` → *Create new tag on publish*, target `main`.
   - Title: `Redrix Mirror 1.2.3`.
   - Leave the description empty to have it filled in from the changelog, or write your own.
   - **Publish release.**
5. The workflow builds that version and attaches **`Redrix-Mirror-Setup-1.2.3.exe`** and
   **`RedrixMirror.exe`** to the release, a few minutes later. It **refuses** if the tag doesn't
   match the version in both files: the in-app update check compares the release tag with the
   version the app reports, so a mismatch would offer people the same release forever. If that
   happens, delete the release and its tag, fix the version, and publish again.

People running the app see the new version under **About → Check for updates**, and from the
quiet check at startup.

---

## Project layout

| Path | What it is |
|---|---|
| `MirrorEngine.cs` | The render session: devices, capture, pacing, presenting, recovery, live config reload. |
| `Capture.cs` | Monitor capture (DXGI Desktop Duplication). |
| `WindowCapture.cs` | Window capture (Windows Graphics Capture), including the capture limits. |
| `CapturePump.cs` | The optional separate capture thread. |
| `FrameMeter.cs` | Measures the source and output rates, and decides which frames to keep. |
| `Renderer.cs`, `Shaders.cs` | The swap chain and the HLSL shaders: tone mapping, grading, layout, dithering. |
| `AudioBridge.cs`, `WasapiInterop.cs` | Per-application audio capture and playback to the capture card. |
| `Win32Window.cs` | The output window and the cursor block. |
| `MirrorConfig.cs`, `AppSettings.cs`, `UserData.cs` | Settings: keys, defaults, file location, atomic saves. |
| `SettingsForm.cs`, `Controls.cs`, `Theme.cs` | The settings window and its controls. |
| `TrayContext.cs`, `AppIcon.cs` | The tray icon, its menu and state colours. |
| `MonitorNames.cs`, `WindowEnum.cs`, `GpuInfo.cs` | Monitor, window and GPU discovery. |
| `UpdateCheck.cs`, `AppInfo.cs` | The release check and app metadata. |
| `assets/` | Icons, and `make_icon.py`, which draws them. |
| `installer/` | The Inno Setup script and the starting config it installs. |
| `docs/` | This documentation. |

How it all works inside is in [ARCHITECTURE.md](ARCHITECTURE.md).
