# Run from PowerShell on an x64 Windows 11 developer/test PC with .NET 10 SDK installed.
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $root 'ScreenSparrow\ScreenSparrow.csproj'
$dist = Join-Path $root 'dist'

[xml]$proj = Get-Content -LiteralPath $project -Raw
$version = [string]$proj.Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid project version: $version" }

$zipName = "ScreenSparrow-$version-win-x64-portable.zip"
$zip = Join-Path $dist $zipName

if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
    throw '.NET 10 SDK is not installed. Install the free .NET 10 SDK from https://dotnet.microsoft.com/download/dotnet/10.0'
}

# Isolate each build from previous portable builds and from the installer publish folder.
$null = New-Item -ItemType Directory -Path $dist -Force
$dist = (Resolve-Path -LiteralPath $dist).ProviderPath
$staging = Join-Path $dist ('portable-' + [guid]::NewGuid().ToString('N'))
$null = New-Item -ItemType Directory -Path $staging
try {
    $publish = Join-Path $staging 'publish'
    & dotnet restore $project --runtime win-x64 -p:Platform=x64
    if ($LASTEXITCODE -ne 0) { throw 'NuGet restore failed.' }
    & dotnet publish $project --configuration Release --runtime win-x64 --self-contained true -p:Platform=x64 -p:PublishSingleFile=false -p:DebugType=None -p:DebugSymbols=false --output $publish
    if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
    if (-not (Test-Path -LiteralPath (Join-Path $publish 'ScreenSparrow.exe') -PathType Leaf)) {
        throw 'ScreenSparrow.exe was not created.'
    }

    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $publish
    # Dependencies may supply their own debug symbols with embedded build paths.
    Get-ChildItem -LiteralPath $publish -Filter '*.pdb' -Recurse -File | ForEach-Object {
        Remove-Item -LiteralPath $_.FullName
    }
    & (Join-Path $PSScriptRoot 'Copy-RuntimeNotices.ps1') -Project $project -Publish $publish
    $licenses = Join-Path $publish 'licenses'
    $null = New-Item -ItemType Directory -Path $licenses -Force
    foreach ($notice in 'Third-party-notices.md', 'LICENSE-ScreenRecorderLib.txt') {
        Copy-Item -LiteralPath (Join-Path $root "docs\$notice") -Destination $licenses
    }

    $stagedZip = Join-Path $staging $zipName
    Compress-Archive -Path (Join-Path $publish '*') -DestinationPath $stagedZip -CompressionLevel Optimal
    Move-Item -LiteralPath $stagedZip -Destination $zip -Force
}
finally {
    $resolvedStaging = (Resolve-Path -LiteralPath $staging).ProviderPath
    if ((Split-Path -LiteralPath $resolvedStaging) -ne $dist) {
        throw "Portable staging directory is outside the release output directory: $resolvedStaging"
    }
    Remove-Item -LiteralPath $resolvedStaging -Recurse -Force
}

Write-Host "Portable package: $zip"
Write-Warning 'Verify this package on Windows 11 x64 with the required Visual C++ x64 Redistributable before distribution.'
