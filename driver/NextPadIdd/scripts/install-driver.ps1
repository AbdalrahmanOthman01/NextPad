#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Installs a compiled & signed NEXTPAD IddCx Virtual Display Driver package (NextPadIdd.inf).
#>
param(
    [string]$InfPath = (Join-Path $PSScriptRoot "..\NextPadIdd.inf")
)

$ErrorActionPreference = "Stop"

if (-not (Test-Path $InfPath)) {
    Write-Error "INF file not found at: $InfPath"
    exit 1
}

$dllPath = Join-Path (Split-Path $InfPath -Parent) "NextPadIdd.dll"
if (-not (Test-Path $dllPath)) {
    Write-Warning "NextPadIdd.dll has not been compiled with Windows Driver Kit (WDK) yet."
    Write-Host "See docs/DRIVER_GUIDE.md for compiling with Visual Studio + WDK or using a signed IddCx package."
    exit 2
}

Write-Host "Adding NextPadIdd driver package to Windows Driver Store..."
pnputil.exe /add-driver $InfPath /install
if ($LASTEXITCODE -ne 0) {
    Write-Error "pnputil failed with exit code $LASTEXITCODE. Ensure the driver is EV-signed or Test Signing Mode is enabled."
    exit $LASTEXITCODE
}

Write-Host "NEXTPAD Virtual Display Driver installed successfully. Re-check status in NEXTPAD Display tab."
