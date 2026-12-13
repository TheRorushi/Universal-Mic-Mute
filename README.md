# Universal Mic Mute (UMM)

Lightweight WPF (.NET 8) app that toggles mute on a selected microphone with a global hotkey. Runs in the system tray with an on-screen muted indicator.

## Features
- Pick any microphone from a dropdown
- Set a global hotkey (any key or Ctrl/Alt/Shift/Win combo)
- System tray (starts minimized)
- Movable/resizable mute overlay
- Dark mode, launch at startup, registry settings, uninstall button
- Single dependency: NAudio

## Requirements
- Windows
- [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (Desktop) to build

## Build (release EXE)

Double-click **`build.bat`**, or from a terminal in this folder:

```bat
build.bat
```

That runs a self-contained single-file publish and copies the result to:

```
Umm\UniversalMicMute.exe
```

Run that EXE — no extra install needed.

## Dev build (optional)

```bat
dotnet build -c Release
dotnet run -c Release
```

Or open `UniversalMicMute.sln` in Visual Studio / Rider.

## Settings
Stored in the registry under `HKCU\SOFTWARE\UniversalMicMute` (not a config file).

## Notes
- Overlay shows only while the selected mic is muted.
- Hotkey works while the app is in the tray.
- Closing the window hides to tray; use the tray icon to reopen or Exit.
