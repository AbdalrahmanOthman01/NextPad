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
        var isDark = preference switch
        {
            ThemePreference.Dark => true,
            ThemePreference.Light => false,
            _ => IsWindowsDarkMode()
        };

        var uri = new Uri(isDark ? "Themes/DarkTheme.xaml" : "Themes/LightTheme.xaml", UriKind.Relative);
        var dict = new ResourceDictionary { Source = uri };

        if (Current?.Resources.MergedDictionaries is { } merged)
        {
            merged.Clear();
            merged.Add(dict);
        }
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
