# Configuration reference

Every setting Redrix Mirror stores lives in **`%LOCALAPPDATA%\RedrixMirror\mirror_config.json`**.
The settings window writes it for you, so there's normally no reason to open it, but it's plain
JSON and can be edited by hand. A key that's missing takes its default.

**Applies** says when a change takes effect:

- **Live** - while mirroring, within a quarter of a second.
- **Render restart** - when you press *Restart render*, or next time mirroring starts.
- **Apply audio settings** - when you press that button on the Audio page. It never restarts the picture.

The file is saved in one step (written to a temporary file, then swapped in), so the running
mirror never reads a half-written one; a file it can't read is skipped rather than treated as defaults.

`app_settings.json`, in the same folder, holds only start-at-sign-in, automatic mirroring and
the settings window's position.

## Picture and tone mapping

| Key | Type | Default | Applies | Meaning |
|---|---|---|---|---|
| `tonemap_enabled` | bool | `true` | Live | Convert HDR to SDR. Only acts on an HDR source; SDR passes through unchanged. |
| `operator` | string | `"bt2390"` | Live | Tone curve: `bt2390`, `reinhard`, `hable`, `aces`. |
| `tonemap_mode` | string | `"luminance"` | Live | `luminance` (tone maps brightness, keeps hue) or `channel` (per colour channel). |
| `highlight_desat` | number | `0.25` | Live | How far very bright colours fade towards white, 0-1. `luminance` mode only. |
| `target_paperwhite` | number | `200` | Live | Brightness of normal white on the SDR output, in nits. The main HDR brightness control. |
| `source_peak_nits` | number | `1000` | Live | Brightest level the HDR source reaches, in nits. Highlights roll off towards it. |
| `exposure` | number | `0` | Live | Overall brightness in stops (+1 doubles). |
| `saturation` | number | `1` | Live | Colour intensity; 1 is unchanged. |
| `contrast` | number | `1` | Live | 1 is unchanged. |
| `gamma` | number | `1` | Live | Mid-tone brightness; 1 is unchanged. |
| `dither` | bool | `true` | Live | Dither before rounding to the output bit depth, so gradients don't band. |

## Source and target

| Key | Type | Default | Applies | Meaning |
|---|---|---|---|---|
| `capture_mode` | string | `"monitor"` | Render restart | `monitor` or `window`. |
| `source_key` | string | `""` | Render restart | Source monitor's stable identity (device path), so reordering monitors doesn't change the pick. |
| `source_label` | string | `""` | Render restart | Source monitor's name, used if the key no longer matches. |
| `source_display` | int | `0` | Render restart | Source monitor's position in the list. Fallback for `source_key`. |
| `window_exe` | string | `""` | Render restart | Window mode: the program to mirror, by executable name. |
| `window_title` | string | `""` | Render restart | Window mode: its window title, used to tell apart several windows of one program. |
| `target_key` | string | `""` | Render restart | Target monitor's stable identity (device path). |
| `target_label` | string | `""` | Render restart | Target monitor's name, used if the key no longer matches. |
| `target_display` | int | `0` | Render restart | Target monitor's position in the list. Fallback for `target_key`. |

## Output

| Key | Type | Default | Applies | Meaning |
|---|---|---|---|---|
| `cursor_block` | bool | absent (follows output_mode: on) | Live | Keep the mouse off the target display. Absent in configs from before v1.21.0, which then follow `output_mode`. |
| `output_mode` | string | `"fullscreen_block"` | Live | Legacy, read by older versions: `fullscreen_block` or `borderless`. Since v1.21.0 it only stands in for a missing `cursor_block` (`fullscreen_block` = on); the settings window keeps the two in step. |
| `layout_mode` | string | `"top_strip"` | Live | `fit`, `stretch`, `top_strip`, `crop_region`. The installer's starting config sets `fit`. |
| `content_offset_y` | int | `0` | Live | Moves the picture up (negative) or down, in pixels. |
| `output_width` | int | `1920` | Render restart | Render width. Anything under 640x480 means 1920x1080. |
| `output_height` | int | `1080` | Render restart | Render height. |
| `output_bit_depth` | int | `8` | Render restart | `8` or `10`. Use 8 for a capture card. |
| `show_cursor` | bool | `false` | Live | Draw the mouse cursor into the mirrored picture. |
| `keep_awake` | bool | `true` | Live | Keep the PC and displays awake while mirroring. |

## Crop

| Key | Type | Default | Applies | Meaning |
|---|---|---|---|---|
| `crop_x` | number | `0` | Live | Crop rectangle's left edge, 0-1 of the source width. Used by `crop_region`. |
| `crop_y` | number | `0` | Live | Crop rectangle's top edge, 0-1 of the source height. |
| `crop_w` | number | `1` | Live | Crop rectangle's width, 0-1. |
| `crop_h` | number | `1` | Live | Crop rectangle's height, 0-1. |

## Frames and performance

| Key | Type | Default | Applies | Meaning |
|---|---|---|---|---|
| `present_mode` | string | `"vsync60"` | Live | `vsync60` or `vsync30`. Anything else, including the old `vsync` and `off`, means `vsync60`. |
| `vsync` | bool | `true` | Live | Legacy, kept for old configs. No longer decides anything. |
| `idle_skip` | bool | `true` | Live | Don't redraw when the source hasn't changed. |
| `capture_limit_tight` | bool | `false` | Live | Window mode, Windows 11 24H2+: measure the game's delivery and hold capture to the fewest frames that stay 10% above the output rate. |
| `render_priority` | string | `"above"` | Live | Render thread priority: `above`, `normal`, `below`, `highest`. |
| `gpu_priority` | int | `-7` | Live | GPU scheduling priority, -7 to 7. Negative gives way to other applications. |
| `cpu_affinity` | string | `"off"` | Render restart | `off` (all CPUs), or the CPUs to run on: `"3"`, `"6,7"`, `"4 5 6 7"`. |
| `multi_threaded` | bool | `false` | Render restart | Run the capture on its own thread. |
| `capture_format` | string | `"auto"` | Render restart | `auto`, `fp16` or `rgba8`. An HDR source always uses `fp16`. |
| `render_gpu` | string | `"auto"` | Render restart | Window mode only: `auto` (the capture card's GPU), `high_performance` (most video memory), or an adapter number from the GPU page. |
| `high_perf_gpu` | bool | `false` | Render restart | Set Windows' per-app graphics preference. Only with `render_gpu` = `high_performance`; read when the app starts. |

## Audio

| Key | Type | Default | Applies | Meaning |
|---|---|---|---|---|
| `audio_enabled` | bool | `false` | Apply audio settings | Forward audio to the capture card. |
| `audio_source` | string | `"process"` | Apply audio settings | `process` (one application) or `device` (the default output's whole mix). |
| `audio_process` | string | `""` | Apply audio settings | Process mode: executable name without `.exe`, or a process ID. |
| `audio_include_tree` | bool | `true` | Apply audio settings | Include the application's child processes. |
| `audio_output` | string | `""` | Apply audio settings | Playback device to send to: any part of its name, or its endpoint ID. Empty means the default device. |
| `audio_latency_ms` | int | `80` | Apply audio settings | Audio buffer, 20-500 ms. |
| `audio_bits` | int | `32` | Apply audio settings | `32` (float) or `16` (PCM). Process mode only; device mode uses the device's own format. |

## Example

A minimal config for mirroring a game window to a 1080p60 capture card, rendering on the
integrated graphics (adapter `1` here - the GPU page shows the numbers on your PC), with the
game's audio forwarded. The game and device names are placeholders - picking them in the
settings window writes the exact values your PC uses.

```json
{
  "capture_mode": "window",
  "window_exe": "MyGame.exe",
  "target_label": "MACROSILICON",
  "layout_mode": "fit",
  "cursor_block": true,
  "output_bit_depth": 8,
  "output_width": 1920,
  "output_height": 1080,
  "present_mode": "vsync60",
  "render_gpu": "1",
  "audio_enabled": true,
  "audio_source": "process",
  "audio_process": "MyGame",
  "audio_output": "MACROSILICON"
}
```
