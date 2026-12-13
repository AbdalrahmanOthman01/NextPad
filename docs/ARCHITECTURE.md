# NEXTPAD System Architecture

## 1. High-Level Architecture

```mermaid
flowchart LR
    subgraph Android["Android Client (NextPad.apk)"]
        AUI["Compose UI (RTL/LTR, Light/Dark)"]
        AIN["Touch / Stylus / Gesture Engine"]
        ADEC["Frame Decoder & Renderer"]
        ADRAW["Whiteboard & Annotation + PNG/PDF Export"]
        ADECK["Control Deck"]
        ATRAN["Transport Client (USB ADB / Local Wi-Fi)"]
    end

    subgraph Transport["Offline Local Transport"]
        USB["USB Tunnel (adb reverse tcp:47620)"]
        WIFI["Optional Local Wi-Fi (TCP 47620 + UDP 47621)"]
    end

    subgraph Windows["Windows Host (NextPad.exe)"]
        WTRAN["Transport Server + HMAC Pairing Auth"]
        WCAP["Screen Capture & Adaptive Encoder"]
        WINP["Input Engine (SendInput + Windows Ink Pointer Injection)"]
        WVDM["Virtual Display Manager (DisplayConfig + IddCx Status)"]
        WOVL["Desktop Annotation Overlay & Laser"]
        WUI["WPF UI (RTL/LTR, Light/Dark, Diagnostics)"]
        WIDD["NextPadIdd (UMDF 2.0 IddCx Virtual Display Driver)"]
    end

    ATRAN <--> USB
    ATRAN <--> WIFI
    USB <--> WTRAN
    WIFI <--> WTRAN
    WCAP --> WTRAN
    WTRAN --> WINP
    WTRAN --> WOVL
    WVDM --> WIDD
    WUI --> WCAP
    WUI --> WVDM
    AUI --> AIN
    AUI --> ADRAW
    AUI --> ADECK
    ATRAN --> ADEC
```

## 2. Technology Choices & Trade-Offs

| Layer | Technology | Why Selected | Trade-Offs |
|-------|------------|--------------|------------|
| Windows Host | C# / .NET 10 WPF (Self-Contained Single-File EXE) | Native Win32/DirectX/Windows Ink interop, built-in `FlowDirection` RTL support, dynamic resource themes, zero runtime prerequisites | Windows-only (matches v1.0 scope) |
| Android Client | Kotlin + Jetpack Compose (minSdk 28, targetSdk 35) | First-class stylus `MotionEvent` (pressure, tilt, hover, eraser), native RTL/LTR, Material 3 themes, clean Coroutines networking | Requires Android 9+ (matches NFR-006) |
| Primary USB Transport | ADB Reverse TCP Loopback (`127.0.0.1:47620`) | Works across virtually all Android OEMs without custom Windows kernel USB drivers or AOA OEM quirks; sustains high USB throughput | Requires USB Debugging enabled once on Android |
| Secondary Transport | Local Wi-Fi TCP + UDP Discovery | Zero-cable convenience on offline LANs; can be disabled in USB-only mode | Higher jitter than USB |
| Virtual Display | Windows IddCx UMDF 2.0 Driver (`driver/NextPadIdd`) + DisplayConfig integration | Official Microsoft user-mode driver model; isolates display logic from kernel | Production Windows requires EV code signing or Test Signing Mode; app honestly reports driver state and falls back cleanly to multi-monitor mirroring |

## 3. Security Model

- **Offline-first:** Zero cloud accounts, zero telemetry servers, zero external network calls.
- **Explicit Authorization:** Every new device requires 6-digit PIN confirmation via HMAC-SHA256 challenge-response.
- **Least Privilege:** Host app runs as standard user; driver install/uninstall is isolated to explicit administrator PowerShell scripts.
- **Strict Input Validation:** All incoming frames are bounds-checked (`<= 16 MiB`), coordinates clamped to `[0.0, 1.0]`, and input injection blocked until authenticated.
- **Transport Isolation:** USB-only mode binds exclusively to `127.0.0.1` so no LAN port is opened.

## 4. Latency Pipeline Breakdown

NEXTPAD measures and reports pipeline stages independently in the Performance & Diagnostics view:
1. **Capture Latency** (Windows monitor frame grab)
2. **Encode Latency** (Adaptive quality frame encoding)
3. **Transport RTT / One-Way Estimate** (Measured via `HeartbeatPing` / `HeartbeatPong`)
4. **Decode & Render Latency** (Android bitmap/surface decode and draw time)
5. **Input Round-Trip** (Touch/stylus event arrival to OS injection)
