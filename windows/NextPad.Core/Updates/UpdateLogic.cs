using System.Text.Json;

namespace NextPad.Core.Updates;

public sealed record ReleaseHistoryEntry(
    string TagName,
    string Version,
    string Title,
    string ReleaseNotes,
    DateTimeOffset PublishedAtUtc,
    string HtmlUrl,
    string? WindowsAssetUrl,
    long WindowsAssetSizeBytes,
    string? AndroidAssetUrl,
    long AndroidAssetSizeBytes
);

public sealed record UpdateCheckResult(
    bool Succeeded,
    bool UpdateAvailable,
    string CurrentVersion,
    ReleaseHistoryEntry? LatestRelease,
    List<ReleaseHistoryEntry> History,
    string StatusMessage
);

public static class UpdateLogic
{
    public const string RepoOwner = "AbdalrahmanOthman01";
    public const string RepoName = "NextPad";
    public const string ReleasesApiUrl = $"https://api.github.com/repos/{RepoOwner}/{RepoName}/releases?per_page=20";

    private static readonly string[] AllowedDownloadPrefixes =
    [
        $"https://github.com/{RepoOwner}/{RepoName}/releases/download/",
        "https://objects.githubusercontent.com/",
        "https://release-assets.githubusercontent.com/",
        "https://github-releases.githubusercontent.com/"
    ];

    public static string NormalizeVersion(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "0.0.0";
        var cleaned = raw.Trim();
        if (cleaned.StartsWith('v') || cleaned.StartsWith('V'))
            cleaned = cleaned[1..];
        var dashIdx = cleaned.IndexOf('-');
        if (dashIdx >= 0) cleaned = cleaned[..dashIdx];
        return cleaned;
    }

    public static bool IsNewerVersion(string candidateRaw, string currentRaw)
    {
        var c = ParseSemVer(candidateRaw);
        var cur = ParseSemVer(currentRaw);
        if (c.Major != cur.Major) return c.Major > cur.Major;
        if (c.Minor != cur.Minor) return c.Minor > cur.Minor;
        return c.Patch > cur.Patch;
    }

    public static (int Major, int Minor, int Patch) ParseSemVer(string? raw)
    {
        var norm = NormalizeVersion(raw);
        var parts = norm.Split('.');
        int major = parts.Length > 0 && int.TryParse(parts[0], out var m) ? m : 0;
        int minor = parts.Length > 1 && int.TryParse(parts[1], out var n) ? n : 0;
        int patch = parts.Length > 2 && int.TryParse(parts[2], out var p) ? p : 0;
        return (major, minor, patch);
    }

    public static bool IsTrustedDownloadUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        return AllowedDownloadPrefixes.Any(prefix =>
            url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    public static List<ReleaseHistoryEntry> ParseGitHubReleasesJson(string json)
    {
        var list = new List<ReleaseHistoryEntry>();
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array) return list;

        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.TryGetProperty("draft", out var draftProp) && draftProp.GetBoolean())
                continue;

            var tag = item.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "" : "";
            var name = item.TryGetProperty("name", out var n) ? n.GetString() ?? tag : tag;
            var body = item.TryGetProperty("body", out var b) ? b.GetString() ?? "" : "";
            var htmlUrl = item.TryGetProperty("html_url", out var h) ? h.GetString() ?? "" : "";
            var publishedStr = item.TryGetProperty("published_at", out var p) ? p.GetString() : null;
            var publishedAt = DateTimeOffset.TryParse(publishedStr, out var dt) ? dt : DateTimeOffset.UtcNow;

            string? winUrl = null;
            long winSize = 0;
            string? andUrl = null;
            long andSize = 0;

            if (item.TryGetProperty("assets", out var assets) && assets.ValueKind == JsonValueKind.Array)
            {
                foreach (var asset in assets.EnumerateArray())
                {
                    var assetName = asset.TryGetProperty("name", out var an) ? an.GetString() ?? "" : "";
                    var dlUrl = asset.TryGetProperty("browser_download_url", out var du) ? du.GetString() : null;
                    var size = asset.TryGetProperty("size", out var sz) && sz.TryGetInt64(out var szVal) ? szVal : 0L;

                    if (assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && IsTrustedDownloadUrl(dlUrl))
                    {
                        winUrl = dlUrl;
                        winSize = size;
                    }
                    else if (assetName.EndsWith(".apk", StringComparison.OrdinalIgnoreCase) && IsTrustedDownloadUrl(dlUrl))
                    {
                        andUrl = dlUrl;
                        andSize = size;
                    }
                }
            }

            list.Add(new ReleaseHistoryEntry(
                TagName: tag,
                Version: NormalizeVersion(tag),
                Title: string.IsNullOrWhiteSpace(name) ? tag : name,
                ReleaseNotes: string.IsNullOrWhiteSpace(body) ? "Bug fixes and improvements." : body,
                PublishedAtUtc: publishedAt,
                HtmlUrl: htmlUrl,
                WindowsAssetUrl: winUrl,
                WindowsAssetSizeBytes: winSize,
                AndroidAssetUrl: andUrl,
                AndroidAssetSizeBytes: andSize
            ));
        }

        return list;
    }

    public static List<ReleaseHistoryEntry> DefaultOfflineHistory() =>
    [
        new(
            TagName: "v1.7.3",
            Version: "1.7.3",
            Title: "NEXTPAD v1.7.3 — Smart Mode-Linked Virtual Display (Starts in 2nd Screen, Closes in Mirror)",
            ReleaseNotes: "- Virtual Display Driver by MTT now starts automatically whenever you switch to 2nd Screen (Extended) mode from either Windows or Android\n- Switching back to Mirror mode (or exiting NEXTPAD) automatically closes the MTT Virtual Display Adapter so no ghost second monitor remains\n- Synchronized Windows EXE & Android APK at v1.7.3",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 19, 30, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.7.3",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.7.3/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.7.3/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.7.2",
            Version: "1.7.2",
            Title: "NEXTPAD v1.7.2 — Synchronized Versions & Bulletproof Self-Updater",
            ReleaseNotes: "- Synchronized Windows EXE & Android APK to v1.7.2 (fixes false update loop where v1.7.0 EXE prompted endlessly for v1.7.1)\n- Hardened Windows self-updater with 24-retry lock-safe replacement, automatic cleanup, and diagnostic logging\n- Hardened Android APK updater with broadened FileProvider roots, GitHub CDN redirect trust, and zero-redownload retry after granting Install Unknown Apps permission",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 19, 5, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.7.2",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.7.2/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.7.2/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.7.0",
            Version: "1.7.0",
            Title: "NEXTPAD v1.7.0 — Auto MTT Virtual Display Lifecycle & Smart Android Auto-Rotation",
            ReleaseNotes: "- Windows Host now automatically enables Virtual Display Driver by MTT (MikeTheTech) on startup and cleanly disables it when NEXTPAD exits (no ghost virtual screen left behind!)\n- Added manual Enable/Disable VDD toggle in Display tab and Auto-Manage VDD Lifecycle setting\n- Android Client includes smart connected auto-rotation (Auto Landscape + Free 360° Sensor), 1-tap Rotate button, keep-screen-awake, and aspect-accurate touch/stylus mapping\n- Automatic cleanup of old update backup files (.bak)",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 18, 25, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.7.0",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.7.0/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.7.0/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.6.2",
            Version: "1.6.2",
            Title: "NEXTPAD v1.6.2 — Official App Icon & Brand Identity",
            ReleaseNotes: "- Official NEXTPAD glass-panel & stylus app icon integrated across Windows EXE, Window titlebar, System Tray, Sidebar, About & Onboarding\n- Native Android Adaptive Launcher Icon + legacy mipmaps + in-app brand logo across Connect, Onboarding & About\n- Official logo, multi-res favicon & OpenGraph social card deployed to the NEXTPAD website",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 17, 0, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.6.2",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.6.2/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.6.2/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.6.1",
            Version: "1.6.1",
            Title: "NEXTPAD v1.6.1 — In-App About & Developers Section",
            ReleaseNotes: "- Added dedicated About & Developers section inside both Windows Host and Android Client\n- Features Abdalrahman Othman (Creator & Lead Engineer) with embedded portrait and Antigravity (AI Co-Architect & Software Engineer) with vector emblem, offline-ready with EN/AR RTL support and direct Website & GitHub links",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 16, 45, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.6.1",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.6.1/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.6.1/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.6.0",
            Version: "1.6.0",
            Title: "NEXTPAD v1.6.0 — Premium UI Redesign, Apple Glass UI & UI Customizer",
            ReleaseNotes: "- Full commercial-grade visual redesign across Windows & Android with custom Apple-style pill toggle switches, active sidebar pills, modern ComboBox/TextBox/ListBox controls, and floating glass navigation\n- New 'Customize Your UI' Studio on both platforms: choose Apple Glass (Windows 11 DWM Acrylic/Mica + frosted glass cards), Classic Crisp, or Studio Elevated, plus 6 Accent Colors, 3 Corner Radius presets, and 3 Layout Densities\n- Preserves 100% of existing features (Second Monitor, Stylus/Ink, Pro Annotate, Background Mode, Visible Cursor, Auto-Updater)",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 16, 15, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.6.0",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.6.0/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.6.0/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.5.0",
            Version: "1.5.0",
            Title: "NEXTPAD v1.5.0 — True Second Monitor Mode with All Features Active",
            ReleaseNotes: "- 1-click Second Monitor (Extended Desktop) toggle on both Android & Windows (automatically extends Windows desktop via SetDisplayConfig / DisplaySwitch, selects Display #2, and syncs the monitor list live)\n- All features work directly on the Second Monitor: Touch, Stylus & Windows Ink, Transparent Desktop Annotation Overlay repositioned onto Monitor #2 bounds, Send Active Window to 2nd Screen (Win+Shift+Right), Floating Mini Control Deck & Unicode Keyboard in Full Display",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 15, 30, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.5.0",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.5.0/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.5.0/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.4.0",
            Version: "1.4.0",
            Title: "NEXTPAD v1.4.0 — Persistent Background Operation (System Tray + Android Foreground Service)",
            ReleaseNotes: "- Windows Host minimizes cleanly to the System Tray when closed (keeps USB/Wi-Fi host active), adds single-instance wake-up, tray context menu (Open / Start-Stop / Overlay / Exit), and optional Start with Windows (--minimized)\n- Android Client runs a persistent Foreground Service with live status notification & Disconnect action so switching apps or closing the window never drops your session",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 15, 10, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.4.0",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.4.0/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.4.0/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.3.0",
            Version: "1.3.0",
            Title: "NEXTPAD v1.3.0 — Full Display Mode & Pro Annotate Studio",
            ReleaseNotes: "- True immersive Full Display mode on Android (hides system & nav bars with floating exit/annotate controls) + Full Display (F11) on Windows\n- Upgraded Display Annotate with full Whiteboard-grade tools: Pen, Highlighter, Line, Arrow, Rectangle, Ellipse, Laser, Eraser, 8-color palette, brush size, Undo/Redo, and Save Annotated PNG\n- Real-time Windows transparent overlay rendering for all shapes, highlighter opacity, and Undo/Redo",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 1, 0, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.3.0",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.3.0/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.3.0/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.2.0",
            Version: "1.2.0",
            Title: "NEXTPAD v1.2.0 — Automatic IddCx Virtual Display Driver Installer",
            ReleaseNotes: "- Automatically checks for Windows IddCx Virtual Display Driver on startup\n- If missing, downloads the SignPath-signed VirtualDrivers IddCx package (or uses local offline files) and installs via Windows UAC + SetupAPI\n- One-click Install & Uninstall controls in Display tab",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 0, 35, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.2.0",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.2.0/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.2.0/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.1.0",
            Version: "1.1.0",
            Title: "NEXTPAD v1.1.0 — In-App GitHub Updater & Update History",
            ReleaseNotes: "- Automatic & manual GitHub update checker with one-click accept & install\n- Full offline-cached Update History / Changelog viewer on Windows and Android\n- Verified PE/APK download validation and safe self-replacement",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 14, 0, 0, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.1.0",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.1.0/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.1.0/NextPad.apk",
            AndroidAssetSizeBytes: 0
        ),
        new(
            TagName: "v1.0.0",
            Version: "1.0.0",
            Title: "NEXTPAD v1.0.0 — Initial Release",
            ReleaseNotes: "- USB-first (ADB auto-tunnel) & local Wi-Fi, 100% offline\n- Screen mirroring + Windows IddCx Virtual Display driver module\n- Native stylus pressure/tilt/hover/palm rejection + Windows Ink\n- Whiteboard with PNG/PDF export, Touchpad, Control Deck, Arabic RTL & Dark/Light themes",
            PublishedAtUtc: new DateTimeOffset(2026, 12, 13, 21, 50, 0, TimeSpan.Zero),
            HtmlUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/tag/v1.0.0",
            WindowsAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.0.0/NextPad.exe",
            WindowsAssetSizeBytes: 0,
            AndroidAssetUrl: $"https://github.com/{RepoOwner}/{RepoName}/releases/download/v1.0.0/NextPad.apk",
            AndroidAssetSizeBytes: 0
        )
    ];
}
