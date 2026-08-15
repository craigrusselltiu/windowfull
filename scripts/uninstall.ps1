[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$hostName = 'io.github.craigrusselltiu.windowfull'
$installRoot = Join-Path $env:LOCALAPPDATA 'Programs\Windowfull'
$expectedParent = Join-Path $env:LOCALAPPDATA 'Programs'
$diagnosticRoot = Join-Path $env:LOCALAPPDATA 'Windowfull'
$registryPath = "HKCU:\Software\Google\Chrome\NativeMessagingHosts\$hostName"

if (Test-Path -LiteralPath $registryPath) {
    Remove-Item -LiteralPath $registryPath -Recurse -Force
}

if (Test-Path -LiteralPath $installRoot) {
    $resolvedInstall = (Resolve-Path -LiteralPath $installRoot).Path
    $resolvedParent = (Resolve-Path -LiteralPath $expectedParent).Path
    if ((Split-Path $resolvedInstall -Parent) -ne $resolvedParent -or (Split-Path $resolvedInstall -Leaf) -ne 'Windowfull') {
        throw "Refusing to remove unexpected path '$resolvedInstall'."
    }

    Remove-Item -LiteralPath $resolvedInstall -Recurse -Force
}

if (Test-Path -LiteralPath $diagnosticRoot) {
    $resolvedDiagnostics = (Resolve-Path -LiteralPath $diagnosticRoot).Path
    $resolvedLocalAppData = (Resolve-Path -LiteralPath $env:LOCALAPPDATA).Path
    if ((Split-Path $resolvedDiagnostics -Parent) -ne $resolvedLocalAppData -or (Split-Path $resolvedDiagnostics -Leaf) -ne 'Windowfull') {
        throw "Refusing to remove unexpected diagnostics path '$resolvedDiagnostics'."
    }

    Remove-Item -LiteralPath $resolvedDiagnostics -Recurse -Force
}

Write-Host 'Windowfull native files and diagnostics were removed.' -ForegroundColor Green
Write-Host 'Remove Windowfull from chrome://extensions or brave://extensions to finish uninstalling.'
