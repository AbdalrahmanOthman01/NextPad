using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using NextPad.Core.Protocol;
using NextPad.Core.Services;

namespace NextPad.Host.Services;

public sealed class ScreenCaptureService
{
    private static readonly ImageCodecInfo? JpegEncoder =
        ImageCodecInfo.GetImageEncoders().FirstOrDefault(c => c.FormatID == ImageFormat.Jpeg.Guid);

    private readonly VirtualDisplayService _displayService;
    private readonly TelemetryTracker _telemetry;
    private uint _sequenceNumber;
    private volatile bool _isFrozen;
    private VideoFramePacket? _frozenFrame;

    public ScreenCaptureService(VirtualDisplayService displayService, TelemetryTracker telemetry)
    {
        _displayService = displayService;
        _telemetry = telemetry;
    }

    public bool IsFrozen
    {
        get => _isFrozen;
        set
        {
            _isFrozen = value;
            if (!value) _frozenFrame = null;
        }
    }

    public VideoFramePacket? CaptureFrame(int monitorIndex, int maxWidth, int jpegQuality)
    {
        if (_isFrozen && _frozenFrame is not null)
        {
            return _frozenFrame;
        }

        var monitors = _displayService.EnumerateMonitors();
        if (monitors.Count == 0) return null;

        var mon = monitorIndex >= 0 && monitorIndex < monitors.Count ? monitors[monitorIndex] : monitors[0];
        if (mon.Width <= 0 || mon.Height <= 0) return null;

        var captureSw = Stopwatch.StartNew();
        using var fullBitmap = new Bitmap(mon.Width, mon.Height, PixelFormat.Format24bppRgb);
        using (var g = Graphics.FromImage(fullBitmap))
        {
            g.CopyFromScreen(mon.Left, mon.Top, 0, 0, new Size(mon.Width, mon.Height), CopyPixelOperation.SourceCopy);
        }
        captureSw.Stop();

        var encodeSw = Stopwatch.StartNew();
        var targetWidth = Math.Clamp(maxWidth, 640, mon.Width);
        var scale = (double)targetWidth / mon.Width;
        var targetHeight = Math.Max(360, (int)Math.Round(mon.Height * scale));

        Bitmap frameToEncode = fullBitmap;
        Bitmap? resizedBitmap = null;
        if (targetWidth < mon.Width)
        {
            resizedBitmap = new Bitmap(targetWidth, targetHeight, PixelFormat.Format24bppRgb);
            using var rg = Graphics.FromImage(resizedBitmap);
            rg.CompositingQuality = CompositingQuality.HighSpeed;
            rg.InterpolationMode = InterpolationMode.Bilinear;
            rg.SmoothingMode = SmoothingMode.None;
            rg.DrawImage(fullBitmap, 0, 0, targetWidth, targetHeight);
            frameToEncode = resizedBitmap;
        }

        byte[] encodedBytes;
        try
        {
            using var ms = new MemoryStream(64 * 1024);
            if (JpegEncoder is not null)
            {
                using var encParams = new EncoderParameters(1);
                encParams.Param[0] = new EncoderParameter(Encoder.Quality, Math.Clamp(jpegQuality, 30, 95));
                frameToEncode.Save(ms, JpegEncoder, encParams);
            }
            else
            {
                frameToEncode.Save(ms, ImageFormat.Jpeg);
            }
            encodedBytes = ms.ToArray();
        }
        finally
        {
            resizedBitmap?.Dispose();
        }
        encodeSw.Stop();

        var seq = Interlocked.Increment(ref _sequenceNumber);
        var tsUs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() * 1000L;
        _telemetry.RecordFrame(captureSw.Elapsed.TotalMilliseconds, encodeSw.Elapsed.TotalMilliseconds, encodedBytes.Length);

        var packet = new VideoFramePacket(
            CaptureTimestampUs: tsUs,
            SequenceNumber: seq,
            Width: (ushort)targetWidth,
            Height: (ushort)targetHeight,
            Codec: VideoCodec.Jpeg,
            Flags: 1,
            EncodedData: encodedBytes
        );

        if (_isFrozen)
            _frozenFrame = packet;

        return packet;
    }
}
