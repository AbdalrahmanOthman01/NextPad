using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using NextPad.Core.Protocol;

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
            var hasGenericIdd = output.Contains("iddsample", StringComparison.OrdinalIgnoreCase) ||
                                output.Contains("mttvdd", StringComparison.OrdinalIgnoreCase) ||
                                output.Contains("virtual display", StringComparison.OrdinalIgnoreCase);

            var monitors = EnumerateMonitors();
            var hasMultiMonitor = monitors.Count > 1;

            if (hasNextPadIdd || hasGenericIdd)
            {
                var label = hasNextPadIdd ? "NextPadIdd (IddCx) installed" : "Compatible IddCx Virtual Display Driver detected";
                return new VirtualDisplayStatusInfo(
                    true,
                    hasMultiMonitor,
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
                    ? $"No IddCx driver installed ({monitors.Count} physical displays available for mirroring/extending)."
                    : "No IddCx Virtual Display Driver installed (Screen Mirroring active).",
                "Screen Mirroring works out of the box. For a virtual extended monitor, install the IddCx driver using driver/NextPadIdd/scripts/install-driver.ps1 (see docs/DRIVER_GUIDE.md)."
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
