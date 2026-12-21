# OBS Notifier Lite

A minimal split of OBS Notifier:

- `obs_notifier.lua` — OBS script that listens for **Replay Buffer Saved** and **Screenshot Taken** events using OBS frontend events (no `obs-websocket`, no polling).
- `Notifier/` — small standalone `OBSNotifier.Lite.exe` that displays the default Nvidia-like notification and exits when the animation finishes. Nothing stays running in the background.

## Requirements

- Windows 10/11 (.NET Framework 4.7.2 is built in)
- OBS Studio 29 or newer

## Build

Build `OBSNotifier.sln` (or just `OBSNotifier.Lite/Notifier/OBSNotifier.Lite.csproj`) in Visual Studio / MSBuild. The output is a single executable:

```
OBSNotifier.Lite/Notifier/bin/Release/OBSNotifier.Lite.exe
```

With GNU make on Windows or WSL (Developer Command Prompt / Git Bash / WSL with Windows interop):

```
make            # build OBSNotifier.Lite.exe (Release)
make app        # restore NuGet packages and build the full solution
make dist       # stage exe + lua script into dist/OBSNotifier.Lite/
make install    # copy exe + lua script to C:/bin/playnite-obs
make clean
```

On WSL the Makefile auto-detects MSBuild on the Windows side via `vswhere` and converts paths with `wslpath`. Requires the .NET Framework 4.7.2 targeting pack on Windows.

## Install

1. Copy `OBSNotifier.Lite.exe` and `obs_notifier.lua` anywhere on your PC (the same folder is convenient).
2. In OBS: **Tools → Scripts → +**, select `obs_notifier.lua`.
3. In the script properties, select `OBSNotifier.Lite.exe` as the **Notifier executable**.
   If the exe sits next to the script with the default name, leaving the field empty also works.

## Behavior

- Notifications use the default Nvidia-like look: top-right of the primary screen, 3 second duration, quick-action buttons to open the saved file/folder, hidden from display capture.
- If another notification arrives while one is visible, the new one is forwarded to the already running notification process and restarts the animation in place. The process exits on its own once the animation finishes, so there is no daemon.

## Manual test

```
OBSNotifier.Lite.exe --type ReplaySaved --title "Replay Saved" --path "C:\Videos\Replay.mkv"
OBSNotifier.Lite.exe --type ScreenshotSaved --title "Screenshot saved" --path "C:\Pictures\Screenshot.png"
```
