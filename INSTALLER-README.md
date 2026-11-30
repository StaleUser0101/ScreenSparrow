# Build the ScreenSparrow Windows installer

Use this guide to build the unsigned, per-user installer for ScreenSparrow v0.1.10.

## Build requirements

- Windows 11 x64 and the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
- [Inno Setup](https://jrsoftware.org/inno-setup/downloads) 7 or 6.3 or later in the 6.x series.
- NuGet access to restore ScreenRecorderLib 7.0.1 and the publish dependencies.

## Build the setup EXE

From the project root, double-click `Build-Installer.cmd` or run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Installer.ps1
```

If the script cannot locate the Inno Setup compiler, pass its full path:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Installer.ps1 -ISCCPath 'C:\Path\To\ISCC.exe'
```

The script reads the version from `ScreenSparrow/ScreenSparrow.csproj`, publishes a self-contained Windows x64 application, and compiles `dist\installer\ScreenSparrow-Setup-0.1.10.exe`.

## Installation and updates

Setup installs into `%LOCALAPPDATA%\Programs\ScreenSparrow` by default. It creates a Start menu shortcut and offers a desktop shortcut. The app includes the .NET runtime. Install the [Microsoft Visual C++ Redistributable (x64)](https://aka.ms/vs/17/release/vc_redist.x64.exe) separately.

Close ScreenSparrow before running an update. To uninstall, use **Settings → Apps → Installed apps**. Updates and uninstall preserve saved preferences and recordings.

The setup EXE is unsigned. Windows may display an unknown-publisher or SmartScreen warning. The installed `licenses` folder contains the [third-party notices](docs/Third-party-notices.md) and [ScreenRecorderLib MIT license](docs/LICENSE-ScreenRecorderLib.txt).
