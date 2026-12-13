using System.Buffers.Binary;

namespace NextPad.Core.Protocol;

public sealed record DeviceCapabilitiesDto(
    int MaxRefreshRate,
    bool SupportsStylus,
    bool SupportsPressure,
    bool SupportsTilt,
    bool SupportsHover,
    int ScreenWidth,
    int ScreenHeight,
    string Transport
);

public sealed record HelloMessage(
    string DeviceId,
    string DeviceName,
    string Platform,
    string AppVersion,
    DeviceCapabilitiesDto Capabilities
);

public sealed record MonitorInfoDto(
    int Index,
    string Name,
    int Left,
    int Top,
    int Width,
    int Height,
    int RefreshRateHz,
    bool IsPrimary,
    bool IsVirtual
);

public sealed record HelloAckMessage(
    string HostName,
    string HostVersion,
    bool RequiresPairing,
    string PairingChallengeHex,
    string SessionId,
    List<MonitorInfoDto> Monitors,
    string VirtualDisplayStatus
);

public sealed record PairRequestMessage(
    string DeviceId,
    string DeviceName,
    string Mode, // "pin" or "token"
    string ProofHex
);

public sealed record PairResponseMessage(
    bool Accepted,
    string? DeviceToken,
    string? ErrorReason
);

public sealed record DisplayConfigMessage(
    string Mode, // "mirror" or "extended"
    int MonitorIndex,
    int TargetWidth,
    int TargetHeight,
    int TargetFps,
    int Quality, // 30..95
    string Codec, // "jpeg" or "h264"
    int OrientationDegrees // 0, 90, 180, 270
);

public sealed record KeyEventMessage(
    string Action, // "down", "up", "press", "text", "shortcut"
    int VirtualKey,
    string[] Modifiers,
    string? Text
);

public sealed record ControlCommandMessage(
    string Command,
    Dictionary<string, string>? Payload
);

public sealed record TelemetryReportMessage(
    double CaptureMs,
    double EncodeMs,
    double DecodeMs,
    double TransportRttMs,
    double CurrentFps,
    int DroppedFrames,
    double BitrateKbps,
    int? BatteryPercent,
    double? TemperatureC
);

public sealed record ErrorNoticeMessage(
    string Code,
    string Message,
    bool Recoverable
);

public enum VideoCodec : byte
{
    Jpeg = 1,
    H264 = 2
}

public sealed record VideoFramePacket(
    long CaptureTimestampUs,
    uint SequenceNumber,
    ushort Width,
    ushort Height,
    VideoCodec Codec,
    byte Flags,
    byte[] EncodedData
)
{
    public const int HeaderSize = 18;

    public byte[] ToBytes()
    {
        var buffer = new byte[HeaderSize + EncodedData.Length];
        BinaryPrimitives.WriteInt64LittleEndian(buffer.AsSpan(0, 8), CaptureTimestampUs);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(8, 4), SequenceNumber);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(12, 2), Width);
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(14, 2), Height);
        buffer[16] = (byte)Codec;
        buffer[17] = Flags;
        Buffer.BlockCopy(EncodedData, 0, buffer, HeaderSize, EncodedData.Length);
        return buffer;
    }

    public static VideoFramePacket Parse(ReadOnlySpan<byte> span)
    {
        if (span.Length < HeaderSize)
            throw new InvalidDataException("VideoFrame payload too short.");

        var ts = BinaryPrimitives.ReadInt64LittleEndian(span[..8]);
        var seq = BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(8, 4));
        var width = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(12, 2));
        var height = BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(14, 2));
        var codec = (VideoCodec)span[16];
        var flags = span[17];
        var data = span[HeaderSize..].ToArray();
        return new VideoFramePacket(ts, seq, width, height, codec, flags, data);
    }
}

public enum PointerAction : byte
{
    RelativeMove = 0,
    AbsoluteMove = 1,
    ButtonDown = 2,
    ButtonUp = 3,
    VerticalScroll = 4,
    HorizontalScroll = 5,
    PinchZoom = 6
}

public enum PointerButton : byte
{
    None = 0,
    Left = 1,
    Right = 2,
    Middle = 3
}

public readonly record struct PointerEventPacket(
    PointerAction Action,
    PointerButton Button,
    float NormX,
    float NormY,
    float DeltaX,
    float DeltaY,
    float ScrollDelta
)
{
    public const int Size = 24;

    public byte[] ToBytes()
    {
        var buf = new byte[Size];
        buf[0] = (byte)Action;
        buf[1] = (byte)Button;
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(4, 4), NormX);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(8, 4), NormY);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(12, 4), DeltaX);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(16, 4), DeltaY);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(20, 4), ScrollDelta);
        return buf;
    }

    public static PointerEventPacket Parse(ReadOnlySpan<byte> span)
    {
        if (span.Length < Size)
            throw new InvalidDataException("PointerEvent payload too short.");

        return new PointerEventPacket(
            (PointerAction)span[0],
            (PointerButton)span[1],
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(4, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(8, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(12, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(16, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(20, 4))
        );
    }
}

public enum StylusAction : byte
{
    Hover = 0,
    Down = 1,
    Move = 2,
    Up = 3,
    Cancel = 4
}

public enum StylusToolType : byte
{
    Pen = 0,
    Eraser = 1
}

[Flags]
public enum StylusCapabilityFlags : uint
{
    None = 0,
    PressureSupported = 1 << 0,
    TiltSupported = 1 << 1,
    HoverSupported = 1 << 2
}

public readonly record struct StylusEventPacket(
    StylusAction Action,
    StylusToolType ToolType,
    ushort Buttons,
    float NormX,
    float NormY,
    float Pressure,
    float TiltX,
    float TiltY,
    float Orientation,
    uint ContactId,
    StylusCapabilityFlags CapabilityFlags
)
{
    public const int Size = 36;

    public byte[] ToBytes()
    {
        var buf = new byte[Size];
        buf[0] = (byte)Action;
        buf[1] = (byte)ToolType;
        BinaryPrimitives.WriteUInt16LittleEndian(buf.AsSpan(2, 2), Buttons);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(4, 4), NormX);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(8, 4), NormY);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(12, 4), Pressure);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(16, 4), TiltX);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(20, 4), TiltY);
        BinaryPrimitives.WriteSingleLittleEndian(buf.AsSpan(24, 4), Orientation);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(28, 4), ContactId);
        BinaryPrimitives.WriteUInt32LittleEndian(buf.AsSpan(32, 4), (uint)CapabilityFlags);
        return buf;
    }

    public static StylusEventPacket Parse(ReadOnlySpan<byte> span)
    {
        if (span.Length < Size)
            throw new InvalidDataException("StylusEvent payload too short.");

        return new StylusEventPacket(
            (StylusAction)span[0],
            (StylusToolType)span[1],
            BinaryPrimitives.ReadUInt16LittleEndian(span.Slice(2, 2)),
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(4, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(8, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(12, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(16, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(20, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(span.Slice(24, 4)),
            BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(28, 4)),
            (StylusCapabilityFlags)BinaryPrimitives.ReadUInt32LittleEndian(span.Slice(32, 4))
        );
    }
}

public readonly record struct HeartbeatPingPacket(long ClientTimestampUs)
{
    public byte[] ToBytes()
    {
        var buf = new byte[8];
        BinaryPrimitives.WriteInt64LittleEndian(buf, ClientTimestampUs);
        return buf;
    }

    public static HeartbeatPingPacket Parse(ReadOnlySpan<byte> span)
    {
        if (span.Length < 8) throw new InvalidDataException("HeartbeatPing too short.");
        return new HeartbeatPingPacket(BinaryPrimitives.ReadInt64LittleEndian(span));
    }
}

public readonly record struct HeartbeatPongPacket(long ClientTimestampUs, long HostTimestampUs)
{
    public byte[] ToBytes()
    {
        var buf = new byte[16];
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(0, 8), ClientTimestampUs);
        BinaryPrimitives.WriteInt64LittleEndian(buf.AsSpan(8, 8), HostTimestampUs);
        return buf;
    }

    public static HeartbeatPongPacket Parse(ReadOnlySpan<byte> span)
    {
        if (span.Length < 16) throw new InvalidDataException("HeartbeatPong too short.");
        return new HeartbeatPongPacket(
            BinaryPrimitives.ReadInt64LittleEndian(span[..8]),
            BinaryPrimitives.ReadInt64LittleEndian(span.Slice(8, 8))
        );
    }
}
