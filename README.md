# Rawr

A **lightweight, native** clip recorder and editor for Windows (English / Spanish). It records in the background with the OBS engine, saves the last few seconds with a hotkey, and lets you trim the clip and adjust each audio track, without a whole web browser underneath.

## Home

- Loading screen with a greeting ("Welcome back, Alex!") that shows what is being loaded; on first launch it asks for your name.
- Sidebar: **Home**, **My clips**, **Favorites**, **Scene**, Settings, About, and the recorder status at the bottom (with pause).
- Home: quick actions (save now, open clip, folder), recent clips and a **summary**: clips, disk usage, favorites, daily **streak** and storage.
- **Streak**: counts the days you open Rawr or save a clip. Every week you earn a **nap** (up to 2) that keeps the streak alive if you miss a day.
- **Light and dark themes**, and a **pink, purple, green or sky blue** accent color, applied live.
- **Icon** (a star) in the accent color, or **by recorder status**, in the taskbar and the tray: green ready, red saving a clip or recording a timelapse, amber starting, grey paused and orange on error. Settings explains what each color means.

## On-screen notices

A small card in the top-left corner that never steals focus and, by default, **stays out of clips and screenshots** (Settings can make it visible in captures): "Recording!", "Game detected!" (with the game's icon), "Screen in sight!", "Got that in 4K!" and, if you keep recording for more than 3 s after the hotkey, "On it!" → "Recording 10 more seconds" with a countdown. It isn't visible over games in *exclusive* fullscreen (it is in borderless windowed mode, the default for most current games).

## Recorder (system tray)

- **Replay buffer** with the OBS engine (libobs), encoded on the GPU (NVENC / AMF / Quick Sync; CPU only if nothing else works).
- **Auto game focus**: detects the game you are playing (a window covering the whole monitor, or an executable inside a Steam, Epic, Riot, GOG, Xbox, EA, Ubisoft or itch library) and records **only its window** with OBS game capture. When it closes, or if this is turned off, the whole screen is recorded.
- **Reliable clips with demanding games**:
  - Rawr raises its GPU priority (which OBS only gets as administrator) and its CPU priority, so a game with uncapped fps can't starve the capture or the encoder.
  - A game that blocks OBS's hook (Roblox) is recorded through its window, but when it is fullscreen and in front it is recorded from its screen, which receives every frame.
  - The "out of focus" picture is sampled every 2 s instead of copying every frame back from the GPU.
  - Saving waits as long as the encoder keeps making progress, even on a busy PC; only an encoder that has completely stopped counts as stuck and restarts the recorder.
- **Global hotkey** (`F8` by default) to save the last *N* seconds, optionally **keeping recording** for a few more seconds after pressing it.
- **Long recordings** (optional, Settings → Recorder): hold a hotkey (the clip hotkey by default) for a set number of seconds to record with no time limit, and hold it again to finish. A short tap still saves a clip. The recording shares the replay buffer's encoders, so it adds no extra encoding load.
- Clips are named after the game and the minute they were saved, like `rawr-Roblox-202612020236.mp4` (`Desktop` when the screen is recorded, `Timelapse` for timelapses).
- Clip tracks: **Mix**, **Desktop** (or **Game** with "game audio only"), **Mic** and **Discord** (per-application capture). The editor turns off, by default, tracks that would duplicate sound.
- **Sounds** when Rawr starts, when the hotkey is pressed and when the clip is saved (built-in or custom, each can be turned off), and a notification you can click to edit the clip.
- Two sound packs, the built-in chimes and **Dev's pick**, and any of their sounds can be used for any moment (clip, clip saved, startup), or none, or a custom file.
- **Settings**: resolution, fps, quality, encoder, audio devices and volumes, folder, **storage limit** (deletes the oldest clips), start with Windows, language.
- Single instance: opening a clip with Rawr while it is already in the tray opens it in the existing editor.

## Updates and error reports

- **Updates** from GitHub releases: a minute after Rawr starts and every 6 hours (can be turned off in Settings, or use "Check now"). When a new version is out, **Update to X** appears in the top right along with a tray notification: Rawr downloads it, closes, applies it and starts again. If the bundled engine didn't change, only a ~1 MB package with Rawr's own files is downloaded; otherwise the installer runs silently. Answering "No" skips that version.
- **Anonymous error reports** (can be turned off in Settings): when something fails, Rawr records what failed and where (error type, call stack with source file names, Rawr, Windows and .NET versions, the graphics card and the latest warnings from the log). Before saving it, the user name, PC name, paths inside the user's folder, e-mail addresses and clip/image names are removed. Every report is kept in `%LOCALAPPDATA%\Kiisum!\Rawr\reports` (*See the reports* in Settings), so you can check exactly what is sent.
- Reports go to a Sentry-compatible service (sentry.io or a self-hosted GlitchTip) when `RawrErrorReportDsn` in `Directory.Build.props` holds a DSN; when it is empty, they are only kept on the PC. The same error in one session produces a single report, with at most 10 per session.

## Timelapses

- Their own hotkey (`F9` by default, also in the tray menu) starts and stops a timelapse of the screen. Made for drawing sessions.
- Only one frame every few seconds is recorded (x264 on the CPU, nearly free, without touching the GPU encoder) into a "hybrid" MP4 that survives an unexpected shutdown.
- When it ends, it is sped up without re-encoding (scaled timestamps, ~30 fps): at **30×** an hour becomes 2 minutes (10× to 240×, in Settings). It can then be sped up further or trimmed in the editor.

## Scene (layers over the recording)

- **Scene** page in the sidebar: layers drawn over everything that is recorded (clips and timelapses), like the sources of an OBS scene. It starts empty.
- **Image** (PNG, JPG, animated GIF…; copied into Rawr's folder), **Text** and **Browser** (a web page: Discord StreamKit's *Voice Widget* to show who is in the call, a stream chat, alerts…, with a transparent background).
- On a **live preview** of what is being recorded: drag to move (snaps to the center and the edges; `Alt` disables snapping), corners to resize (`Shift`: free), the circle to rotate (`Shift`: 15° steps), arrow keys to nudge by 1 px.
- Per layer: position, size, rotation, opacity, flip, center, *Fill the screen* (frames), show/hide, lock, order, duplicate. Undo/redo (`Ctrl+Z`/`Ctrl+Y`).
- **Rich text**: color, bold, italic and underline **per segment** (select part of the text and change its style), font, size, alignment, outline, shadow and background box. Rawr draws it with WPF into a transparent PNG at the canvas's real size.
- Changes reach the recording instantly, without restarting it. Layers are saved in `%APPDATA%\Kiisum!\Rawr\scene.json` and can all be turned off at once (*Show in recordings*).
- While the page is open, Rawr's window is excluded from capture so the preview doesn't show itself over and over.

## Gallery

- All clips in the folder as cards with a thumbnail, duration, date ("5 min ago") and size. It also opens with a double click on the tray icon.
- Search by name, sort by newest / oldest / largest, total size against the storage limit.
- Click to edit, or click the name to rename the clip; on hover, *Show in folder* and *Move to Recycle Bin*.
- **Import from other programs** (Settings → Import clips from other programs): reads Medal's library (titles, games, capture dates and favorites) or any folder of videos (subfolders become the game). The clips can be moved into Rawr's folder, renamed after their title or game and date, optionally deleting the old program's thumbnails and empty folders; or they can stay where they are and show up in Rawr next to its own clips.
- Refreshes by itself when a clip is saved or the folder changes. Thumbnails are generated once and kept in `%LOCALAPPDATA%\Kiisum!\Rawr\thumbs`.
- **Virtualized**: only visible rows exist, thumbnails are created when a card scrolls into view and at most 120 stay in memory. With 300 clips: ~105 MB when opened and ~140 MB after scrolling through all of them (previously 182 MB and 233 MB, growing with every clip).

## Editor

- **Trim** with draggable start and end markers, a time ruler and frame-by-frame stepping.
- **Parts**: *Split* (`S`) at the playhead, *Remove part* (`Del`) to leave it out (the preview skips it), double-click a split to merge it, undo/redo.
- **Speed** per part (0.25× to 32×) or for the whole clip: the preview follows it, and the export trims, retimes (`setpts`/`atempo`) and joins the parts.
- **Timeline zoom** (`Ctrl` + wheel around the mouse, `+`/`-`, *Fit*): the ruler, waveforms and playhead share the same time→pixel conversion in exact seconds, so zooming never rounds times; while zoomed in, the wheel scrolls and the view follows the playhead.
- **Separate audio tracks**: enable/disable and 0–200 % volume per track, each with its own waveform.
- **What you hear is what you export**: the preview (mpv) uses exactly the same mixing filter as the export (FFmpeg).
- **Export**
  - *Save copy*: creates `clip (edited).mp4` next to the original.
  - *Overwrite*: replaces the original (which goes to the Recycle Bin by default) and keeps its creation date.
  - Audio as **one mixed track** (what Discord and the web play) or **mix + separate tracks**.
  - **Precise** cut (re-encodes, frame-accurate) or **fast** cut (copies the video losslessly, snapped to the keyframe). With removed parts or speed changes it is always precise.
- **GPU encoding only when it actually works**: NVENC / AMF / Quick Sync are tested with a time limit (some drivers hang instead of failing), the result is remembered and, if the GPU fails midway, the export retries on the CPU.

## Keyboard shortcuts

| Key | Action |
| --- | --- |
| `Space` / `K` | Play / pause (inside the trim, looping) |
| `←` `→` / `J` `L` | Back / forward 5 s (`Shift`: 1 s) |
| `,` `.` | Previous / next frame |
| `I` / `O` | Set start / end at the current position |
| `S` | Split at the playhead |
| `Del` | Remove / restore the part under the playhead |
| `Ctrl+Z` / `Ctrl+Y` | Undo / redo |
| `Ctrl` + wheel, `+` / `-` | Timeline zoom (`Ctrl+0`: show everything) |
| `Home` / `End` | Go to the start / end of the trim |
| `Ctrl+O` | Open clip |
| `Ctrl+S` | Save copy |
| Double-click a volume | Back to 100 % |

You can also drag a video onto the window or open it with `Rawr.exe "path\to\clip.mp4"`.

## Installation

Download `Rawr-Setup-<version>.exe` from the [releases](https://github.com/PanConKisu/Rawr/releases) page and run it. It is a small installer that downloads the rest of Rawr while installing: the .NET runtime, the OBS Studio 33.0.3 engine, Chromium for web layers, FFmpeg and libmpv, plus the Microsoft Visual C++ runtime if Windows doesn't have it. To install without an internet connection, use `Rawr-Offline-Setup-<version>.exe`, which already contains everything. Rawr is installed into `C:\Program Files\Kiisum!\Rawr`.

Requires Windows 10 (2004) or Windows 11, x64.

## Building

```powershell
dotnet build Rawr.slnx -c Release
dotnet test
```

Building needs the .NET 10 SDK. To run the recorder and the preview locally, place `libmpv-2.dll` in `lib\` and the OBS runtime (libobs and its modules) in `lib\obs-runtime\`; the build copies them next to the executable. FFmpeg is looked up next to `Rawr.exe`, in its `ffmpeg\` folder or on the `PATH`. The [release workflow](.github/workflows/release.yml) shows exactly which files are used.

## Releases

Releases are built by GitHub Actions. Push a tag, or run the *Release* workflow from the Actions tab with a version number:

```powershell
git tag -a v0.9.0 -m "What changed"
git push origin v0.9.0
```

The workflow downloads the dependencies, runs the tests and publishes `Rawr-Setup-<version>.exe` (online installer), `Rawr-Offline-Setup-<version>.exe`, the component packages the online installer downloads, and `Rawr-<version>-update.zip` with `rawr-release.json` for the in-app updater. The online installer is installed silently on the runner and checked before the release is marked as the latest.

## How it's built

| Part | Uses |
| --- | --- |
| UI | C# / .NET 10 + WPF (native, rendered with DirectX, no Chromium) |
| Preview | libmpv embedded in a child window: GPU decoding and live track mixing with `lavfi-complex` |
| Analysis and export | `ffprobe` / `ffmpeg` |
| Reusable logic | `Rawr.Core` (no UI, with tests in `tests/`) |

Settings live in `%APPDATA%\Kiisum!\Rawr\settings.json` and the log in `%LOCALAPPDATA%\Kiisum!\Rawr\logs\rawr.log`; older `%APPDATA%\Rawr` and `%LOCALAPPDATA%\Rawr` folders are moved there on first launch. Rawr used to be called MeowClipper: on first launch it moves its data folders (and `Videos\MeowClipper` to `Videos\Rawr`, or keeps pointing at it if it can't be moved).

## Tip: separate tracks in OBS

1. *Settings → Output →* **Advanced** mode → *Recording* tab → check tracks 1, 2, 3…
2. Audio mixer → ⚙ → *Advanced Audio Properties* → put each source on its own track (game, mic, Discord…).
3. Enable the *Replay Buffer* and give it a hotkey.

## Roadmap

- [x] **Phase 1 — Editor**: trimming, per-track volume and mute, overwrite or new copy.
- [x] **Phase 2 — Recorder**: the OBS engine (libobs, through [ObsKit.NET](https://github.com/Segergren/ObsKit.NET)) as a library.
  - [x] Replay buffer: screen + desktop audio + mic, GPU encoder, a keyframe every second, Mix / Desktop / Mic tracks (`src/Rawr.Recorder`).
  - [x] App integration: system tray, global hotkey, seconds before/after, sounds, storage limit, settings window, English / Spanish.
  - [x] Game mode (game capture), game-only audio, Discord on its own track.
  - [x] Clip gallery.

## License

[GPL-2.0](LICENSE), like libobs and ObsKit.NET, which the recorder uses.

The "w-where are all the c-codecs??" error animation (`src/Rawr/Assets/mauzymice.gif`) is by **Mauzymice**.
