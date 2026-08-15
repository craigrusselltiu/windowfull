[CmdletBinding()]
param(
    [string]$Version = '0.1.1'
)

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$publishRoot = Join-Path $repoRoot 'artifacts\publish\win-x64'
$packageParent = Join-Path $repoRoot 'artifacts\package'
$packageRoot = Join-Path $packageParent "Windowfull-$Version"
$archivePath = Join-Path $packageParent "Windowfull-$Version-win-x64.zip"

if (-not (Test-Path -LiteralPath (Join-Path $publishRoot 'Windowfull.Native.exe'))) {
    throw 'Published native binary not found. Run scripts\publish.ps1 first.'
}

if (Test-Path -LiteralPath $packageRoot) {
    Remove-Item -LiteralPath $packageRoot -Recurse -Force
}
if (Test-Path -LiteralPath $archivePath) {
    Remove-Item -LiteralPath $archivePath -Force
}

New-Item -ItemType Directory -Path (Join-Path $packageRoot 'native') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $publishRoot 'Windowfull.Native.exe') -Destination (Join-Path $packageRoot 'native')
Copy-Item -LiteralPath (Join-Path $repoRoot 'extension') -Destination $packageRoot -Recurse
$packagedExtension = Join-Path $packageRoot 'extension'
Remove-Item -LiteralPath (Join-Path $packagedExtension 'e2e.html') -Force
Remove-Item -LiteralPath (Join-Path $packagedExtension 'e2e.js') -Force
Remove-Item -LiteralPath (Join-Path $packagedExtension 'tests') -Recurse -Force
Copy-Item -LiteralPath (Join-Path $repoRoot 'scripts\install.ps1') -Destination $packageRoot
Copy-Item -LiteralPath (Join-Path $repoRoot 'scripts\uninstall.ps1') -Destination $packageRoot
Copy-Item -LiteralPath (Join-Path $repoRoot 'README.md') -Destination $packageRoot
Copy-Item -LiteralPath (Join-Path $repoRoot 'LICENSE') -Destination $packageRoot

Compress-Archive -LiteralPath $packageRoot -DestinationPath $archivePath -CompressionLevel Optimal
Write-Host "Packaged Windowfull at $archivePath" -ForegroundColor Green
