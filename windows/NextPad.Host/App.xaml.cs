using System.Threading;
using System.Windows;
using Microsoft.Win32;
using NextPad.Core.Models;
using NextPad.Host.Services;
using NextPad.Host.UI;

namespace NextPad.Host;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = "Local\\NEXTPAD_WINDOWS_HOST_SINGLE_INSTANCE";
    private const string ShowWindowEventName = "Local\\NEXTPAD_WINDOWS_HOST_SHOW_EVENT";

    private Mutex? _instanceMutex;
    private EventWaitHandle? _showEvent;
    private CancellationTokenSource? _showListenerCts;

    protected override void OnStartup(StartupEventArgs e)
    {
        // Handle UAC-elevated silent helper modes without spawning the desktop UI or competing with the mutex
        if (e.Args.Length >= 2 && e.Args[0].Equals("--install-iddcx", StringComparison.OrdinalIgnoreCase))
        {
            var code = IddCxInstallerService.RunElevatedInstall(e.Args[1]);
            Shutdown(code);
            return;
        }

        if (e.Args.Length >= 1 && e.Args[0].Equals("--uninstall-iddcx", StringComparison.OrdinalIgnoreCase))
        {
            var code = IddCxInstallerService.RunElevatedUninstall();
            Shutdown(code);
            return;
        }

        if (e.Args.Length >= 1 && e.Args[0].Equals("--enable-vdd", StringComparison.OrdinalIgnoreCase))
        {
            var code = IddCxInstallerService.RunElevatedSetVddState(enable: true);
            Shutdown(code);
            return;
        }

        if (e.Args.Length >= 1 && e.Args[0].Equals("--disable-vdd", StringComparison.OrdinalIgnoreCase))
        {
            var code = IddCxInstallerService.RunElevatedSetVddState(enable: false);
            Shutdown(code);
            return;
        }

        // Single-instance guard: if NEXTPAD is already running in the System Tray, wake it up instead of opening a duplicate
        _instanceMutex = new Mutex(initiallyOwned: true, name: SingleInstanceMutexName, out var createdNew);
        if (!createdNew)
        {
            try
            {
                using var existingEvent = EventWaitHandle.OpenExisting(ShowWindowEventName);
                existingEvent.Set();
            }
            catch
            {
                // Ignore if signal handle is unavailable
            }
            Shutdown(0);
            return;
        }

        base.OnStartup(e);
        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        var startMinimized = e.Args.Any(a => a.Equals("--minimized", StringComparison.OrdinalIgnoreCase));
        var mainWindow = new MainWindow(startMinimized);
        MainWindow = mainWindow;

        SessionEnding += (_, _) => mainWindow.HandleSystemSessionEnding();
        StartShowSignalListener(mainWindow);

        if (!startMinimized)
        {
            mainWindow.Show();
        }
    }

    private void StartShowSignalListener(MainWindow window)
    {
        _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ShowWindowEventName);
        _showListenerCts = new CancellationTokenSource();
        var ct = _showListenerCts.Token;

        Task.Run(() =>
        {
            var handles = new WaitHandle[] { _showEvent, ct.WaitHandle };
            while (!ct.IsCancellationRequested)
            {
                var signaled = WaitHandle.WaitAny(handles);
                if (signaled == 0)
                {
                    Dispatcher.BeginInvoke(window.RestoreFromTray);
                }
                else
                {
                    break;
                }
            }
        }, ct);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _showListenerCts?.Cancel(); } catch { }
        try { _showEvent?.Dispose(); } catch { }
        try { _instanceMutex?.ReleaseMutex(); } catch { }
        try { _instanceMutex?.Dispose(); } catch { }
        base.OnExit(e);
    }

    public static void ApplyTheme(ThemePreference preference)
    {
        ApplyAppearance(new AppSettings { Theme = preference }, Current?.MainWindow);
    }

    public static void ApplyAppearance(AppSettings settings, Window? window = null)
    {
        var isDark = settings.Theme switch
        {
            ThemePreference.Dark => true,
            ThemePreference.Light => false,
            _ => IsWindowsDarkMode()
        };

        var (accentHex, accentHoverHex) = settings.Accent switch
        {
            UiAccentPreference.AppleIndigo => (isDark ? "#6366F1" : "#4F46E5", isDark ? "#4F46E5" : "#4338CA"),
            UiAccentPreference.EmeraldMint => (isDark ? "#10B981" : "#059669", isDark ? "#059669" : "#047857"),
            UiAccentPreference.RoseCoral => (isDark ? "#F43F5E" : "#E11D48", isDark ? "#E11D48" : "#BE123C"),
            UiAccentPreference.AmberGold => (isDark ? "#F59E0B" : "#D97706", isDark ? "#D97706" : "#B45309"),
            UiAccentPreference.VioletOrchid => (isDark ? "#A855F7" : "#9333EA", isDark ? "#9333EA" : "#7E22CE"),
            _ => (isDark ? "#3B82F6" : "#2563EB", isDark ? "#2563EB" : "#1D4ED8")
        };

        var accentColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(accentHex);
        var accentHoverColor = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(accentHoverHex);
        var accentSoftColor = System.Windows.Media.Color.FromArgb(isDark ? (byte)0x30 : (byte)0x22, accentColor.R, accentColor.G, accentColor.B);

        var isGlass = settings.UiStyle == UiStylePreference.AppleGlass;
        var isElevated = settings.UiStyle == UiStylePreference.Elevated;

        var dict = new ResourceDictionary();
        if (isDark)
        {
            dict["AppBackgroundBrush"] = isGlass
                ? CreateGlassBackdropBrush(isDark: true, accentColor)
                : MakeBrush(isElevated ? "#070B14" : "#0B1120");
            dict["SidebarBackgroundBrush"] = MakeBrush(isGlass ? "#A60F172A" : isElevated ? "#0E1525" : "#111827");
            dict["CardBackgroundBrush"] = MakeBrush(isGlass ? "#A817253B" : isElevated ? "#162033" : "#141D2E");
            dict["PopupBackgroundBrush"] = MakeBrush("#162032");
            dict["SurfaceAltBrush"] = MakeBrush(isGlass ? "#881E2D45" : "#1E293B");
            dict["BorderSubtleBrush"] = MakeBrush(isGlass ? "#3DFFFFFF" : isElevated ? "#384B66" : "#263348");
            dict["TextPrimaryBrush"] = MakeBrush("#F8FAFC");
            dict["TextSecondaryBrush"] = MakeBrush("#94A3B8");
            dict["SuccessBrush"] = MakeBrush("#10B981");
            dict["WarningBrush"] = MakeBrush("#F59E0B");
            dict["DangerBrush"] = MakeBrush("#EF4444");
        }
        else
        {
            dict["AppBackgroundBrush"] = isGlass
                ? CreateGlassBackdropBrush(isDark: false, accentColor)
                : MakeBrush(isElevated ? "#E9EFF8" : "#F4F6FA");
            dict["SidebarBackgroundBrush"] = MakeBrush(isGlass ? "#B8FFFFFF" : "#FFFFFF");
            dict["CardBackgroundBrush"] = MakeBrush(isGlass ? "#C8FFFFFF" : "#FFFFFF");
            dict["PopupBackgroundBrush"] = MakeBrush("#FFFFFF");
            dict["SurfaceAltBrush"] = MakeBrush(isGlass ? "#99E2E8F0" : "#EEF2F8");
            dict["BorderSubtleBrush"] = MakeBrush(isGlass ? "#B8FFFFFF" : isElevated ? "#CBD5E1" : "#DCE4F0");
            dict["TextPrimaryBrush"] = MakeBrush("#0F172A");
            dict["TextSecondaryBrush"] = MakeBrush("#475569");
            dict["SuccessBrush"] = MakeBrush("#059669");
            dict["WarningBrush"] = MakeBrush("#D97706");
            dict["DangerBrush"] = MakeBrush("#DC2626");
        }

        dict["AccentBrush"] = new System.Windows.Media.SolidColorBrush(accentColor);
        dict["AccentHoverBrush"] = new System.Windows.Media.SolidColorBrush(accentHoverColor);
        dict["AccentSoftBrush"] = new System.Windows.Media.SolidColorBrush(accentSoftColor);
        dict["AccentTextBrush"] = MakeBrush("#FFFFFF");

        var (cardRadius, ctrlRadius) = settings.CornerStyle switch
        {
            UiCornerPreference.Sharp => (8.0, 6.0),
            UiCornerPreference.Pill => (22.0, 16.0),
            _ => (15.0, 10.0)
        };
        dict["CardCornerRadius"] = new CornerRadius(cardRadius);
        dict["ControlCornerRadius"] = new CornerRadius(ctrlRadius);

        var pad = settings.Density switch
        {
            UiDensityPreference.Compact => 14.0,
            UiDensityPreference.Spacious => 24.0,
            _ => 18.0
        };
        dict["CardPadding"] = new Thickness(pad);

        if (Current?.Resources.MergedDictionaries is { } merged)
        {
            merged.Clear();
            merged.Add(dict);
            merged.Add(new ResourceDictionary { Source = new Uri("Themes/ControlStyles.xaml", UriKind.Relative) });
        }

        if (window is not null)
        {
            WindowBackdropHelper.ApplyToWindow(window, isDark, settings.UiStyle);
        }
    }

    private static System.Windows.Media.SolidColorBrush MakeBrush(string hex)
    {
        var c = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);
        var b = new System.Windows.Media.SolidColorBrush(c);
        b.Freeze();
        return b;
    }

    private static System.Windows.Media.Brush CreateGlassBackdropBrush(bool isDark, System.Windows.Media.Color accent)
    {
        // Subtle Apple Liquid Glass atmospheric gradient that complements native Acrylic/Mica
        var topTint = isDark
            ? System.Windows.Media.Color.FromArgb(0xFF, (byte)(12 + accent.R / 10), (byte)(18 + accent.G / 10), (byte)(34 + accent.B / 8))
            : System.Windows.Media.Color.FromArgb(0xFF, (byte)(232 + accent.R / 24), (byte)(238 + accent.G / 24), (byte)(248 + accent.B / 32));
        var bottomTint = isDark
            ? System.Windows.Media.Color.FromRgb(8, 13, 25)
            : System.Windows.Media.Color.FromRgb(236, 242, 250);

        var brush = new System.Windows.Media.LinearGradientBrush(topTint, bottomTint, new System.Windows.Point(0, 0), new System.Windows.Point(1, 1));
        brush.Freeze();
        return brush;
    }

    public static bool IsWindowsDarkMode()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            var val = key?.GetValue("AppsUseLightTheme");
            return val is int i && i == 0;
        }
        catch
        {
            return true;
        }
    }

    public static void SetStartWithWindows(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", writable: true);
            if (key is null) return;
            if (enabled)
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrWhiteSpace(exe))
                    key.SetValue("NEXTPAD", $"\"{exe}\" --minimized");
            }
            else
            {
                key.DeleteValue("NEXTPAD", throwOnMissingValue: false);
            }
        }
        catch
        {
            // Non-fatal if restricted by enterprise policy
        }
    }
}
