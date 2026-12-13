# NEXTPAD Hardware & Compatibility Matrix

Per SRS NFR-006 and Section 13, NEXTPAD explicitly tracks verified vs. pending hardware combinations rather than making unverified claims.

## Target Platforms

| Component | Minimum Target | Recommended |
|-----------|---------------|-------------|
| Windows Host | Windows 10 22H2 (x64) | Windows 11 23H2/24H2 (x64) |
| Android Client | Android 9 (API 28) | Android 12–15 (API 31–35) with stylus digitizer |
| USB Transport | USB 2.0 Data Cable + ADB Debugging | USB 3.x USB-C Data Cable |
| Local Wireless | 5 GHz Offline LAN / Hotspot | Wi-Fi 6 (802.11ax) 5/6 GHz |

## Verified Build & Automated Test Matrix

| Environment | Artifact | Automated Tests | Status |
|-------------|----------|-----------------|--------|
| Windows x64 (.NET 10.0.402 SDK) | `dist/NextPad.exe` (self-contained win-x64) | `NextPad.Tests` (xUnit — 7 tests) | Verified locally |
| Android SDK 35 (JDK 17 / Gradle 8.10.2) | `dist/NextPad.apk` (API 28–35) | `testDebugUnitTest` (JUnit — 6 tests) | Verified locally |

## Physical Device Testing Matrix (To Be Populated on Target Hardware)

| Device Model | Android Version | Transport | Stylus Pressure/Tilt | Max Sustained FPS | Measured RTT | Notes |
|--------------|----------------|-----------|----------------------|-------------------|--------------|-------|
| Samsung Galaxy Tab S9 | Android 14 | USB-C (ADB) | Pending physical test | Pending | Pending | S-Pen hardware pressure/tilt supported via MotionEvent |
| Xiaomi Pad 6 | Android 14 | USB-C (ADB) | Pending physical test | Pending | Pending | Validate Xiaomi Smart Pen axis mapping |
| Google Pixel / Generic Android 9+ | Android 9–15 | USB / LAN Wi-Fi | Touch / Capacitive | Pending | Pending | Stylus features gracefully report unavailable when hardware lacks digitizer |

> **Honest Capability Reporting:** NEXTPAD measures live sustained FPS, capture/encode/decode latency, and RTT in real time rather than hardcoding refresh-rate claims.
