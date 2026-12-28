# Checkwing

A small, offline checklist for Windows. Keep one list, check off tasks and pin the window above your other apps.

**[Download Checkwing.exe](https://github.com/eolobinhooooooooooooooohhoooooo/Checkwing/releases/latest/download/Checkwing.exe)** · [Release notes](https://github.com/eolobinhooooooooooooooohhoooooo/Checkwing/releases/latest)

Open the downloaded file to start. Checkwing runs on Windows 10 or 11 with .NET Framework 4.8 or later. It needs no installer or account. The executable is unsigned, so Windows may show a SmartScreen warning.

Resize the window down to 320 × 360 to keep it beside another app. Short windows hide the date to make more room for tasks. The checklist fills the available width, with larger text and controls on big screens.

The silent background loop fills the window with a centered crop. It uses 20% opacity and a 90% blue tint (`#1D9BF0`) with no black overlay. Fine grain, checkerboard dither and a soft vignette sit above it. Playback pauses when you minimize the window and resumes when you restore it.

## Using Checkwing

- Press **F11** to enter full screen. Press **F11** again or **Esc** to return to the previous window size.
- Press **Ctrl+N** to focus the input. Type a task and press **Enter**.
- Click a checkbox to complete or reopen a task. Use **All**, **Active** or **Completed** to filter the list.
- Click a title to edit it. Press **Enter** to save or **Esc** to cancel.
- Click **Undo** or press **Ctrl+Z** to restore the last deletion or batch of cleared tasks during the current session. While editing text, **Ctrl+Z** undoes typing first.
- Click the pin in the title bar to keep Checkwing on top.
- Click the sparkle beside the pin to toggle interface animations. Blue means on. Checkwing follows your Windows animation setting until you choose a preference. The video continues playing either way.

## Local storage

Checkwing saves changes to `%LOCALAPPDATA%\Checkwing\tasks.json` as plain text. After the first update, `tasks.json.bak` holds the previous version. To restore it, close Checkwing, keep a copy of the current file and copy the backup to `tasks.json`.

## Build

On Windows with the .NET 10 SDK and the Windows SDK (including `fxc.exe`), run:

```powershell
dotnet build -c Release
```

The standalone executable is `bin\Release\net48\Checkwing.exe`. It uses `Media\BackgroundLoop.mp4` next to the executable when available. Otherwise it extracts the embedded video to `%LOCALAPPDATA%\Checkwing\Media` for playback.

## Design credits

Checkwing uses native WPF animations. Motion references from React Bits: [Animated List](https://reactbits.dev/components/animated-list), [Spring Check](https://reactbits.dev/micro/spring-check), [Rubber Segment](https://reactbits.dev/micro/rubber-segment) and [Count Up](https://reactbits.dev/text-animations/count-up).

[MIT license](LICENSE)
