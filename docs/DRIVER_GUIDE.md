# NEXTPAD Windows Virtual Display Driver Guide (IddCx)

## Overview

NEXTPAD provides two display modes on Windows 10 22H2 and Windows 11 (64-bit):

1. **Screen Mirroring (Zero Driver Required):** Captures any existing physical or virtual display immediately with no elevated privileges or driver installation.
2. **Extended Virtual Display (Windows Indirect Display Driver / IddCx UMDF 2.0):** Registers a native virtual monitor in Windows Settings > System > Display so you can drag windows onto your Android tablet as a genuine second monitor.

## Architecture & Security

- `driver/NextPadIdd/` implements Microsoft's **User-Mode Driver Framework (UMDF 2.0)** + **IddCx 1.4+** model.
- No custom kernel-mode `.sys` driver is required; Windows uses its signed `WUDFRd.sys` reflector and `IndirectKmd`.
- The Windows Host application (`NextPad.exe`) runs as a standard user and honestly detects whether an IddCx driver is installed (`pnputil /enum-drivers`).

## Building `NextPadIdd.dll` (Requires Windows Driver Kit)

1. Install **Visual Studio 2022/2026** with **Desktop development with C++**.
2. Install the matching **Windows SDK** and **Windows Driver Kit (WDK)** for Windows 11/10.
3. Create or open a UMDF 2.0 Indirect Display Driver project targeting `x64`, include `driver/NextPadIdd/Driver.h`, `Driver.cpp`, and `NextPadIdd.inf`.
4. Build in `Release | x64` to generate `NextPadIdd.dll` and `NextPadIdd.cat`.
5. Sign the driver package:
   - **Production distribution:** Sign with an EV Code Signing Certificate and submit through the Microsoft Hardware Dev Center (WHQL attestation signing).
   - **Local development / testing:** Enable Test Signing Mode (`bcdedit /set testsigning on` + reboot) and sign with a local test certificate.

## Installing & Uninstalling

Run PowerShell **as Administrator**:

```powershell
# Install
.\driver\NextPadIdd\scripts\install-driver.ps1

# Uninstall safely
.\driver\NextPadIdd\scripts\uninstall-driver.ps1
```

## Recovery

If the virtual display enters an unexpected state:
1. Run `uninstall-driver.ps1` as Administrator.
2. Press `Win + Ctrl + Shift + B` to reset the Windows graphics driver stack safely.
3. NEXTPAD automatically falls back to your primary physical monitor without crashing.
