# Checkwing

A small, offline checklist for Windows. Keep one list, check off tasks and pin the window above your other apps.

**[Download Checkwing.exe](https://github.com/eolobinhooooooooooooooohhoooooo/Checkwing/releases/latest/download/Checkwing.exe)** · [Release notes](https://github.com/eolobinhooooooooooooooohhoooooo/Checkwing/releases/latest)

Open the downloaded file to start. Checkwing runs on Windows 10 or 11 with .NET Framework 4.8 or later. It needs no installer or account. The executable is unsigned, so Windows may show a SmartScreen warning.

![Checkwing showing five tasks, two completed](Preview.png)

Resize the window down to 320 × 360 to keep it beside another app. Short windows hide the date to make more room for tasks. On wide screens, the list stays centered. A fine grain, checkerboard pattern and soft black vignette sit behind the controls.

The silent background loop is stored as `Media\BackgroundLoop.mp4`. It is copied beside the executable during a build and plays at 50% opacity behind the noise, dither and vignette. Disabling animations pauses it without affecting task storage.

## Using Checkwing

- Press **Ctrl+N** to focus the input. Type a task and press **Enter**.
- Click a checkbox to complete or reopen a task. Use **All**, **Active** or **Completed** to filter the list.
- Click a title to edit it. Press **Enter** to save or **Esc** to cancel.
- Click **Undo** or press **Ctrl+Z** to restore the last deletion or batch of cleared tasks during the current session. While editing text, **Ctrl+Z** undoes typing first.
- Click the pin in the title bar to keep Checkwing on top.
- Click the sparkle beside the pin to turn animations on or off. Blue means on. Checkwing follows your Windows animation setting until you choose a preference.

## Local storage

Checkwing saves changes to `%LOCALAPPDATA%\Checkwing\tasks.json` as plain text. After the first update, `tasks.json.bak` holds the previous version. To restore it, close Checkwing, keep a copy of the current file and copy the backup to `tasks.json`.

## Build

On Windows with the .NET 10 SDK, run:

```powershell
dotnet build -c Release
```

The standalone executable is `bin\Release\net48\Checkwing.exe`. Keep `Media\BackgroundLoop.mp4` beside it for the animated background. For a single-file build, include that video as a resource in `Checkwing.csproj` and load it from the application resources.

## Design credits

Checkwing uses native WPF animations. Motion references from React Bits: [Animated List](https://reactbits.dev/components/animated-list), [Spring Check](https://reactbits.dev/micro/spring-check), [Rubber Segment](https://reactbits.dev/micro/rubber-segment) and [Count Up](https://reactbits.dev/text-animations/count-up).

[MIT license](LICENSE)
