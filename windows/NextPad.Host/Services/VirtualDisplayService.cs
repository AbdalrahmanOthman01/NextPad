using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NextPad.Core.Protocol;
using NextPad.Core.Updates;

namespace NextPad.Host.Services;

public sealed record VirtualDisplayStatusInfo(
    bool DriverInstalled,
    bool VirtualMonitorActive,
    string DriverSummary,
    string Recommendation
);

public sealed class VirtualDisplayService
{
    private const int ENUM_CURRENT_SETTINGS = -1;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DEVMODE
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmDeviceName;
        public short dmSpecVersion;
        public short dmDriverVersion;
        public short dmSize;
        public short dmDriverExtra;
        public int dmFields;
        public int dmPositionX;
        public int dmPositionY;
        public int dmDisplayOrientation;
        public int dmDisplayFixedOutput;
        public short dmColor;
        public short dmDuplex;
        public short dmYResolution;
        public short dmTTOption;
        public short dmCollate;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string dmFormName;
        public short dmLogPixels;
        public int dmBitsPerPel;
        public int dmPelsWidth;
        public int dmPelsHeight;
        public int dmDisplayFlags;
        public int dmDisplayFrequency;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string? lpszDeviceName, int iModeNum, ref DEVMODE lpDevMode);

    private const uint SDC_TOPOLOGY_CLONE = 0x00000002;
    private const uint SDC_TOPOLOGY_EXTEND = 0x00000004;
    private const uint SDC_APPLY = 0x00000080;

    [DllImport("user32.dll")]
    private static extern int SetDisplayConfig(
        uint numPathArrayElements,
        IntPtr pathArray,
        uint numModeInfoArrayElements,
        IntPtr modeInfoArray,
        uint flags);

    public bool ApplyExtendedDesktopTopology()
    {
        try
        {
            var res = SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, SDC_TOPOLOGY_EXTEND | SDC_APPLY);
            if (res == 0) return true;
        }
        catch { }

        try
        {
            using var proc = Process.Start(new ProcessStartInfo
            {
                FileName = "DisplaySwitch.exe",
                Arguments = "/extend",
                UseShellExecute = false,
                CreateNoWindow = true
            });
            proc?.WaitForExit(3000);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public bool ApplyCloneMirrorTopology()
    {
        try
        {
            var res = SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, SDC_TOPOLOGY_CLONE | SDC_APPLY);
            if (res == 0) return true;
        }
        catch { }
        return false;
    }

    /// <summary>
    /// Selects the best secondary/virtual display index when enabling Second Monitor mode.
    /// Prefers an IddCx virtual display first, then any non-primary display, or returns -1 if only 1 monitor exists.
    /// </summary>
    public int FindBestSecondaryMonitorIndex()
    {
        var monitors = EnumerateMonitors();
        if (monitors.Count <= 1) return -1;

        var virtualMon = monitors.FirstOrDefault(m => m.IsVirtual);
        if (virtualMon is not null) return virtualMon.Index;

        var nonPrimary = monitors.FirstOrDefault(m => !m.IsPrimary);
        return nonPrimary?.Index ?? 1;
    }

    public MonitorInfoDto? GetMonitor(int index)
    {
        var monitors = EnumerateMonitors();
        if (monitors.Count == 0) return null;
        return index >= 0 && index < monitors.Count ? monitors[index] : monitors[0];
    }

    public List<MonitorInfoDto> EnumerateMonitors()
    {
        var list = new List<MonitorInfoDto>();
        var screens = Screen.AllScreens;
        for (var i = 0; i < screens.Length; i++)
        {
            var s = screens[i];
            var dm = new DEVMODE { dmSize = (short)Marshal.SizeOf<DEVMODE>() };
            var hz = 60;
            if (EnumDisplaySettings(s.DeviceName, ENUM_CURRENT_SETTINGS, ref dm) && dm.dmDisplayFrequency > 0)
            {
                hz = dm.dmDisplayFrequency;
            }

            var isVirtual = s.DeviceName.Contains("IDD", StringComparison.OrdinalIgnoreCase) ||
                            s.DeviceName.Contains("VIRTUAL", StringComparison.OrdinalIgnoreCase);

            list.Add(new MonitorInfoDto(
                Index: i,
                Name: $"{(s.Primary ? "Primary" : $"Display {i + 1}")} ({s.Bounds.Width}x{s.Bounds.Height} @ {hz}Hz)",
                Left: s.Bounds.Left,
                Top: s.Bounds.Top,
                Width: s.Bounds.Width,
                Height: s.Bounds.Height,
                RefreshRateHz: hz,
                IsPrimary: s.Primary,
                IsVirtual: isVirtual
            ));
        }

        return list;
    }

    public VirtualDisplayStatusInfo CheckVirtualDisplayDriver()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "pnputil.exe",
                Arguments = "/enum-drivers",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            using var proc = Process.Start(psi);
            if (proc is null)
            {
                return new VirtualDisplayStatusInfo(
                    false,
                    false,
                    "Unable to query Windows driver store.",
                    "Run driver/NextPadIdd/scripts/install-driver.ps1 as Administrator to enable virtual extended displays."
                );
            }

            var output = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit(3000);

            var hasNextPadIdd = output.Contains("nextpadidd", StringComparison.OrdinalIgnoreCase);
            var hasGenericIdd = IddCxLogic.DetectIddCxInPnpOutput(output);

            // Also verify active Display PnP devices
            var devPsi = new ProcessStartInfo
            {
                FileName = "pnputil.exe",
                Arguments = "/enum-devices /class Display",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var hasActiveVddDevice = false;
            using (var devProc = Process.Start(devPsi))
            {
                if (devProc is not null)
                {
                    var devOut = devProc.StandardOutput.ReadToEnd();
                    devProc.WaitForExit(3000);
                    hasActiveVddDevice = IddCxLogic.DetectIddCxInPnpOutput(devOut) ||
                                         devOut.Contains("Virtual Display", StringComparison.OrdinalIgnoreCase);
                }
            }

            var monitors = EnumerateMonitors();
            var hasMultiMonitor = monitors.Count > 1;

            if (hasNextPadIdd || hasGenericIdd || hasActiveVddDevice)
            {
                var label = hasNextPadIdd
                    ? "NextPadIdd (IddCx) installed"
                    : "Virtual Display Driver (IddCx) installed";
                return new VirtualDisplayStatusInfo(
                    true,
                    hasMultiMonitor || hasActiveVddDevice,
                    label,
                    hasMultiMonitor
                        ? "Extended display ready — select your secondary display in the Display tab."
                        : "Driver installed. Enable the virtual display in Windows Settings > System > Display."
                );
            }

            return new VirtualDisplayStatusInfo(
                false,
                false,
                hasMultiMonitor
                    ? $"No IddCx driver installed ({monitors.Count} physical displays available)."
                    : "No IddCx Virtual Display Driver installed (Screen Mirroring active).",
                "Click 'Install IddCx Driver' to automatically install the signed Windows Virtual Display Driver."
            );
        }
        catch (Exception ex)
        {
            return new VirtualDisplayStatusInfo(
                false,
                false,
                $"Driver check skipped: {ex.Message}",
                "See docs/DRIVER_GUIDE.md for Windows Indirect Display Driver setup."
            );
        }
    }
}
