using System.Diagnostics;
using System.IO;
using NextPad.Core.Protocol;

namespace NextPad.Host.Services;

public sealed record AdbDeviceInfo(string Serial, string State, string Model, bool TunnelActive);

public sealed class AdbBridgeService
{
    private readonly Action<string> _log;
    private string? _adbPath;

    public AdbBridgeService(Action<string> log)
    {
        _log = log;
        _adbPath = LocateAdbExecutable();
    }

    public string? AdbPath => _adbPath;
    public bool IsAdbAvailable => !string.IsNullOrEmpty(_adbPath);

    public string? LocateAdbExecutable()
    {
        var candidates = new List<string>
        {
            Path.Combine(AppContext.BaseDirectory, "platform-tools", "adb.exe"),
            Path.Combine(AppContext.BaseDirectory, "adb.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Android", "Sdk", "platform-tools", "adb.exe"),
            @"C:\Android\platform-tools\adb.exe"
        };

        var androidHome = Environment.GetEnvironmentVariable("ANDROID_HOME");
        if (!string.IsNullOrWhiteSpace(androidHome))
            candidates.Insert(0, Path.Combine(androidHome, "platform-tools", "adb.exe"));

        foreach (var path in candidates)
        {
            if (File.Exists(path)) return path;
        }

        // Check PATH
        var pathVar = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        foreach (var dir in pathVar.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var full = Path.Combine(dir.Trim(), "adb.exe");
            if (File.Exists(full)) return full;
        }

        return null;
    }

    public async Task<List<AdbDeviceInfo>> ScanAndConfigureUsbTunnelsAsync(int tcpPort = ProtocolConstants.DefaultTcpPort, CancellationToken ct = default)
    {
        _adbPath ??= LocateAdbExecutable();
        var results = new List<AdbDeviceInfo>();
        if (string.IsNullOrEmpty(_adbPath))
            return results;

        var output = await RunAdbAsync("devices -l", ct).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(output)) return results;

        var lines = output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries);
        foreach (var rawLine in lines.Skip(1))
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('*')) continue;

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) continue;

            var serial = parts[0];
            var state = parts[1];
            var model = parts.FirstOrDefault(p => p.StartsWith("model:", StringComparison.OrdinalIgnoreCase))?
                .Substring("model:".Length).Replace('_', ' ') ?? serial;

            var tunnelActive = false;
            if (state.Equals("device", StringComparison.OrdinalIgnoreCase))
            {
                var rev = await RunAdbAsync($"-s {serial} reverse tcp:{tcpPort} tcp:{tcpPort}", ct).ConfigureAwait(false);
                tunnelActive = rev is not null && !rev.Contains("error:", StringComparison.OrdinalIgnoreCase);
                if (tunnelActive)
                    _log($"[USB/ADB] Tunnel ready for {model} ({serial}) on localhost:{tcpPort}");
            }
            else if (state.Equals("unauthorized", StringComparison.OrdinalIgnoreCase))
            {
                _log($"[USB/ADB] Device {serial} is unauthorized — accept the USB Debugging prompt on Android.");
            }

            results.Add(new AdbDeviceInfo(serial, state, model, tunnelActive));
        }

        return results;
    }

    private async Task<string?> RunAdbAsync(string arguments, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(_adbPath)) return null;
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = _adbPath,
                Arguments = arguments,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null) return null;

            var stdoutTask = proc.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = proc.StandardError.ReadToEndAsync(ct);
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            var stdout = await stdoutTask.ConfigureAwait(false);
            var stderr = await stderrTask.ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(stdout) ? stderr : stdout;
        }
        catch (Exception ex)
        {
            _log($"[USB/ADB] Command failed: {ex.Message}");
            return null;
        }
    }
}
