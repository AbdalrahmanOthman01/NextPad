using System.Text.Json;

namespace NextPad.Core.Updates;

public sealed record IddCxReleaseAsset(
    string TagName,
    string AssetName,
    string DownloadUrl,
    long SizeBytes
);

public sealed record VddDeviceInfo(
    string InstanceId,
    string Description,
    string Manufacturer,
    string Status
)
{
    public bool IsEnabled => Status.Equals("Started", StringComparison.OrdinalIgnoreCase);
}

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
               pnpUtilOutput.Contains("mikethetech", StringComparison.OrdinalIgnoreCase) ||
               pnpUtilOutput.Contains("iddsample", StringComparison.OrdinalIgnoreCase) ||
               pnpUtilOutput.Contains("virtualdisplaydriver", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Parses `pnputil /enum-devices /class Display` output and locates the Virtual Display Driver by MTT
    /// (MikeTheTech / MttVDD) or NextPadIdd device node. Strictly ignores physical GPUs (NVIDIA/Intel/AMD)
    /// and unrelated display adapters.
    /// </summary>
    public static VddDeviceInfo? FindMttVddDevice(string pnpEnumDevicesOutput)
    {
        if (string.IsNullOrWhiteSpace(pnpEnumDevicesOutput)) return null;

        string? instanceId = null;
        string description = string.Empty;
        string manufacturer = string.Empty;
        string status = string.Empty;

        VddDeviceInfo? CheckCurrent()
        {
            if (string.IsNullOrWhiteSpace(instanceId)) return null;
            var isMttOrNextPad =
                manufacturer.Contains("MikeTheTech", StringComparison.OrdinalIgnoreCase) ||
                manufacturer.Equals("MTT", StringComparison.OrdinalIgnoreCase) ||
                description.Contains("Virtual Display Driver", StringComparison.OrdinalIgnoreCase) ||
                description.Contains("MttVDD", StringComparison.OrdinalIgnoreCase) ||
                description.Contains("NextPadIdd", StringComparison.OrdinalIgnoreCase) ||
                instanceId.Contains("MTTVDD", StringComparison.OrdinalIgnoreCase) ||
                instanceId.Contains("NEXTPADIDD", StringComparison.OrdinalIgnoreCase);

            return isMttOrNextPad
                ? new VddDeviceInfo(instanceId, description, manufacturer, status)
                : null;
        }

        foreach (var rawLine in pnpEnumDevicesOutput.Split(['\r', '\n']))
        {
            var line = rawLine.Trim();
            if (line.Length == 0)
            {
                var found = CheckCurrent();
                if (found is not null) return found;
                instanceId = null;
                description = string.Empty;
                manufacturer = string.Empty;
                status = string.Empty;
                continue;
            }

            var colon = line.IndexOf(':');
            if (colon < 0) continue;
            var key = line[..colon].Trim();
            var value = line[(colon + 1)..].Trim();

            if (key.Equals("Instance ID", StringComparison.OrdinalIgnoreCase))
            {
                var found = CheckCurrent();
                if (found is not null) return found;
                instanceId = value;
                description = string.Empty;
                manufacturer = string.Empty;
                status = string.Empty;
            }
            else if (key.Equals("Device Description", StringComparison.OrdinalIgnoreCase))
            {
                description = value;
            }
            else if (key.Equals("Manufacturer Name", StringComparison.OrdinalIgnoreCase))
            {
                manufacturer = value;
            }
            else if (key.Equals("Status", StringComparison.OrdinalIgnoreCase))
            {
                status = value;
            }
        }

        return CheckCurrent();
    }
}
