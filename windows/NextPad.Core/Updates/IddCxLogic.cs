using System.Text.Json;

namespace NextPad.Core.Updates;

public sealed record IddCxReleaseAsset(
    string TagName,
    string AssetName,
    string DownloadUrl,
    long SizeBytes
);

public static class IddCxLogic
{
    public const string VirtualDriversLatestReleaseApi =
        "https://api.github.com/repos/VirtualDrivers/Virtual-Display-Driver/releases/latest";

    private static readonly string[] AllowedDriverPrefixes =
    [
        "https://github.com/VirtualDrivers/Virtual-Display-Driver/releases/download/",
        "https://objects.githubusercontent.com/",
        "https://release-assets.githubusercontent.com/"
    ];

    public static bool IsTrustedDriverUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url)) return false;
        return AllowedDriverPrefixes.Any(prefix =>
            url.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
    }

    public static IddCxReleaseAsset? ParseLatestDriverZipAsset(string releaseJson, bool isArm64 = false)
    {
        using var doc = JsonDocument.Parse(releaseJson);
        var root = doc.RootElement;
        var tag = root.TryGetProperty("tag_name", out var t) ? t.GetString() ?? "latest" : "latest";

        if (!root.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
            return null;

        var archToken = isArm64 ? "ARM64" : "x64";
        foreach (var asset in assets.EnumerateArray())
        {
            var name = asset.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
            var url = asset.TryGetProperty("browser_download_url", out var u) ? u.GetString() : null;
            var size = asset.TryGetProperty("size", out var s) && s.TryGetInt64(out var sv) ? sv : 0L;

            if (name.Contains("Driver.Only", StringComparison.OrdinalIgnoreCase) &&
                name.Contains(archToken, StringComparison.OrdinalIgnoreCase) &&
                name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) &&
                IsTrustedDriverUrl(url))
            {
                return new IddCxReleaseAsset(tag, name, url!, size);
            }
        }

        return null;
    }

    public static bool DetectIddCxInPnpOutput(string pnpUtilOutput)
    {
        if (string.IsNullOrWhiteSpace(pnpUtilOutput)) return false;
        return pnpUtilOutput.Contains("nextpadidd", StringComparison.OrdinalIgnoreCase) ||
               pnpUtilOutput.Contains("mttvdd", StringComparison.OrdinalIgnoreCase) ||
               pnpUtilOutput.Contains("iddsample", StringComparison.OrdinalIgnoreCase) ||
               pnpUtilOutput.Contains("virtualdisplaydriver", StringComparison.OrdinalIgnoreCase);
    }
}
