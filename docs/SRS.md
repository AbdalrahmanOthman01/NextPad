# Software Requirements Specification (SRS) — NEXTPAD v1.0

- **Project:** NEXTPAD
- **Version:** 1.0
- **Platforms:** Windows Desktop (64-bit) + Android (9+ / API 28+)
- **Category:** USB-connected Interactive Display, Graphics Tablet, Whiteboard & Touchpad

## Core Product Principles
1. USB-first, not cloud-first.
2. Offline-first, not account-first.
3. Low latency over unnecessary visual effects.
4. Native platform integration over fragile workarounds.
5. Accurate input over artificial smoothing.
6. Honest capability reporting over marketing claims.
7. Accessibility and localization (English LTR + Arabic RTL) from day one.
8. Consistent Light/Dark UI/UX across Windows and Android.
9. Modular architecture with automated tests.
10. Reliability before feature quantity.

## Implemented v1.0 Requirement Traceability

| SRS ID | Requirement Area | Implementation Location |
|--------|------------------|-------------------------|
| FR-001 | USB & Local Wi-Fi Connection, Pairing, Recovery | `TransportServerService.cs`, `AdbBridgeService.cs`, `NextPadClient.kt`, `PairingAuthenticator.cs` |
| FR-002 | Screen Mirroring & Virtual Display Management | `ScreenCaptureService.cs`, `VirtualDisplayService.cs`, `driver/NextPadIdd/` |
| FR-003 | High Refresh Rate, Pacing & Honest Telemetry | `TelemetryTracker.cs`, `ScreenCaptureService.cs`, `NextPadClient.kt` |
| FR-004 | Stylus, Pressure, Tilt, Hover, Palm Rejection, Windows Ink | `InputInjectionService.cs`, `CoordinateMapper.cs`, `InputProcessor.kt`, `DisplayScreen` |
| FR-005 | Touchpad, Mouse & Multi-Touch Gestures | `InputInjectionService.cs`, `TouchpadScreen` |
| FR-006 | Teaching, Whiteboard, Overlay, Laser, PNG/PDF Export | `AnnotationOverlayWindow.xaml.cs`, `WhiteboardScreen`, `WhiteboardExporter.kt` |
| FR-007 | Custom Control Panels & JSON Profiles | `AppSettings.cs`, `MainWindow.xaml.cs`, `ControlDeckScreen` |
| FR-008 | Unicode Keyboard Integration (Arabic & English) | `InputInjectionService.cs` (`KEYEVENTF_UNICODE`), `DisplayScreen` |
| FR-009 | 100% Offline Operation | Local `JsonStore<T>`, `SharedPreferences`, zero cloud dependencies |
| FR-010 | Device Management | Trusted devices registry, capabilities, battery/temp reporting |
| FR-012 | Multilingual (EN/AR/FR/ES/DE) + Instant RTL/LTR | `LocalizationCatalog.cs`, `StringsCatalog.kt`, `FlowDirection`, `LocalLayoutDirection` |
| FR-013–019 | Unified Design System, Light/Dark Themes, Onboarding | `LightTheme.xaml`, `DarkTheme.xaml`, `NextPadTheme.kt`, Onboarding dialogs |
| NFR-004 | Security (HMAC-SHA256 Pairing, Bounds Checks, USB-Only) | `PairingAuthenticator.cs`, `ProtocolFrame.cs`, `ProtocolCodec.kt` |
