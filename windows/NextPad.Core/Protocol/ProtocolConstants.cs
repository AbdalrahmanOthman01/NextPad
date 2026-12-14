namespace NextPad.Core.Protocol;

public static class ProtocolConstants
{
    public static readonly byte[] Magic = [(byte)'N', (byte)'P', (byte)'A', (byte)'D'];
    public const byte Version = 1;
    public const int HeaderSize = 12;
    public const int MaxPayloadBytes = 16 * 1024 * 1024; // 16 MiB strict DoS guard
    public const int DefaultTcpPort = 47620;
    public const int DefaultUdpDiscoveryPort = 47621;
    public const string DiscoveryMagic = "NEXTPAD_DISCOVER_V1";
    public const string AppVersion = "1.7.2";
}

public enum MessageType : byte
{
    Hello = 0x01,
    HelloAck = 0x02,
    PairRequest = 0x03,
    PairResponse = 0x04,
    DisplayConfig = 0x05,
    VideoFrame = 0x06,
    PointerEvent = 0x07,
    StylusEvent = 0x08,
    KeyEvent = 0x09,
    ControlCommand = 0x0A,
    HeartbeatPing = 0x0B,
    HeartbeatPong = 0x0C,
    TelemetryReport = 0x0D,
    ErrorNotice = 0x0E
}

[Flags]
public enum FrameFlags : ushort
{
    None = 0,
    Authenticated = 1 << 0
}
