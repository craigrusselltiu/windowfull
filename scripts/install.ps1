[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$hostName = 'io.github.craigrusselltiu.windowfull'
$extensionId = 'jiaciipfmjgneklofnfkfghhbdiogddn'
$installRoot = Join-Path $env:LOCALAPPDATA 'Programs\Windowfull'

$releaseLayout = Test-Path -LiteralPath (Join-Path $PSScriptRoot 'native\Windowfull.Native.exe')
if ($releaseLayout) {
    $contentRoot = $PSScriptRoot
}
else {
    $contentRoot = Split-Path $PSScriptRoot -Parent
}

$nativeSource = if ($releaseLayout) {
    Join-Path $contentRoot 'native\Windowfull.Native.exe'
} else {
    Join-Path $contentRoot 'artifacts\publish\win-x64\Windowfull.Native.exe'
}
$extensionSource = Join-Path $contentRoot 'extension'

if (-not (Test-Path -LiteralPath $nativeSource)) {
    throw "Windowfull.Native.exe was not found at '$nativeSource'. Run scripts\publish.ps1 first or use a GitHub release ZIP."
}

if (-not (Test-Path -LiteralPath (Join-Path $extensionSource 'manifest.json'))) {
    throw "The browser extension was not found at '$extensionSource'."
}

New-Item -ItemType Directory -Path $installRoot -Force | Out-Null
$installedNative = Join-Path $installRoot 'Windowfull.Native.exe'
$installedExtension = Join-Path $installRoot 'extension'
$hostManifestPath = Join-Path $installRoot 'native-host.json'

Copy-Item -LiteralPath $nativeSource -Destination $installedNative -Force
if (Test-Path -LiteralPath $installedExtension) {
    Remove-Item -LiteralPath $installedExtension -Recurse -Force
}
Copy-Item -LiteralPath $extensionSource -Destination $installedExtension -Recurse -Force

$hostManifest = [ordered]@{
    name = $hostName
    description = 'Windowfull native window companion'
    path = $installedNative
    type = 'stdio'
    allowed_origins = @("chrome-extension://$extensionId/")
} | ConvertTo-Json -Depth 4
[System.IO.File]::WriteAllText($hostManifestPath, $hostManifest, [System.Text.UTF8Encoding]::new($false))

$registryPath = "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$hostName"
New-Item -Path $registryPath -Force | Out-Null
Set-Item -Path $registryPath -Value $hostManifestPath

Write-Host ''
Write-Host 'Windowfull native companion installed.' -ForegroundColor Green
Write-Host '1. Open chrome://extensions in Chrome or brave://extensions in Brave'
Write-Host '2. Enable Developer mode'
Write-Host '3. Choose Load unpacked and select:'
Write-Host "   $installedExtension" -ForegroundColor Cyan
Write-Host '4. Use Ctrl+Shift+F from a normal Chrome or Brave tab'
Write-Host ''
Write-Host "Expected extension ID: $extensionId"
