# OBS Notifier Lite

A minimal fork of [OBS Notifier](https://github.com/DmitriySalnikov/OBSNotifier) that shows a desktop notification when OBS saves a **replay buffer clip** or takes a **screenshot**.

Unlike the original application, there is **no persistent background app and no `obs-websocket` connection**. A lightweight OBS Lua script listens for the two OBS frontend events and launches a small standalone Windows executable to display the notification. The executable exits by itself once the notification finishes animating.

The original OBS Notifier implementation, settings UI, modules, localization and images have been removed from this fork. Only the standalone Nvidia-style notifier and its OBS script remain.

## How it works

```
OBS frontend event
  ├─ Replay Buffer Saved  → title "Replay saved"
  └─ Screenshot Taken     → title "Screenshot saved"
          │
          ▼
  obs_notifier.lua (runs inside OBS, no background process)
          │  reads saved path, waits 200 ms, launches exe via CreateProcessW
          ▼
  OBSNotifier.Lite.exe
          │  shows the Nvidia-style banner, then exits (~200 ms after animation)
          ▼
  Screen (also visible in Moonlight/streaming and screen captures)
```

### Behavior

- **Look:** black panel with a green accent bar on the left, a thumbnail on the left, and a single line of text (`Replay saved` / `Screenshot saved`). Sized 380×120 at the top-right of the primary display, shown for about 3 seconds.
- **Thumbnails:** screenshots and images (including OBS HDR JPEG XR `.jxr`) are loaded directly. Videos (replay clips) use `ffmpeg` to extract a keyframe around 5 seconds before the end (`-sseof -5 -noaccurate_seek -skip_frame nokey`, snapping to the previous keyframe), then extract the last ~5 seconds at 10 fps/low quality and animate them in the thumbnail area; the toast is displayed only once the video preview is ready (or falls back to the static thumbnail if extraction fails). Fallbacks are the next keyframe, an early frame (`-ss 0.5`), the Windows shell thumbnail provider, and finally the bundled OBS icon. The thumbnail frame is sized to the media's aspect ratio (fitted within 112×88) so there are no letterbox bars.
- **Single instance, no daemon:** the first `OBSNotifier.Lite.exe` process shows the banner and listens on a per-session named pipe. A new trigger that arrives while a notification is visible spawns a second process that forwards its payload over the pipe and exits; the existing window restarts its animation with the new notification. When the animation finishes the window closes and the process exits. There is no process left running while idle.
- **Moonlight/streaming:** notifications are always drawn on the primary display and are **not** excluded from screen capture (`WDA_EXCLUDEFROMCAPTURE` is not used), so they appear in Moonlight streams as well as on the local desktop.

### OBS script details

- Events used: `OBS_FRONTEND_EVENT_REPLAY_BUFFER_SAVED` and `OBS_FRONTEND_EVENT_SCREENSHOT_TAKEN` (OBS Studio 29+ for the path getters).
- Saved paths come from `obs_frontend_get_last_replay()` / `obs_frontend_get_last_screenshot()` after a short 200 ms timer.
- The only script property is the path to `OBSNotifier.Lite.exe`; if left empty, the script looks for `OBSNotifier.Lite.exe` next to the script file.
- No `obs-websocket`, password, polling or network connection.

## Requirements

- Windows 10/11 with .NET Framework 4.7.2 (built into Windows)
- OBS Studio 29 or newer
- Optional: `ffmpeg.exe` on Windows `PATH` for video thumbnails (or set `OBS_NOTIFIER_FFMPEG` to the full path)

## Build

The only project is `OBSNotifier.Lite/Notifier/OBSNotifier.Lite.csproj` (WPF, .NET Framework 4.7.2, no NuGet packages). Output:

```
OBSNotifier.Lite/Notifier/bin/Release/OBSNotifier.Lite.exe
```

Requires MSBuild (Visual Studio 2022 or Build Tools) and the .NET Framework 4.7.2 targeting pack.

### From WSL or Windows with GNU make

The `Makefile` works from inside WSL: it finds Windows MSBuild via `vswhere`, converts paths with `wslpath`, and invokes MSBuild through Windows interop.

```sh
make                  # build OBSNotifier.Lite.exe (Release)
make CONFIG=Debug notifier
make clean
make dist             # stage exe + lua script into dist/OBSNotifier.Lite/
make install          # copy exe + lua script to C:\bin\playnite-obs
```

Override destinations/flags as needed:

```sh
make CONFIG=Debug notifier
make install INSTALL_DIR=/mnt/c/some/other/folder
```

If the .NET Framework 4.7.2 targeting pack is missing, either install it via the Visual Studio Installer (or the Developer Pack) or point `REF_ASSEMBLIES` at an extracted `Microsoft.NETFramework.ReferenceAssemblies.net472` package:

```sh
make notifier REF_ASSEMBLIES=/tmp/net472/build/.NETFramework/v4.7.2
```

### From Visual Studio

Open `OBSNotifier.sln`, choose `Release`, and build.

## Install

1. Build the exe (or run `make install` / `make dist`).
2. In OBS: **Tools → Scripts → +**, select `obs_notifier.lua`.
3. In the script properties, set **Notifier executable** to `OBSNotifier.Lite.exe`. If the exe is next to the script with the default name, leaving it empty also works.

## Manual test

```bat
OBSNotifier.Lite.exe --type ReplaySaved --title "Replay saved" --path "C:\Videos\Replay.mkv"
OBSNotifier.Lite.exe --type ScreenshotSaved --title "Screenshot saved" --path "C:\Pictures\Screenshot.png"
```

## Repository layout

```
Makefile                              build/install helpers (WSL-aware)
OBSNotifier.sln                       Visual Studio solution (Lite project only)
OBSNotifier.Lite/
  obs_notifier.lua                    OBS trigger script
  Notifier/
    Program.cs                        CLI parsing, single-instance mutex + named pipe
    NotificationPayload.cs            notification types, args and pipe serialization
    NvidiaNotificationWindow.xaml(.cs) Nvidia-style banner and animation
    NvidiaCustomAnimationConfig.cs    default colors/timings
    ThumbnailLoader.cs                image loader + ffmpeg + Windows shell fallback
    UtilsWinApi.cs                    topmost / no-activate helpers
    DeferredAction.cs                 delay helper for closing the window
    obs.png                           bundled fallback icon
```

## License

MIT — see `LICENSE`. Forked from [DmitriySalnikov/OBSNotifier](https://github.com/DmitriySalnikov/OBSNotifier).
