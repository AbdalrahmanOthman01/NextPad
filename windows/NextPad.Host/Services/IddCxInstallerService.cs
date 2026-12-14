using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using NextPad.Core.Protocol;
using NextPad.Core.Updates;

namespace NextPad.Host.Services;

public sealed record IddCxInstallResult(bool Succeeded, string Message, bool RebootRecommended = false);

public sealed class IddCxInstallerService : IDisposable
{
    public const string DefaultInstallDir = @"C:\VirtualDisplayDriver";
    private const string DefaultHardwareId = @"Root\MttVDD";
    private static readonly Guid DisplayClassGuid = new("4d36e968-e325-11ce-bfc1-08002be10318");

    private readonly HttpClient _http;
    private readonly Action<string> _log;

    public IddCxInstallerService(Action<string> log)
    {
        _log = log;
        _http = new HttpClient { Timeout = TimeSpan.FromSeconds(25) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"NextPad-Windows/{ProtocolConstants.AppVersion}");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
    }

    /// <summary>
    /// Searches for a locally bundled / offline IddCx driver package before attempting any download.
    /// </summary>
    public string? FindLocalOfflineDriverPackage()
    {
        var baseDir = AppContext.BaseDirectory;
        var candidates = new[]
        {
            Path.Combine(baseDir, "vdd-driver"),
            Path.Combine(baseDir, "driver", "NextPadIdd"),
            DefaultInstallDir,
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "NextPad", "IddCx")
        };

        foreach (var dir in candidates)
        {
            if (!Directory.Exists(dir)) continue;
            if (File.Exists(Path.Combine(dir, "MttVDD.inf")) && File.Exists(Path.Combine(dir, "MttVDD.dll")))
                return dir;
            if (File.Exists(Path.Combine(dir, "NextPadIdd.inf")) && File.Exists(Path.Combine(dir, "NextPadIdd.dll")))
                return dir;
        }

        return null;
    }

    /// <summary>
    /// Prepares driver files in a staging directory (uses local offline files if found, otherwise downloads
    /// the SignPath-signed VirtualDrivers IddCx Driver-Only zip from GitHub Releases).
    /// </summary>
    public async Task<string> PrepareDriverFilesAsync(IProgress<string>? status = null, CancellationToken ct = default)
    {
        var local = FindLocalOfflineDriverPackage();
        if (!string.IsNullOrEmpty(local))
        {
            status?.Report($"Found local offline IddCx package in {local}");
            _log($"[IddCx] Using local offline driver package: {local}");
            return local;
        }

        status?.Report("Fetching signed Virtual Display Driver (IddCx) release from GitHub...");
        using var resp = await _http.GetAsync(IddCxLogic.VirtualDriversLatestReleaseApi, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        var json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        var isArm64 = RuntimeInformation.OSArchitecture == Architecture.Arm64;
        var asset = IddCxLogic.ParseLatestDriverZipAsset(json, isArm64)
            ?? throw new InvalidOperationException("No compatible signed IddCx driver-only zip found in latest release.");

        if (!IddCxLogic.IsTrustedDriverUrl(asset.DownloadUrl))
            throw new InvalidOperationException("Driver URL failed HTTPS GitHub trust verification.");

        var stageDir = Path.Combine(Path.GetTempPath(), "NextPadIddCxStage");
        if (Directory.Exists(stageDir)) Directory.Delete(stageDir, recursive: true);
        Directory.CreateDirectory(stageDir);

        var zipPath = Path.Combine(stageDir, asset.AssetName);
        status?.Report($"Downloading {asset.AssetName} ({asset.TagName})...");
        _log($"[IddCx] Downloading {asset.AssetName} ({asset.SizeBytes} bytes)...");

        using (var dlResp = await _http.GetAsync(asset.DownloadUrl, ct).ConfigureAwait(false))
        {
            dlResp.EnsureSuccessStatusCode();
            await using var fs = File.Create(zipPath);
            await dlResp.Content.CopyToAsync(fs, ct).ConfigureAwait(false);
        }

        // Verify ZIP magic bytes ("PK")
        var magic = new byte[2];
        await using (var check = File.OpenRead(zipPath))
        {
            if (await check.ReadAsync(magic, ct).ConfigureAwait(false) < 2 || magic[0] != 0x50 || magic[1] != 0x4B)
                throw new InvalidDataException("Downloaded driver archive is not a valid ZIP file.");
        }

        var extractDir = Path.Combine(stageDir, "extracted");
        ZipFile.ExtractToDirectory(zipPath, extractDir, overwriteFiles: true);
        File.Delete(zipPath);

        if (!File.Exists(Path.Combine(extractDir, "MttVDD.inf")) ||
            !File.Exists(Path.Combine(extractDir, "MttVDD.dll")))
        {
            throw new InvalidDataException("Extracted IddCx archive is missing MttVDD.inf or MttVDD.dll.");
        }

        status?.Report($"Downloaded and verified IddCx driver ({asset.TagName}).");
        return extractDir;
    }

    /// <summary>
    /// Launches NextPad.exe with Windows UAC elevation in --install-iddcx mode so the driver is installed
    /// cleanly using official Windows SetupAPI + pnputil without bypassing OS security.
    /// </summary>
    public async Task<IddCxInstallResult> InstallWithUacAsync(IProgress<string>? status = null, CancellationToken ct = default)
    {
        try
        {
            var sourceDir = await PrepareDriverFilesAsync(status, ct).ConfigureAwait(false);
            var exePath = Environment.ProcessPath
                ?? throw new InvalidOperationException("Cannot locate NextPad.exe path.");

            status?.Report("Requesting Windows Administrator (UAC) approval to install IddCx driver...");
            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = $"--install-iddcx \"{sourceDir}\"",
                UseShellExecute = true,
                Verb = "runas"
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return new IddCxInstallResult(false, "Failed to start elevated driver installer.");

            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return proc.ExitCode switch
            {
                0 => new IddCxInstallResult(true, "IddCx Virtual Display Driver installed successfully!"),
                3010 => new IddCxInstallResult(true, "IddCx Virtual Display Driver installed (restart Windows to finish activation).", RebootRecommended: true),
                _ => new IddCxInstallResult(false, $"Driver installer exited with code {proc.ExitCode}. Check logs or run install-driver.ps1 as Administrator.")
            };
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new IddCxInstallResult(false, "Administrator (UAC) prompt was canceled by user. Screen Mirroring remains available.");
        }
        catch (Exception ex)
        {
            _log($"[IddCx] Install failed: {ex.Message}");
            return new IddCxInstallResult(false, $"IddCx installation failed: {ex.Message}");
        }
    }

    public async Task<IddCxInstallResult> UninstallWithUacAsync(CancellationToken ct = default)
    {
        try
        {
            var exePath = Environment.ProcessPath
                ?? throw new InvalidOperationException("Cannot locate NextPad.exe path.");

            var psi = new ProcessStartInfo
            {
                FileName = exePath,
                Arguments = "--uninstall-iddcx",
                UseShellExecute = true,
                Verb = "runas"
            };

            using var proc = Process.Start(psi);
            if (proc is null)
                return new IddCxInstallResult(false, "Failed to start elevated driver uninstaller.");

            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return proc.ExitCode == 0
                ? new IddCxInstallResult(true, "IddCx Virtual Display Driver uninstalled cleanly.")
                : new IddCxInstallResult(false, $"Uninstaller exited with code {proc.ExitCode}.");
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            return new IddCxInstallResult(false, "Administrator (UAC) prompt was canceled.");
        }
        catch (Exception ex)
        {
            return new IddCxInstallResult(false, $"Uninstall error: {ex.Message}");
        }
    }

    /// <summary>
    /// Returns true if the current NextPad.exe process already holds Windows Administrator privileges.
    /// </summary>
    public static bool IsRunningAsAdministrator()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            var principal = new WindowsPrincipal(identity);
            return principal.IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// Queries Windows PnP display devices (works without elevation) and returns the Virtual Display Driver
    /// by MTT (MikeTheTech) device node if installed.
    /// </summary>
    public static VddDeviceInfo? QueryMttVddDevice()
    {
        try
        {
            var output = RunProcessCapture("pnputil.exe", "/enum-devices /class Display");
            return IddCxLogic.FindMttVddDevice(output);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Enables or disables the installed Virtual Display Driver by MTT asynchronously.
    /// Runs silently in-process if already elevated, or elevates via `--enable-vdd` / `--disable-vdd` ONLY
    /// when a state change is actually needed.
    /// </summary>
    public Task<IddCxInstallResult> SetVddEnabledAsync(bool enable, CancellationToken ct = default)
        => Task.Run(() => SetVddEnabledSync(enable), ct);

    /// <summary>
    /// Synchronous variant used on startup & clean application shutdown so the MTT Virtual Display Driver
    /// finishes disabling before NextPad.exe exits.
    /// </summary>
    public IddCxInstallResult SetVddEnabledSync(bool enable)
    {
        var dev = QueryMttVddDevice();
        if (dev is null)
            return new IddCxInstallResult(false, "Virtual Display Driver by MTT is not installed.");

        if (enable && dev.IsEnabled)
            return new IddCxInstallResult(true, $"Virtual Display Driver ({dev.InstanceId}) is already active.");

        if (!enable && !dev.IsEnabled)
            return new IddCxInstallResult(true, $"Virtual Display Driver ({dev.InstanceId}) is already disabled.");

        var verbLabel = enable ? "enable" : "disable";
        try
        {
            int exitCode;
            if (IsRunningAsAdministrator())
            {
                exitCode = RunElevatedSetVddState(enable);
            }
            else
            {
                var exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath))
                    return new IddCxInstallResult(false, "Cannot locate NextPad.exe path.");

                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = enable ? "--enable-vdd" : "--disable-vdd",
                    UseShellExecute = true,
                    Verb = "runas"
                };

                using var proc = Process.Start(psi);
                if (proc is null)
                    return new IddCxInstallResult(false, $"Failed to launch elevated helper to {verbLabel} MTT VDD.");

                proc.WaitForExit(12000);
                exitCode = proc.HasExited ? proc.ExitCode : -1;
            }

            if (exitCode == 0 || exitCode == 3010)
            {
                var msg = enable
                    ? "Virtual Display Driver by MTT enabled and ready."
                    : "Virtual Display Driver by MTT disabled cleanly.";
                _log($"[VDD] {msg}");
                return new IddCxInstallResult(true, msg);
            }

            var err = $"Could not {verbLabel} Virtual Display Driver by MTT (exit code {exitCode}).";
            _log($"[VDD] {err}");
            return new IddCxInstallResult(false, err);
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
        {
            var msg = $"Administrator (UAC) approval canceled — Virtual Display Driver was not {verbLabel}d.";
            _log($"[VDD] {msg}");
            return new IddCxInstallResult(false, msg);
        }
        catch (Exception ex)
        {
            var msg = $"Failed to {verbLabel} MTT Virtual Display Driver: {ex.Message}";
            _log($"[VDD] {msg}");
            return new IddCxInstallResult(false, msg);
        }
    }

    /// <summary>
    /// Runs inside the elevated `--enable-vdd` or `--disable-vdd` helper process (or directly when elevated).
    /// Uses official Windows `pnputil.exe /enable-device` and `/disable-device` strictly targeting the
    /// MikeTheTech / NextPadIdd virtual display Instance ID.
    /// </summary>
    public static int RunElevatedSetVddState(bool enable)
    {
        try
        {
            var dev = QueryMttVddDevice();
            if (dev is null) return 2;
            if (enable && dev.IsEnabled) return 0;
            if (!enable && !dev.IsEnabled) return 0;

            var flag = enable ? "/enable-device" : "/disable-device";
            var exitCode = RunProcess("pnputil.exe", $"{flag} \"{dev.InstanceId}\"");
            return exitCode == 3010 ? 0 : exitCode;
        }
        catch
        {
            return 1;
        }
    }

    /// <summary>
    /// Runs inside the elevated `--install-iddcx <sourceDir>` helper process.
    /// Copies files to C:\VirtualDisplayDriver, stages driver via pnputil, registers Root\MttVDD if absent,
    /// and binds the signed driver using Windows SetupAPI + NewDev.
    /// </summary>
    public static int RunElevatedInstall(string sourceDir)
    {
        try
        {
            if (!Directory.Exists(sourceDir)) return 2;

            var isMtt = File.Exists(Path.Combine(sourceDir, "MttVDD.inf"));
            var infName = isMtt ? "MttVDD.inf" : "NextPadIdd.inf";
            var hwId = isMtt ? DefaultHardwareId : @"Root\NextPadIdd";

            // Copy package to C:\VirtualDisplayDriver so MttVDD.dll finds vdd_settings.xml cleanly
            var targetDir = DefaultInstallDir;
            Directory.CreateDirectory(targetDir);
            if (!Path.GetFullPath(sourceDir).Equals(Path.GetFullPath(targetDir), StringComparison.OrdinalIgnoreCase))
            {
                foreach (var file in Directory.GetFiles(sourceDir))
                {
                    var dest = Path.Combine(targetDir, Path.GetFileName(file));
                    // Preserve user-customized vdd_settings.xml if already present
                    if (Path.GetFileName(file).Equals("vdd_settings.xml", StringComparison.OrdinalIgnoreCase) && File.Exists(dest))
                        continue;
                    File.Copy(file, dest, overwrite: true);
                }
            }

            var infPath = Path.Combine(targetDir, infName);
            if (!File.Exists(infPath)) return 3;

            // Step 1: Add driver package to Windows Driver Store
            var pnpExit = RunProcess("pnputil.exe", $"/add-driver \"{infPath}\" /install");
            if (pnpExit != 0 && pnpExit != 259 && pnpExit != 3010)
            {
                // 259 = ERROR_NO_MORE_ITEMS (added to store, no existing device node yet)
                return pnpExit;
            }

            // Step 2: Ensure root-enumerated virtual display device exists & bind driver
            var rebootRequired = false;
            if (!IsDeviceNodePresent(hwId))
            {
                CreateRootDeviceNode(hwId);
            }

            var updated = UpdateDriverForPlugAndPlayDevicesW(
                IntPtr.Zero,
                hwId,
                infPath,
                INSTALLFLAG_FORCE,
                out rebootRequired);

            if (!updated)
            {
                // Re-try pnputil scan as fallback
                RunProcess("pnputil.exe", "/scan-devices");
            }

            return rebootRequired ? 3010 : 0;
        }
        catch
        {
            return 1;
        }
    }

    /// <summary>
    /// Runs inside the elevated `--uninstall-iddcx` helper process.
    /// Removes Root\MttVDD / Root\NextPadIdd device nodes and deletes driver packages from Driver Store.
    /// </summary>
    public static int RunElevatedUninstall()
    {
        try
        {
            RemoveDeviceNodesByHardwareId(DefaultHardwareId);
            RemoveDeviceNodesByHardwareId(@"Root\NextPadIdd");

            var output = RunProcessCapture("pnputil.exe", "/enum-drivers");
            string? currentOem = null;
            foreach (var raw in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
            {
                var line = raw.Trim();
                if (line.StartsWith("Published Name", StringComparison.OrdinalIgnoreCase))
                {
                    var idx = line.IndexOf(':');
                    if (idx >= 0) currentOem = line[(idx + 1)..].Trim();
                }
                else if (line.StartsWith("Original Name", StringComparison.OrdinalIgnoreCase) && currentOem is not null)
                {
                    if (line.Contains("mttvdd.inf", StringComparison.OrdinalIgnoreCase) ||
                        line.Contains("nextpadidd.inf", StringComparison.OrdinalIgnoreCase))
                    {
                        RunProcess("pnputil.exe", $"/delete-driver {currentOem} /uninstall /force");
                    }
                    currentOem = null;
                }
            }
            return 0;
        }
        catch
        {
            return 1;
        }
    }

    private static bool IsDeviceNodePresent(string hwId)
    {
        var output = RunProcessCapture("pnputil.exe", "/enum-devices /class Display");
        return output.Contains(hwId, StringComparison.OrdinalIgnoreCase) ||
               output.Contains("MttVDD", StringComparison.OrdinalIgnoreCase) ||
               output.Contains("Virtual Display Driver", StringComparison.OrdinalIgnoreCase);
    }

    private static void CreateRootDeviceNode(string hwId)
    {
        var guid = DisplayClassGuid;
        var devInfoSet = SetupDiCreateDeviceInfoList(ref guid, IntPtr.Zero);
        if (devInfoSet == IntPtr.Zero || devInfoSet == new IntPtr(-1))
            return;

        try
        {
            var devInfoData = new SP_DEVINFO_DATA { cbSize = (uint)Marshal.SizeOf<SP_DEVINFO_DATA>() };
            if (!SetupDiCreateDeviceInfoW(devInfoSet, "Display", ref guid, "NEXTPAD Virtual Display", IntPtr.Zero, DICD_GENERATE_ID, ref devInfoData))
                return;

            // REG_MULTI_SZ requires double null terminator
            var hwBytes = Encoding.Unicode.GetBytes(hwId + "\0\0");
            if (!SetupDiSetDeviceRegistryPropertyW(devInfoSet, ref devInfoData, SPDRP_HARDWAREID, hwBytes, (uint)hwBytes.Length))
                return;

            SetupDiCallClassInstaller(DIF_REGISTERDEVICE, devInfoSet, ref devInfoData);
        }
        finally
        {
            SetupDiDestroyDeviceInfoList(devInfoSet);
        }
    }

    private static void RemoveDeviceNodesByHardwareId(string hwId)
    {
        var output = RunProcessCapture("pnputil.exe", "/enum-devices /class Display");
        foreach (var raw in output.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = raw.Trim();
            if (line.StartsWith("Instance ID", StringComparison.OrdinalIgnoreCase) &&
                line.Contains(hwId.Replace(@"\", @"\\"), StringComparison.OrdinalIgnoreCase) ||
                (line.StartsWith("Instance ID", StringComparison.OrdinalIgnoreCase) &&
                 line.Contains(hwId, StringComparison.OrdinalIgnoreCase)))
            {
                var idx = line.IndexOf(':');
                if (idx >= 0)
                {
                    var instanceId = line[(idx + 1)..].Trim();
                    RunProcess("pnputil.exe", $"/remove-device \"{instanceId}\"");
                }
            }
        }
    }

    private static int RunProcess(string file, string args)
    {
        using var p = Process.Start(new ProcessStartInfo
        {
            FileName = file,
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true
        });
        p?.WaitForExit(30000);
        return p?.ExitCode ?? -1;
    }

    private static string RunProcessCapture(string file, string args)
    {
        using var p = Process.Start(new ProcessStartInfo
        {
            FileName = file,
            Arguments = args,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true
        });
        if (p is null) return string.Empty;
        var text = p.StandardOutput.ReadToEnd();
        p.WaitForExit(15000);
        return text;
    }

    public void Dispose() => _http.Dispose();

    private const uint DICD_GENERATE_ID = 0x00000001;
    private const uint SPDRP_HARDWAREID = 0x00000001;
    private const uint DIF_REGISTERDEVICE = 0x00000019;
    private const uint INSTALLFLAG_FORCE = 0x00000001;

    [StructLayout(LayoutKind.Sequential)]
    private struct SP_DEVINFO_DATA
    {
        public uint cbSize;
        public Guid ClassGuid;
        public uint DevInst;
        public IntPtr Reserved;
    }

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid classGuid, IntPtr hwndParent);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiCreateDeviceInfoW(
        IntPtr deviceInfoSet,
        string deviceName,
        ref Guid classGuid,
        string deviceDescription,
        IntPtr hwndParent,
        uint creationFlags,
        ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool SetupDiSetDeviceRegistryPropertyW(
        IntPtr deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData,
        uint property,
        byte[] propertyBuffer,
        uint propertyBufferSize);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiCallClassInstaller(
        uint installFunction,
        IntPtr deviceInfoSet,
        ref SP_DEVINFO_DATA deviceInfoData);

    [DllImport("setupapi.dll", SetLastError = true)]
    private static extern bool SetupDiDestroyDeviceInfoList(IntPtr deviceInfoSet);

    [DllImport("newdev.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool UpdateDriverForPlugAndPlayDevicesW(
        IntPtr hwndParent,
        string hardwareId,
        string fullInfPath,
        uint installFlags,
        out bool bRebootRequired);
}
