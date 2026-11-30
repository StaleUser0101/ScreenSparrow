# Copy the licenses from the runtime packs actually listed in the published payload.
param(
    [Parameter(Mandatory = $true)][string]$Project,
    [Parameter(Mandatory = $true)][string]$Publish
)

$ErrorActionPreference = 'Stop'
$assetsPath = Join-Path (Split-Path -LiteralPath $Project) 'obj\project.assets.json'
$assets = Get-Content -LiteralPath $assetsPath -Raw | ConvertFrom-Json
$deps = Get-Content -LiteralPath (Join-Path $Publish 'ScreenSparrow.deps.json') -Raw | ConvertFrom-Json
$licenses = Join-Path $Publish 'licenses'
$null = New-Item -ItemType Directory -Path $licenses -Force

$runtimePacks = @{
    'Microsoft.NETCore.App.Runtime.win-x64' = @('LICENSE.TXT', 'THIRD-PARTY-NOTICES.TXT')
    'Microsoft.WindowsDesktop.App.Runtime.win-x64' = @('LICENSE')
}
foreach ($id in $runtimePacks.Keys) {
    $prefix = "runtimepack.$id/"
    $library = $deps.libraries.PSObject.Properties.Name | Where-Object { $_.StartsWith($prefix) }
    if (@($library).Count -ne 1 -or !$library) { throw "Expected one published runtime pack for $id." }
    $version = $library.Substring($prefix.Length)
    $relativePath = Join-Path $id.ToLowerInvariant() $version
    $packagePath = $assets.packageFolders.PSObject.Properties.Name | ForEach-Object {
        Join-Path $_ $relativePath
    } | Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
    if (!$packagePath) { throw "Restored runtime pack missing: $id $version." }

    $destination = Join-Path $licenses "$id-$version"
    $null = New-Item -ItemType Directory -Path $destination -Force
    foreach ($name in $runtimePacks[$id]) {
        Copy-Item -LiteralPath (Join-Path $packagePath $name) -Destination $destination
    }
}
