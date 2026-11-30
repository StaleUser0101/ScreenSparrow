; ScreenSparrow Windows 11 x64 installer
; Build with scripts\Build-Installer.ps1 (publishes the self-contained application first)
; Build-Version.iss is refreshed by scripts\Build-Installer.ps1.
#include "Build-Version.iss"
#define MyAppName "ScreenSparrow"
#define MyAppExe "ScreenSparrow.exe"

[Setup]
AppId={{C79E690B-1D24-467B-BE87-270B9473A318}
AppName={#MyAppName}
AppVersion={#MyAppVersion}
AppVerName={#MyAppName} {#MyAppVersion}
AppPublisher=StaleUser0101
AppComments=A lightweight, easy-to-use screen recorder for Windows 11.
DefaultDirName={localappdata}\Programs\ScreenSparrow
DefaultGroupName=ScreenSparrow
DisableProgramGroupPage=yes
UsePreviousAppDir=yes
PrivilegesRequired=lowest
ArchitecturesAllowed=x64os
MinVersion=10.0.22000
OutputDir=..\dist\installer
OutputBaseFilename=ScreenSparrow-Setup-{#MyAppVersion}
SetupIconFile=..\ScreenSparrow\Assets\ScreenSparrow.ico
UninstallDisplayIcon={app}\{#MyAppExe}
WizardStyle=modern
Compression=lzma2
SolidCompression=yes
CloseApplications=yes
RestartApplications=no
Uninstallable=yes
VersionInfoVersion={#MyAppVersion}.0
VersionInfoDescription=ScreenSparrow Setup
VersionInfoCompany=StaleUser0101

[Tasks]
Name: "desktopicon"; Description: "{cm:CreateDesktopIcon}"; GroupDescription: "{cm:AdditionalIcons}"

[Files]
; Publish folder contains .NET 10 and ScreenRecorderLib native dependencies.
; Do not manually pick just the EXE or DLL: all published files are required.
Source: "..\dist\publish-win-x64\*"; DestDir: "{app}"; Flags: ignoreversion recursesubdirs createallsubdirs
Source: "..\LICENSE"; DestDir: "{app}"; Flags: ignoreversion
Source: "..\docs\Third-party-notices.md"; DestDir: "{app}\licenses"; Flags: ignoreversion
Source: "..\docs\LICENSE-ScreenRecorderLib.txt"; DestDir: "{app}\licenses"; Flags: ignoreversion

[Icons]
Name: "{autoprograms}\ScreenSparrow"; Filename: "{app}\{#MyAppExe}"; WorkingDir: "{app}"
Name: "{autodesktop}\ScreenSparrow"; Filename: "{app}\{#MyAppExe}"; WorkingDir: "{app}"; Tasks: desktopicon

[Run]
Filename: "{app}\{#MyAppExe}"; Description: "{cm:LaunchProgram,{#MyAppName}}"; Flags: nowait postinstall skipifsilent

; Personal settings stored in %LOCALAPPDATA%\ScreenSparrow and recordings in
; the user's Windows Videos\ScreenSparrow folder are deliberately NOT deleted
; by uninstall or upgrade. Do not add [UninstallDelete] rules for those paths.
