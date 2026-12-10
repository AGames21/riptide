<p align="center">
  <img src="assets/riptide.png" width="96" alt="Riptide icon">
</p>

<h1 align="center">Riptide</h1>

<p align="center">A dark, no-console launcher and settings editor for <a href="https://github.com/larpcity/larp">LarpCity (Larp)</a> on Windows.</p>

![Riptide graphics page](docs/screenshot-graphics.png)

## What it does

- **Play without a terminal.** Starts the game through Larp's own `bin\launch.ps1` in the background: no console or Windows Terminal window, ever. Pick Series S or Series X and whether to play the intro.
- **Graphics without editing files.** The settings most people change (frame-rate cap, DLSS/FSR, frame generation, Reflex, sync interval, resolution, texture detail, stream budget, ...) in one page, with presets.
- **All 100+ settings, searchable.** Every option Larp reads from `settings.ini`, with its description, the allowed values and a search box.
- **Saves.** Back up your save in one click and restore any backup (your current save is backed up first).
- **Crash help.** Shows how the last session ended, reads the log for the usual causes (out of memory, device lost) and says what to do.
- **Memory check.** Shows how much commit memory (RAM + page file) is free before you play.
- **Tools.** NVIDIA shader-heap fix, logs zip, game folder picker, live game log viewer.

Riptide only edits two files in your Larp folder, and only the lines you change (comments and encoding are kept):

| File | What |
| ---- | ---- |
| `options.ini` | frame-rate cap and stream budget, read at each launch |
| `data\7952987A\settings.ini` | graphics settings, the same ones as Larp's in-game F10 menu |

Before the first save of each session it copies both files to `..\save-backups\settings-<time>\`.

**Riptide contains no game files and no Larp files.** You need your own Larp install and your own game.

## Install

1. Build it (below) or take `Riptide.exe` from a release.
2. Put `Riptide.exe` (and `riptide.png`) anywhere and run it.
3. The first time, it looks for Larp in `C:\Games\Larp\Larp` and next to itself; if it can't find it, it asks you to pick the Larp folder (the one with `bin\larp.exe`). The choice is kept in `riptide-config.txt` next to the exe.

## Build

No SDK needed: it uses the C# compiler that ships with Windows (.NET Framework 4.x).

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The result is `dist\Riptide.exe`. To redraw the icon: `powershell -ExecutionPolicy Bypass -File assets\make-icon.ps1 -OutIco assets\riptide.ico -OutPng assets\riptide.png`.

Test switches:

- `Riptide.exe --selftest report.txt` parses your real files, tests line edits and a full save on temporary copies, and writes a report. Nothing in your Larp folder changes.
- `Riptide.exe --snapshot <folder>` opens the window, saves a PNG of each page and closes.

## Layout

```
src/Riptide.cs        the whole app (WinForms, C# 5)
build.ps1             build script
assets/               icon, logo and the script that draws them
docs/                 screenshots
```

## License

MIT, see [LICENSE](LICENSE). Larp itself is a separate project under its own license (GPL-3.0-or-later).
