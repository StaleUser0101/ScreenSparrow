# ScreenSparrow

<img src="ScreenSparrow/Assets/ScreenSparrow-256.png" alt="ScreenSparrow application icon" width="112">

ScreenSparrow is a lightweight, easy-to-use screen recorder for Windows 11, independently developed by **StaleUser0101**. See the [changelog](CHANGELOG.md) for v0.1.10, the first public release.

## Features

- Record a monitor or an individual application window to an H.264 MP4. The default recording profile is 1080p at 30 FPS (Standard quality).
- Capture system playback audio, your microphone, both, or no audio.
- Start, stop, pause, or resume with keyboard shortcuts or the system tray. An optional countdown gives you time to prepare.
- Choose a recording folder, adjust audio levels, and switch between hardware and software encoding in Settings.

## Screenshots

### Main window

<img src="screenshots/main-window.png" alt="ScreenSparrow main window showing source and audio selectors, recording status, and the Start Recording button" width="534">

*Choose what to capture and start recording.*

### Settings

<img src="screenshots/settings.png" alt="ScreenSparrow Settings showing video quality, hardware encoding, and audio playback options" width="605">

*Adjust video quality, encoding, and audio options.*

### Hotkeys

<img src="screenshots/hotkeys.png" alt="ScreenSparrow Hotkeys window showing Ctrl + Alt + R for start or stop and Ctrl + Alt + P for pause or resume" width="491">

*Control recording with shortcuts while the app is hidden.*

## Requirements and installation

- Windows 11 on an x64 (Intel or AMD) PC.
- [Microsoft Visual C++ Redistributable (x64)](https://aka.ms/vs/17/release/vc_redist.x64.exe), required by ScreenRecorderLib and installed separately. Windows 11 N also needs the Media Feature Pack for Media Foundation. [ScreenRecorderLib requirements](https://www.nuget.org/packages/ScreenRecorderLib/7.0.1)
- The installer and portable ZIP include the .NET runtime. The .NET SDK is only needed to build from source.

**Installer.** Download `ScreenSparrow-Setup-0.1.10.exe` from the GitHub release assets when available, run it, then start ScreenSparrow from the Start menu. Setup installs for the current Windows user.

**Portable ZIP.** Download `ScreenSparrow-0.1.10-win-x64-portable.zip` from the release assets when available, extract the entire archive to a folder, then run `ScreenSparrow.exe` from that folder.

## Make a recording

1. Select a monitor or window and choose an audio mode. System audio follows the Windows default playback device unless you select a different playback device in Settings.
2. Select **Start Recording**. Use the app controls, tray menu, or shortcuts to pause, resume, or stop.
3. Select **Open Folder** to find your MP4. The default destination is `ScreenSparrow` inside your Windows Videos folder. You can change it in Settings.

| Shortcut | Action |
| --- | --- |
| `Ctrl + Alt + R` | Start or stop recording |
| `Ctrl + Alt + P` | Pause or resume recording |

## Encoding and known limitations

- **Encoding.** Hardware H.264 encoding is on by default for new v0.1.10 settings profiles. Existing saved encoding choices are preserved on upgrade. If hardware encoding fails on your PC, turn off **Hardware encoding** in Settings and retry. Switching to software encoding is manual.
- **System audio.** Capture can fail with some playback devices. Select another playback endpoint in Settings and make a short test recording.
- **Unsigned installer.** Windows may show an unknown-publisher or Microsoft Defender SmartScreen warning.

## Build from source

On Windows 11 x64, install the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) and make sure NuGet is reachable. Run these commands from the project root in PowerShell.

Build the Windows x64 app:

```powershell
dotnet build .\ScreenSparrow\ScreenSparrow.csproj -c Release -p:Platform=x64
```

Build the self-contained portable ZIP:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Release.ps1
```

The ZIP is written to `dist\ScreenSparrow-0.1.10-win-x64-portable.zip`. To build the setup EXE, install [Inno Setup](https://jrsoftware.org/inno-setup/downloads) and follow the [installer build guide](INSTALLER-README.md).

## Third-party notices

ScreenSparrow uses ScreenRecorderLib 7.0.1. The [third-party notices](docs/Third-party-notices.md) and [ScreenRecorderLib MIT license](docs/LICENSE-ScreenRecorderLib.txt) are included in the `licenses` folder in both distribution formats.

## License

ScreenSparrow is licensed under the [MIT License](LICENSE).
