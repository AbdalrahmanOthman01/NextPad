using System.Diagnostics;

namespace NextPad.Core.Services;

public sealed record TelemetrySnapshot(
    double MeasuredFps,
    double CaptureMs,
    double EncodeMs,
    double TransportRttMs,
    double BitrateKbps,
    int DroppedFrames,
    int TargetFps,
    bool SustainingTargetFps
);

public sealed class TelemetryTracker
{
    private readonly object _lock = new();
    private readonly Queue<(long TimestampTicks, int Bytes)> _frames = new();
    private double _captureMs;
    private double _encodeMs;
    private double _transportRttMs;
    private int _droppedFrames;
    private int _targetFps = 60;

    public void SetTargetFps(int fps)
    {
        lock (_lock) _targetFps = Math.Clamp(fps, 15, 240);
    }

    public void RecordFrame(double captureMs, double encodeMs, int encodedBytes)
    {
        var now = Stopwatch.GetTimestamp();
        lock (_lock)
        {
            _captureMs = _captureMs == 0 ? captureMs : (_captureMs * 0.8 + captureMs * 0.2);
            _encodeMs = _encodeMs == 0 ? encodeMs : (_encodeMs * 0.8 + encodeMs * 0.2);
            _frames.Enqueue((now, encodedBytes));
            PruneOldLocked(now);
        }
    }

    public void RecordDroppedFrame()
    {
        lock (_lock) _droppedFrames++;
    }

    public void RecordTransportRtt(double rttMs)
    {
        lock (_lock)
        {
            _transportRttMs = _transportRttMs == 0 ? rttMs : (_transportRttMs * 0.7 + rttMs * 0.3);
        }
    }

    public void Reset()
    {
        lock (_lock)
        {
            _frames.Clear();
            _captureMs = 0;
            _encodeMs = 0;
            _transportRttMs = 0;
            _droppedFrames = 0;
        }
    }

    public TelemetrySnapshot GetSnapshot()
    {
        var now = Stopwatch.GetTimestamp();
        lock (_lock)
        {
            PruneOldLocked(now);
            var fps = (double)_frames.Count;
            long totalBytes = 0;
            foreach (var item in _frames) totalBytes += item.Bytes;
            var kbps = (totalBytes * 8.0) / 1000.0;
            var sustaining = fps >= _targetFps * 0.85;
            return new TelemetrySnapshot(
                Math.Round(fps, 1),
                Math.Round(_captureMs, 2),
                Math.Round(_encodeMs, 2),
                Math.Round(_transportRttMs, 2),
                Math.Round(kbps, 1),
                _droppedFrames,
                _targetFps,
                sustaining
            );
        }
    }

    private void PruneOldLocked(long now)
    {
        var oneSecondTicks = Stopwatch.Frequency;
        while (_frames.Count > 0 && now - _frames.Peek().TimestampTicks > oneSecondTicks)
        {
            _frames.Dequeue();
        }
    }
}
