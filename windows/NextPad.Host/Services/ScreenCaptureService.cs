using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using NextPad.Core.Protocol;
using NextPad.Core.Services;

namespace NextPad.Host.Services;

public sealed class ScreenCaptureService
{
    private const int CURSOR_SHOWING = 0x00000001;
    private const uint DI_NORMAL = 0x0003;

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

    public VideoFramePacket? CaptureFrame(int monitorIndex, int maxWidth, int jpegQuality, bool includeCursor = true)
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
        using var fullBitmap = new Bitmap(mon.Width, mon.Height, PixelFormat.Format32bppPArgb);
        using (var g = Graphics.FromImage(fullBitmap))
        {
            g.CopyFromScreen(mon.Left, mon.Top, 0, 0, new Size(mon.Width, mon.Height), CopyPixelOperation.SourceCopy);
            if (includeCursor)
            {
                DrawSystemCursor(g, mon);
            }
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

    private static void DrawSystemCursor(Graphics g, MonitorInfoDto mon)
    {
        var pci = new CURSORINFO { cbSize = Marshal.SizeOf<CURSORINFO>() };
        if (!GetCursorInfo(ref pci) || (pci.flags & CURSOR_SHOWING) == 0 || pci.hCursor == IntPtr.Zero)
            return;

        var screenX = pci.ptScreenPos.x;
        var screenY = pci.ptScreenPos.y;

        // Only composite the cursor onto the monitor it currently resides on (handles multi-monitor & negative coords)
        if (screenX < mon.Left || screenX >= mon.Left + mon.Width ||
            screenY < mon.Top || screenY >= mon.Top + mon.Height)
        {
            return;
        }

        var localX = screenX - mon.Left;
        var localY = screenY - mon.Top;
        var hotX = 0;
        var hotY = 0;

        if (GetIconInfo(pci.hCursor, out var iconInfo))
        {
            try
            {
                hotX = iconInfo.xHotspot;
                hotY = iconInfo.yHotspot;
            }
            finally
            {
                // Always free GDI bitmaps returned by GetIconInfo to prevent handle leaks at high FPS
                if (iconInfo.hbmMask != IntPtr.Zero) DeleteObject(iconInfo.hbmMask);
                if (iconInfo.hbmColor != IntPtr.Zero) DeleteObject(iconInfo.hbmColor);
            }
        }

        var drawn = false;
        var hdc = g.GetHdc();
        try
        {
            drawn = DrawIconEx(hdc, localX - hotX, localY - hotY, pci.hCursor, 0, 0, 0, IntPtr.Zero, DI_NORMAL);
        }
        finally
        {
            g.ReleaseHdc(hdc);
        }

        if (!drawn)
        {
            DrawFallbackCursor(g, localX, localY);
        }
    }

    private static void DrawFallbackCursor(Graphics g, int x, int y)
    {
        var prevMode = g.SmoothingMode;
        g.SmoothingMode = SmoothingMode.AntiAlias;
        var pts = new[]
        {
            new Point(x, y),
            new Point(x, y + 20),
            new Point(x + 5, y + 15),
            new Point(x + 9, y + 23),
            new Point(x + 12, y + 21),
            new Point(x + 8, y + 14),
            new Point(x + 15, y + 14)
        };
        using var fill = new SolidBrush(Color.White);
        using var outline = new Pen(Color.Black, 1.8f);
        g.FillPolygon(fill, pts);
        g.DrawPolygon(outline, pts);
        g.SmoothingMode = prevMode;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CURSORINFO
    {
        public int cbSize;
        public int flags;
        public IntPtr hCursor;
        public POINT ptScreenPos;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ICONINFO
    {
        public bool fIcon;
        public int xHotspot;
        public int yHotspot;
        public IntPtr hbmMask;
        public IntPtr hbmColor;
    }

    [DllImport("user32.dll")]
    private static extern bool GetCursorInfo(ref CURSORINFO pci);

    [DllImport("user32.dll")]
    private static extern bool GetIconInfo(IntPtr hIcon, out ICONINFO piconinfo);

    [DllImport("user32.dll")]
    private static extern bool DrawIconEx(
        IntPtr hdc,
        int xLeft,
        int yTop,
        IntPtr hIcon,
        int cxWidth,
        int cyWidth,
        int istepIfAniCur,
        IntPtr hbrFlickerFreeDraw,
        uint diFlags);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(IntPtr hObject);
}
