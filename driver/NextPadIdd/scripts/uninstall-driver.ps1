#Requires -RunAsAdministrator
<#
.SYNOPSIS
    Safely removes the NEXTPAD Indirect Display Driver from the Windows Driver Store.
#>
$ErrorActionPreference = "Stop"

Write-Host "Searching Windows Driver Store for NextPadIdd..."
$output = pnputil.exe /enum-drivers
$lines = $output -split "`r?`n"
$currentOem = $null
$removed = $false

foreach ($line in $lines) {
    if ($line -match "Published Name\s*:\s*(oem\d+\.inf)") {
        $currentOem = $Matches[1]
    }
    elseif ($line -match "Original Name\s*:\s*nextpadidd\.inf" -and $currentOem) {
        Write-Host "Removing $currentOem (nextpadidd.inf)..."
        pnputil.exe /delete-driver $currentOem /uninstall /force
        $removed = $true
        $currentOem = $null
    }
}

if (-not $removed) {
    Write-Host "NextPadIdd is not currently installed in the Windows Driver Store."
} else {
    Write-Host "NextPadIdd uninstalled cleanly."
}
