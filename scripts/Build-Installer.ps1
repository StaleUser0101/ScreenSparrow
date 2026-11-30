# ScreenSparrow self-contained Windows x64 installer build
# Run via Build-Installer.cmd or directly from PowerShell.
param(
    [string]$ISCCPath
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $root 'ScreenSparrow\ScreenSparrow.csproj'
$iss = Join-Path $root 'installer\ScreenSparrow.iss'
$publish = Join-Path $root 'dist\publish-win-x64'
$installerFolder = Join-Path $root 'dist\installer'

function Find-InnoCompiler {
    param([string]$Override)
    if ($Override) {
        if (-not (Test-Path -LiteralPath $Override -PathType Leaf)) {
            throw "Inno Setup compiler not found: $Override"
        }
        return (Resolve-Path -LiteralPath $Override).Path
    }
    $onPath = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($onPath) { return $onPath.Source }

    $possible = @()
    foreach ($rootDir in @($env:ProgramFiles, ${env:ProgramFiles(x86)}, $env:LOCALAPPDATA)) {
        if ([string]::IsNullOrWhiteSpace($rootDir)) { continue }
        foreach ($suffix in @('Inno Setup 7\ISCC.exe', 'Inno Setup 6\ISCC.exe',
                              'Programs\Inno Setup 7\ISCC.exe', 'Programs\Inno Setup 6\ISCC.exe')) {
            $possible += Join-Path $rootDir $suffix
        }
    }
    foreach ($candidate in $possible) {
        if (Test-Path -LiteralPath $candidate -PathType Leaf) { return $candidate }
    }
    throw @'
Inno Setup compiler (ISCC.exe) was not found.
Install Inno Setup 7: winget install --id JRSoftware.InnoSetup.7 -e -s winget -i
or use the existing Inno Setup 6 compiler with -ISCCPath 'C:\path\to\ISCC.exe'.
'@
}

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw 'Install the .NET 10 SDK on the computer building the installer.'
}
$sdks = @(& dotnet --list-sdks)
if ($LASTEXITCODE -ne 0 -or -not @($sdks | Where-Object { $_ -match '^10\.' }).Count) {
    throw '.NET 10 SDK was not detected. Install the .NET 10 SDK and retry.'
}
$compiler = Find-InnoCompiler -Override $ISCCPath
Write-Host "Inno Setup compiler: $compiler"

[xml]$proj = Get-Content -LiteralPath $project -Raw
$version = [string]$proj.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid project version: $version" }
Write-Host "Publishing ScreenSparrow version $version for Windows x64..."
# Generate the Inno Setup preprocessor version string from the actual project metadata.
# This avoids quoting issues on ISCC command line and keeps upgrade versions consistent.
$versionInclude = Join-Path $root 'installer\Build-Version.iss'
Set-Content -LiteralPath $versionInclude -Value ('#define MyAppVersion "' + $version + '"') -Encoding Ascii

# Publish to a clean folder: don't accidentally package obsolete DLLs from past versions.
if (Test-Path -LiteralPath $publish) { Remove-Item -LiteralPath $publish -Recurse -Force }
New-Item -ItemType Directory -Path $publish -Force | Out-Null
New-Item -ItemType Directory -Path $installerFolder -Force | Out-Null

& dotnet publish $project --configuration Release --runtime win-x64 --self-contained true `
    -p:Platform=x64 -p:PublishSingleFile=false -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false `
    --output $publish
if ($LASTEXITCODE -ne 0) { throw 'dotnet publish failed. No installer was generated.' }
$exe = Join-Path $publish 'ScreenSparrow.exe'
if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw 'Published ScreenSparrow.exe is missing.' }
if (-not (Get-ChildItem -Path $publish -Filter '*.dll' -Recurse -File)) {
    throw 'The publish folder contains no DLL files; dependencies may be missing.'
}

# Dependencies may supply their own debug symbols with embedded build paths.
Get-ChildItem -LiteralPath $publish -Filter '*.pdb' -Recurse -File | ForEach-Object {
    Remove-Item -LiteralPath $_.FullName
}
& (Join-Path $PSScriptRoot 'Copy-RuntimeNotices.ps1') -Project $project -Publish $publish

Write-Host 'Compiling the installer...'
& $compiler $iss
if ($LASTEXITCODE -ne 0) { throw "Inno Setup failed (exit code $LASTEXITCODE)." }
$output = Join-Path $installerFolder "ScreenSparrow-Setup-$version.exe"
if (-not (Test-Path -LiteralPath $output -PathType Leaf)) {
    throw "Inno Setup exited successfully but the installer is not at the expected path: $output"
}
$size = [math]::Round((Get-Item -LiteralPath $output).Length / 1MB, 1)
Write-Host ''
Write-Host 'BUILD SUCCEEDED' -ForegroundColor Green
Write-Host "Installer: $output ($size MB)"
Write-Host 'Test this installer on Windows 11 x64 before distribution.'
Write-Warning 'The installer is unsigned; Windows SmartScreen may show an Unknown publisher warning.'
Write-Warning 'ScreenRecorderLib also requires the Microsoft Visual C++ x64 Redistributable on the target PC.'
