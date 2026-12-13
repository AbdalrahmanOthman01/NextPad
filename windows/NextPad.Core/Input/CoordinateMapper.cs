namespace NextPad.Core.Input;

public sealed record MonitorBounds(int Left, int Top, int Width, int Height);

public sealed record CalibrationProfile(
    float OffsetX = 0f,
    float OffsetY = 0f,
    float ScaleX = 1f,
    float ScaleY = 1f,
    int RotationDegrees = 0
);

public sealed record PressureCurveConfig(
    float Gamma = 1.0f,       // <1.0 softer, >1.0 firmer
    float Deadzone = 0.02f,   // ignore tiny noise below threshold
    float MaxPressure = 1.0f
);

public static class CoordinateMapper
{
    public static (int X, int Y) MapNormalizedToMonitor(
        float normX,
        float normY,
        MonitorBounds bounds,
        CalibrationProfile? calibration = null)
    {
        var cal = calibration ?? new CalibrationProfile();

        // Clamp incoming untrusted coordinates first
        var cx = Math.Clamp(normX, 0f, 1f);
        var cy = Math.Clamp(normY, 0f, 1f);

        // Apply orientation rotation
        (cx, cy) = (cal.RotationDegrees % 360) switch
        {
            90 or -270 => (1f - cy, cx),
            180 or -180 => (1f - cx, 1f - cy),
            270 or -90 => (cy, 1f - cx),
            _ => (cx, cy)
        };

        // Apply user calibration scale & offset around center
        cx = Math.Clamp(((cx - 0.5f) * cal.ScaleX) + 0.5f + cal.OffsetX, 0f, 1f);
        cy = Math.Clamp(((cy - 0.5f) * cal.ScaleY) + 0.5f + cal.OffsetY, 0f, 1f);

        var px = bounds.Left + (int)Math.Round(cx * Math.Max(0, bounds.Width - 1));
        var py = bounds.Top + (int)Math.Round(cy * Math.Max(0, bounds.Height - 1));
        return (px, py);
    }

    public static float ApplyPressureCurve(float rawPressure, PressureCurveConfig? config = null)
    {
        var cfg = config ?? new PressureCurveConfig();
        var clamped = Math.Clamp(rawPressure, 0f, 1f);
        if (clamped <= cfg.Deadzone) return 0f;

        var normalized = (clamped - cfg.Deadzone) / Math.Max(0.001f, 1f - cfg.Deadzone);
        var gamma = Math.Clamp(cfg.Gamma, 0.25f, 4.0f);
        var shaped = MathF.Pow(Math.Clamp(normalized, 0f, 1f), gamma);
        return Math.Clamp(shaped * cfg.MaxPressure, 0f, 1f);
    }

    public static (float SmoothedX, float SmoothedY) ApplyExponentialSmoothing(
        float prevX, float prevY, float rawX, float rawY, float smoothingStrength)
    {
        var strength = Math.Clamp(smoothingStrength, 0f, 0.9f);
        var alpha = 1f - strength;
        return (
            prevX + alpha * (rawX - prevX),
            prevY + alpha * (rawY - prevY)
        );
    }
}
