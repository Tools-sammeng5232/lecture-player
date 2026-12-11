<div align="center">

# Lecture Player

**Two videos. One window. Perfectly in sync.**

Watch a screen recording and its speaker camera side by side — the way the lecture actually happened —
with one set of controls, no re-encoding, and no second player window to babysit.

![Platform](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-0e1013?style=flat-square)
![Download](https://img.shields.io/badge/download-39%20KB-4c8dff?style=flat-square)
![Engine](https://img.shields.io/badge/engine-libVLC%203-ff8800?style=flat-square)
![License](https://img.shields.io/badge/license-MIT-3fb950?style=flat-square)

![Three layouts](docs/layouts.svg)

</div>

---

## The problem

Recorded lectures often arrive as two files: what was on the screen, and what the camera saw.

Every player will happily open one at a time — which gives you two windows, two timelines, two
volume sliders, and a fresh re-sync every time you pause. Merging them into a single file fixes
that, but costs ~30 minutes of encoding per hour of lecture, doubles the storage, and freezes the
layout forever.

Lecture Player takes the third path: **play both files at once, in one window, on one timeline.**

## Features

- **Three layouts, one keypress** — side by side, a floating camera window, or a separate window
  you can throw on a second screen.
- **One clock** — play, pause, seek, step and 0.25×–3× speed apply to both videos at once.
- **Drift guard** — positions are smoothed before anything is corrected, so the player re-aligns a
  handful of times per lecture instead of a handful of times per minute.
- **Frame nudge** — if one particular recording is a hair off, `[` / `]` shifts the camera track by
  20 ms, and the offset survives every seek.
- **One-key screenshot** — saves the current slide as a PNG next to the video, ready to paste into
  your notes.
- **Timestamp bookmarks** — one keypress, one line in a plain text file you can grep later.
- **Mini mode** — shrink to an always-on-top corner window and keep working.
- **Global hotkeys** — pause or skip while another app has focus.

## Requirements

| | |
|---|---|
| OS | Windows 10 or 11 — uses the built-in .NET Framework 4.x, nothing to install |
| Runtime | **32-bit VLC 3.x** (the standard `vlc-3.0.x-win32.exe` installer) |
| Footprint | one 39 KB executable, no installer, no background service |

The player looks for VLC in this order: a `vlc` folder next to the executable → the two standard
Program Files locations → the registry. So if you already have 64-bit VLC installed, drop a
32-bit copy next to the exe in a folder named `vlc` and it will be used instead.

## Quick start

1. Install VLC 3.x (32-bit).
2. Download `LecturePlayer.exe` — from the repo or the Releases page.
3. Run it and drag **both** files into the window. Names are matched automatically:
   anything containing `screen` goes on the left, `speaker` / `cam` on the right.
4. Press `1`, `2` or `3` until the layout feels right.

Command line works too:

```powershell
LecturePlayer.exe "lecture_screen.mp4" "lecture_speaker.mp4"
```

## Keyboard

| Key | Action |
| --- | --- |
| `Space` | play / pause |
| `←` `→` | −5 s / +5 s (`Shift` for 30 s) |
| `J` `L` | −10 s / +10 s |
| `+` `-` `0` | speed ±0.05, reset to 1× |
| `[` `]` | nudge the camera track ∓20 ms |
| `1` `2` `3` | side by side · picture in picture · separate windows |
| `F` `Esc` | fullscreen and back |
| `T` `M` | always on top · mini mode |
| `S` `B` | screenshot · bookmark |
| `N` `O` | mute · open files |
| `Ctrl+Alt+Space` | global play / pause |
| `Ctrl+Alt+←` `Ctrl+Alt+→` | global skip −10 s / +10 s |

## How the sync works

Two files cut from the same recording share a timeline, so the player starts them together, seeks
them together, and every 250 ms compares their reported positions.

Each position is quantised to roughly 250 ms, which means the raw difference bounces around by
±250 ms on its own. Feeding that straight into a seek loop makes playback worse, not better — so
the difference is smoothed with an exponential average, and a correction only happens when the
smoothed value passes 350 ms, with a 4-second cool-down. In practice that is a few corrections per
lecture rather than a seek storm.

One gotcha worth knowing if you hack on this: media players inside a single libVLC instance
**share one audio output**, so per-player `set_mute` / `set_volume` silences everything. The camera
track is muted at the media level with `:no-audio` instead, which keeps the screen track audible.

## Build

No SDK required — Windows ships with a C# compiler.

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

| File | Responsibility |
| --- | --- |
| `LecturePlayer.cs` | window, layouts, transport, shortcuts, bookmarks, screenshots |
| `VlcCore.cs` | libVLC P/Invoke bindings and the "decode into a WriteableBitmap" renderer |
| `build.ps1` | one-step build against the .NET Framework assemblies |

## Limitations

- 32-bit build, to match the most widely installed VLC.
- 2–4 s before the first frame while two large files open.
- Video is decoded at up to 1600×900 (camera pane 512×288) and scaled by WPF — plenty for slides,
  and much cheaper than full resolution.
- Audio comes from the screen track only; both files normally carry the same track.
- Tested on Windows 10 with VLC 3.0.24.

## License

MIT — see [LICENSE](LICENSE).

---

**中文说明** → [README.zh-CN.md](README.zh-CN.md)
