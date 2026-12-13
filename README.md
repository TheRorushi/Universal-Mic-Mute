# Universal Mic Mute Toggle

Super lightweight WPF (.NET 8) application that toggles mute on a selected microphone via any global hotkey or key combo.

## Features
- Select any microphone device from a dropdown
- Set hotkey by clicking "Set Hotkey" then pressing any single key or combination (Ctrl/Alt/Shift/Win + key)
- Apply button saves settings
- Runs in system tray (starts minimized)
- On-screen "disabled speaker" overlay that appears when the mic is muted
- Drag the overlay to reposition it (click "Edit Location", drag the icon, then Apply)
- Extremely light: only depends on NAudio

## Build Requirements
- .NET 8 SDK (Desktop)
- Windows

## Build & Run
```bash
cd MicMuteToggle
dotnet build -c Release
dotnet run -c Release
```

Or open the folder in Visual Studio / Rider and build.

## Publish (optional single-folder)
```bash
dotnet publish -c Release -r win-x64 --self-contained false
```

Settings are stored in `%AppData%\MicMuteToggle\settings.json`.

## Notes
- The overlay only appears while the selected microphone is muted.
- Hotkey is global and works even when the app is in the tray.
- Closing the main window hides it to the tray; use the tray icon to reopen or Exit.
- The on-screen icon is a simple vector muted-speaker. You can restyle it in `OverlayWindow.xaml` if desired.
