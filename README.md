<p align="center">
  <img src="website/assets/nextpad-logo.png" alt="NEXTPAD Logo" width="112" height="112" />
</p>

# NEXTPAD

**USB-first, 100% Offline Interactive Display, Graphics Tablet, Whiteboard & Touchpad for Windows + Android.**

🌐 **Official Website:** https://abdalrahmanothman01.github.io/NextPad/  
📦 **Download Latest EXE & APK:** https://github.com/AbdalrahmanOthman01/NextPad/releases/latest

NEXTPAD turns your existing Android smartphone or tablet into a low-latency Windows accessory with no cloud accounts, no mandatory internet connection, first-class **Arabic (RTL)** & **English (LTR)** support, and unified **Light & Dark** themes.

---

## Key Capabilities (v1.0)

| Module | Features |
|--------|----------|
| **Connection & Security** | USB-first via automatic ADB reverse tunnel (`127.0.0.1:47620`), optional offline local Wi-Fi + UDP LAN discovery (`47621`), USB-Only mode (closes all LAN ports), 6-digit PIN + HMAC-SHA256 challenge-response pairing, persistent offline device tokens & auto-reconnect |
| **Display & Virtual Monitor** | Multi-monitor low-latency Screen Mirroring out of the box, configurable 60/90/120/144 Hz targets with honest measured FPS reporting, plus Windows UMDF 2.0 IddCx Virtual Display Driver module (`driver/NextPadIdd`) & driver status detection |
| **Stylus & Digital Ink** | Native Android `MotionEvent` stylus capture (pressure, tilt, orientation, hover, barrel button, eraser), palm rejection, customizable pressure gamma curve & smoothing, Windows Ink synthetic pen injection (`InjectSyntheticPointerInput`) with graceful fallback |
| **Touchpad & Keyboard** | Relative touchpad, tap-to-click, double-click, right-click, drag-lock, vertical/horizontal scroll, pinch-to-zoom, 3-finger & 4-finger Windows gestures, Unicode keyboard input (Arabic & English) |
| **Teaching & Whiteboard** | Multi-page digital whiteboard (pen, highlighter, eraser, line, arrow, rectangle, undo/redo), live desktop transparent annotation overlay, red laser pointer, freeze-screen, **PNG & PDF export** |
| **Control Deck** | Customizable macro/shortcut grid (`Ctrl+C`, `Win+Shift+S`, presentation slides, custom combos) with JSON profile export/import |
| **Localization & Themes** | Instant live switching (no restart) between **English (LTR)**, **العربية (RTL)**, Français, Español, and Deutsch + System / Light / Dark themes |
| **Telemetry & Diagnostics** | Live measured FPS, capture/encode/decode latency, transport RTT, dropped frames, Android battery/temperature, and diagnostic logs |

---

## Repository Layout

```text
NextPad/
├── windows/                 # .NET 10 WPF Windows Host (NextPad.exe) + Core + xUnit Tests
├── android/                 # Kotlin + Jetpack Compose Android Client (NextPad.apk) + JUnit Tests
├── driver/NextPadIdd/       # Windows UMDF 2.0 IddCx Virtual Display Driver source, INF & scripts
├── docs/                    # Architecture, Binary Wire Protocol v1, Driver Guide, Compatibility Matrix
├── scripts/build-all.ps1    # One-command build for NextPad.exe + NextPad.apk
└── .github/workflows/       # GitHub Actions CI for automated tests & EXE/APK artifact builds
```

---

## Quick Start (USB — Recommended)

1. **Windows:** Run `NextPad.exe` (built into `dist/NextPad.exe` or downloaded from GitHub Actions/Releases).
2. **Android:** Install `NextPad.apk` (`dist/NextPad.apk`) and enable **Developer Options -> USB Debugging**.
3. Connect your Android device to Windows with a **USB data cable** and accept the USB Debugging prompt.
4. Click **Scan USB / ADB** in NEXTPAD Windows Host (tunnels `127.0.0.1:47620` automatically).
5. Tap **Connect via USB (ADB)** on Android and enter the **6-digit Pairing PIN** once. Future reconnects are automatic and completely offline.

---

## Building From Source

### Prerequisites
- **Windows Host (`NextPad.exe`):** [.NET 10 SDK](https://dotnet.microsoft.com/) on Windows x64
- **Android Client (`NextPad.apk`):** JDK 17 + Android SDK (API 35)

### One-Command Build (Windows PowerShell)
```powershell
.\scripts\build-all.ps1
```
Outputs:
- `dist/NextPad.exe` — Self-contained single-file Windows 64-bit executable
- `dist/NextPad.apk` — Installable Android APK (Android 9+ / API 28–35)

---

## Documentation
- [System Architecture](docs/ARCHITECTURE.md)
- [Binary Wire Protocol v1](docs/PROTOCOL.md)
- [Windows Virtual Display Driver (IddCx) Guide](docs/DRIVER_GUIDE.md)
- [Hardware Compatibility Matrix](docs/COMPATIBILITY.md)

## License
MIT License — see [LICENSE](LICENSE).
