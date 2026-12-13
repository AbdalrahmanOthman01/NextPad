using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace NextPad.Core.Protocol;

public sealed record ProtocolFrame(MessageType Type, FrameFlags Flags, byte[] Payload)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public static ProtocolFrame FromJson<T>(MessageType type, T model, FrameFlags flags = FrameFlags.None)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(model, JsonOptions);
        return new ProtocolFrame(type, flags, bytes);
    }

    public T? ReadJson<T>()
    {
        if (Payload.Length == 0) return default;
        return JsonSerializer.Deserialize<T>(Payload, JsonOptions);
    }

    public byte[] Serialize()
    {
        if (Payload.Length > ProtocolConstants.MaxPayloadBytes)
            throw new InvalidOperationException($"Payload size {Payload.Length} exceeds max {ProtocolConstants.MaxPayloadBytes}.");

        var buffer = new byte[ProtocolConstants.HeaderSize + Payload.Length];
        ProtocolConstants.Magic.CopyTo(buffer, 0);
        buffer[4] = ProtocolConstants.Version;
        buffer[5] = (byte)Type;
        BinaryPrimitives.WriteUInt16LittleEndian(buffer.AsSpan(6, 2), (ushort)Flags);
        BinaryPrimitives.WriteUInt32LittleEndian(buffer.AsSpan(8, 4), (uint)Payload.Length);
        Buffer.BlockCopy(Payload, 0, buffer, ProtocolConstants.HeaderSize, Payload.Length);
        return buffer;
    }

    public static async Task WriteAsync(Stream stream, ProtocolFrame frame, CancellationToken ct = default)
    {
        var data = frame.Serialize();
        await stream.WriteAsync(data, ct).ConfigureAwait(false);
        await stream.FlushAsync(ct).ConfigureAwait(false);
    }

    public static async Task<ProtocolFrame?> ReadAsync(Stream stream, CancellationToken ct = default)
    {
        var header = new byte[ProtocolConstants.HeaderSize];
        var read = await ReadExactAsync(stream, header, ct).ConfigureAwait(false);
        if (!read) return null;

        if (header[0] != ProtocolConstants.Magic[0] ||
            header[1] != ProtocolConstants.Magic[1] ||
            header[2] != ProtocolConstants.Magic[2] ||
            header[3] != ProtocolConstants.Magic[3])
        {
            throw new InvalidDataException("Invalid NEXTPAD frame magic.");
        }

        if (header[4] != ProtocolConstants.Version)
        {
            throw new InvalidDataException($"Unsupported protocol version: {header[4]}.");
        }

        var type = (MessageType)header[5];
        var flags = (FrameFlags)BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(6, 2));
        var payloadLength = BinaryPrimitives.ReadUInt32LittleEndian(header.AsSpan(8, 4));

        if (payloadLength > ProtocolConstants.MaxPayloadBytes)
        {
            throw new InvalidDataException($"Frame payload length {payloadLength} exceeds maximum allowed {ProtocolConstants.MaxPayloadBytes}.");
        }

        var payload = payloadLength == 0 ? Array.Empty<byte>() : new byte[payloadLength];
        if (payloadLength > 0)
        {
            var payloadRead = await ReadExactAsync(stream, payload, ct).ConfigureAwait(false);
            if (!payloadRead) return null;
        }

        return new ProtocolFrame(type, flags, payload);
    }

    private static async Task<bool> ReadExactAsync(Stream stream, byte[] buffer, CancellationToken ct)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(offset, buffer.Length - offset), ct).ConfigureAwait(false);
            if (n == 0)
            {
                return offset == 0 ? false : throw new EndOfStreamException("Connection closed mid-frame.");
            }
            offset += n;
        }
        return true;
    }

    public string PayloadAsUtf8() => Encoding.UTF8.GetString(Payload);
}
