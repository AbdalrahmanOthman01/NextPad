# NEXTPAD Wire Protocol Specification (v1)

## 1. Overview

NEXTPAD uses a compact, versioned binary framing protocol (`NPAD`) over TCP (tunneled over USB via `adb reverse` on `127.0.0.1:47620` as the primary transport, or over local LAN Wi-Fi on port `47620` when wireless mode is enabled). Local LAN discovery uses optional UDP broadcast packets on port `47621`.

- **Byte Order:** Little-Endian for all multi-byte integers and IEEE-754 floats.
- **Max Frame Size:** `16,777,216` bytes (16 MiB). Frames exceeding this limit terminate the session with an error to prevent memory exhaustion.
- **Zero-Trust Input Gate:** `PointerEvent`, `StylusEvent`, `KeyEvent`, and `ControlCommand` messages MUST be rejected unless the session has completed `PairResponse(accepted=true)`.

## 2. Frame Header (12 Bytes)

| Offset | Size | Type | Field | Description |
|--------|------|------|-------|-------------|
| 0 | 4 | ASCII | `Magic` | `0x4E 0x50 0x41 0x44` (`"NPAD"`) |
| 4 | 1 | `uint8` | `Version` | Protocol version (`1`) |
| 5 | 1 | `uint8` | `Type` | Message type ID |
| 6 | 2 | `uint16` | `Flags` | Bitflags (`0x0001` = Authenticated) |
| 8 | 4 | `uint32` | `Length` | Payload length in bytes (`0..16777216`) |

## 3. Message Types

| Type ID | Name | Encoding | Direction | Description |
|---------|------|----------|-----------|-------------|
| `0x01` | `Hello` | UTF-8 JSON | Client -> Host | Client identity, platform, display metrics, stylus capabilities |
| `0x02` | `HelloAck` | UTF-8 JSON | Host -> Client | Host identity, pairing challenge, available monitors, virtual display state |
| `0x03` | `PairRequest` | UTF-8 JSON | Client -> Host | `HMAC-SHA256(challenge, pinOrToken)` authentication proof |
| `0x04` | `PairResponse` | UTF-8 JSON | Host -> Client | Authorization result and issued offline `deviceToken` |
| `0x05` | `DisplayConfig` | UTF-8 JSON | Bidirectional | Mode (`mirror`/`extended`), monitor index, resolution, target FPS, quality |
| `0x06` | `VideoFrame` | Binary | Host -> Client | Encoded display frame + capture timestamp + sequence number |
| `0x07` | `PointerEvent` | Binary (24 B) | Client -> Host | Touchpad relative/absolute pointer, buttons, scroll, pinch |
| `0x08` | `StylusEvent` | Binary (36 B) | Client -> Host | Pen/Eraser hover, down, move, up with pressure, tilt, orientation |
| `0x09` | `KeyEvent` | UTF-8 JSON | Client -> Host | Virtual keys, modifiers, shortcuts, Unicode/Arabic text injection |
| `0x0A` | `ControlCommand` | UTF-8 JSON | Bidirectional | Control Deck macros, whiteboard/overlay sync, laser pointer, freeze, clipboard |
| `0x0B` | `HeartbeatPing` | Binary (8 B) | Client -> Host | RTT / latency probe (`int64 clientTimestampUs`) |
| `0x0C` | `HeartbeatPong` | Binary (16 B) | Host -> Client | Echoed client timestamp + host timestamp (`int64`, `int64`) |
| `0x0D` | `TelemetryReport` | UTF-8 JSON | Bidirectional | Capture/encode/decode/render latency breakdown, FPS, dropped frames, battery |
| `0x0E` | `ErrorNotice` | UTF-8 JSON | Bidirectional | Structured error code, localized key, recoverability flag |

## 4. Binary Payload Layouts

### `0x06` VideoFrame
| Offset | Size | Type | Field |
|--------|------|------|-------|
| 0 | 8 | `int64` | `CaptureTimestampUs` |
| 8 | 4 | `uint32` | `SequenceNumber` |
| 12 | 2 | `uint16` | `Width` |
| 14 | 2 | `uint16` | `Height` |
| 16 | 1 | `uint8` | `Codec` (`1` = JPEG, `2` = H.264 Annex-B) |
| 17 | 1 | `uint8` | `Flags` (`1` = Keyframe) |
| 18 | N | `bytes` | Encoded frame payload |

### `0x07` PointerEvent (24 Bytes)
| Offset | Size | Type | Field |
|--------|------|------|-------|
| 0 | 1 | `uint8` | `Action` (`0`=RelMove, `1`=AbsMove, `2`=Down, `3`=Up, `4`=Scroll, `5`=HScroll, `6`=Pinch) |
| 1 | 1 | `uint8` | `Button` (`0`=None, `1`=Left, `2`=Right, `3`=Middle) |
| 2 | 2 | `uint16` | `Reserved` |
| 4 | 4 | `float32` | `NormX` (`0.0..1.0`) |
| 8 | 4 | `float32` | `NormY` (`0.0..1.0`) |
| 12 | 4 | `float32` | `DeltaX` |
| 16 | 4 | `float32` | `DeltaY` |
| 20 | 4 | `float32` | `ScrollDelta` |

### `0x08` StylusEvent (36 Bytes)
| Offset | Size | Type | Field |
|--------|------|------|-------|
| 0 | 1 | `uint8` | `Action` (`0`=Hover, `1`=Down, `2`=Move, `3`=Up, `4`=Cancel) |
| 1 | 1 | `uint8` | `ToolType` (`0`=Pen, `1`=Eraser) |
| 2 | 2 | `uint16` | `Buttons` (bit 0 = barrel primary, bit 1 = barrel secondary) |
| 4 | 4 | `float32` | `NormX` (`0.0..1.0`) |
| 8 | 4 | `float32` | `NormY` (`0.0..1.0`) |
| 12 | 4 | `float32` | `Pressure` (`0.0..1.0`) |
| 16 | 4 | `float32` | `TiltX` (`-90..+90` degrees) |
| 20 | 4 | `float32` | `TiltY` (`-90..+90` degrees) |
| 24 | 4 | `float32` | `Orientation` (`0..360` degrees) |
| 28 | 4 | `uint32` | `ContactId` |
| 32 | 4 | `uint32` | `Flags` (bit 0 = pressure supported, bit 1 = tilt supported, bit 2 = hover supported) |

## 5. Offline Pairing & Session Authentication

1. Host generates a random 32-byte `challenge` (hex) per TCP connection and sends it in `HelloAck`.
2. **First-time pairing:** User enters the 6-digit PIN shown on Windows Host into the Android client. Android computes `proof = HMAC-SHA256(key=UTF8(pin), data=challenge)` and sends `PairRequest(mode="pin", proof=hex)`.
3. Host verifies `proof` using constant-time byte comparison (`CryptographicOperations.FixedTimeEquals`), generates a 32-byte random `deviceToken`, stores `{deviceId, deviceName, tokenHash, pairedAt}` locally, and returns `deviceToken` in `PairResponse`.
4. **Reconnection:** Android sends `PairRequest(mode="token", proof=HMAC-SHA256(key=UTF8(deviceToken), data=challenge))`. Cable disconnections recover automatically without re-entering the PIN.
