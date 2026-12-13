<#
.SYNOPSIS
    Builds both the standalone Windows EXE (dist/NextPad.exe) and Android APK (dist/NextPad.apk)
    and runs all automated unit tests.
#>
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$dist = Join-Path $root "dist"
New-Item -ItemType Directory -Force -Path $dist | Out-Null

Write-Host "=== 1. Running Windows Automated Tests ==="
dotnet test (Join-Path $root "windows\NextPad.sln") --configuration Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host "=== 2. Publishing Self-Contained Windows Host (NextPad.exe) ==="
$winPublish = Join-Path $root "windows\NextPad.Host\bin\Release\net10.0-windows\win-x64\publish"
dotnet publish (Join-Path $root "windows\NextPad.Host\NextPad.Host.csproj") `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Copy-Item (Join-Path $winPublish "NextPad.exe") (Join-Path $dist "NextPad.exe") -Force

Write-Host "=== 3. Running Android Unit Tests & Building NextPad.apk ==="
if (-not $env:JAVA_HOME -and (Test-Path "C:\Program Files\Java\jdk-17")) {
    $env:JAVA_HOME = "C:\Program Files\Java\jdk-17"
}
if (-not $env:ANDROID_HOME -and (Test-Path "$env:LOCALAPPDATA\Android\Sdk")) {
    $env:ANDROID_HOME = "$env:LOCALAPPDATA\Android\Sdk"
}

Push-Location (Join-Path $root "android")
try {
    & .\gradlew.bat testDebugUnitTest assembleRelease --no-daemon
    if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
} finally {
    Pop-Location
}

$apkSrc = Join-Path $root "android\app\build\outputs\apk\release\app-release.apk"
if (-not (Test-Path $apkSrc)) {
    $apkSrc = Join-Path $root "android\app\build\outputs\apk\debug\app-debug.apk"
}
Copy-Item $apkSrc (Join-Path $dist "NextPad.apk") -Force

Write-Host ""
Write-Host "=== BUILD COMPLETE ==="
Get-ChildItem $dist | Select-Object Name, @{N='SizeMB';E={[math]::Round($_.Length/1MB,2)}}, LastWriteTime
