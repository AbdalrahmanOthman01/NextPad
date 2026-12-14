using NextPad.Core.Input;

namespace NextPad.Core.Models;

public enum ThemePreference
{
    System,
    Light,
    Dark
}

public enum UiStylePreference
{
    Classic,
    AppleGlass,
    Elevated
}

public enum UiAccentPreference
{
    CobaltBlue,
    AppleIndigo,
    EmeraldMint,
    RoseCoral,
    AmberGold,
    VioletOrchid
}

public enum UiCornerPreference
{
    Sharp,
    Balanced,
    Pill
}

public enum UiDensityPreference
{
    Compact,
    Comfortable,
    Spacious
}

public enum TransportModePreference
{
    Auto,
    UsbOnly,
    WifiOnly
}

public enum QualityPreset
{
    LowLatency,
    Balanced,
    HighQuality
}

public sealed class TrustedDeviceRecord
{
    public string DeviceId { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string DeviceToken { get; set; } = string.Empty;
    public DateTimeOffset PairedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset LastSeenUtc { get; set; } = DateTimeOffset.UtcNow;
    public int MaxRefreshRate { get; set; } = 60;
    public bool SupportsStylus { get; set; }
    public bool SupportsPressure { get; set; }
    public bool SupportsTilt { get; set; }
    public string PreferredTransport { get; set; } = "usb";
}

public sealed class ControlDeckButton
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Label { get; set; } = "Shortcut";
    public string Icon { get; set; } = "⚡";
    public string Shortcut { get; set; } = "Ctrl+C";
    public string CommandType { get; set; } = "shortcut"; // "shortcut", "text", "macro"
    public string Payload { get; set; } = string.Empty;
    public string AccentHex { get; set; } = "#2563EB";
}

public sealed class ControlDeckProfile
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N")[..8];
    public string Name { get; set; } = "Default Productivity";
    public string TargetProcessName { get; set; } = "*";
    public List<ControlDeckButton> Buttons { get; set; } = [];

    public static ControlDeckProfile CreateDefault() => new()
    {
        Id = "default",
        Name = "Default Productivity",
        TargetProcessName = "*",
        Buttons =
        [
            new() { Id = "copy", Label = "Copy", Icon = "📋", Shortcut = "Ctrl+C", AccentHex = "#2563EB" },
            new() { Id = "paste", Label = "Paste", Icon = "📥", Shortcut = "Ctrl+V", AccentHex = "#2563EB" },
            new() { Id = "undo", Label = "Undo", Icon = "↩", Shortcut = "Ctrl+Z", AccentHex = "#7C3AED" },
            new() { Id = "redo", Label = "Redo", Icon = "↪", Shortcut = "Ctrl+Y", AccentHex = "#7C3AED" },
            new() { Id = "save", Label = "Save", Icon = "💾", Shortcut = "Ctrl+S", AccentHex = "#059669" },
            new() { Id = "snip", Label = "Screenshot", Icon = "📷", Shortcut = "Win+Shift+S", AccentHex = "#D97706" },
            new() { Id = "next-slide", Label = "Next Slide", Icon = "▶", Shortcut = "Right", AccentHex = "#0891B2" },
            new() { Id = "prev-slide", Label = "Prev Slide", Icon = "◀", Shortcut = "Left", AccentHex = "#0891B2" }
        ]
    };
}

public sealed class AppSettings
{
    public string LanguageCode { get; set; } = "en";
    public ThemePreference Theme { get; set; } = ThemePreference.System;
    public UiStylePreference UiStyle { get; set; } = UiStylePreference.AppleGlass;
    public UiAccentPreference Accent { get; set; } = UiAccentPreference.CobaltBlue;
    public UiCornerPreference CornerStyle { get; set; } = UiCornerPreference.Balanced;
    public UiDensityPreference Density { get; set; } = UiDensityPreference.Comfortable;
    public TransportModePreference TransportMode { get; set; } = TransportModePreference.Auto;
    public int TcpPort { get; set; } = 47620;
    public int TargetFps { get; set; } = 60;
    public int MaxStreamWidth { get; set; } = 1920;
    public int JpegQuality { get; set; } = 72;
    public QualityPreset QualityPreset { get; set; } = QualityPreset.Balanced;
    public int SelectedMonitorIndex { get; set; } = 0;
    public string DisplayMode { get; set; } = "mirror"; // "mirror" or "extended"
    public bool OnboardingCompleted { get; set; } = false;
    public bool AutoCheckUpdates { get; set; } = true;
    public bool AutoInstallIddCxOnStartup { get; set; } = true;
    public bool AutoManageVddLifecycle { get; set; } = true;
    public bool RunInBackgroundOnClose { get; set; } = true;
    public bool StartWithWindows { get; set; } = false;
    public bool EnableClipboardSync { get; set; } = true;
    public bool ShowMouseCursor { get; set; } = true;
    public bool EnablePalmRejection { get; set; } = true;
    public float InputSmoothing { get; set; } = 0.15f;
    public float PointerSensitivity { get; set; } = 1.25f;
    public float ScrollSensitivity { get; set; } = 1.0f;
    public bool EnableGestures { get; set; } = true;
    public bool ReduceMotion { get; set; } = false;
    public PressureCurveConfig PressureCurve { get; set; } = new();
    public CalibrationProfile Calibration { get; set; } = new();
    public List<TrustedDeviceRecord> TrustedDevices { get; set; } = [];
    public List<ControlDeckProfile> ControlDecks { get; set; } = [ControlDeckProfile.CreateDefault()];
}
