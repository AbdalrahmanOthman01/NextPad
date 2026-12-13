using System.Windows;
using Microsoft.Win32;
using NextPad.Core.Models;
using NextPad.Host.Services;
using NextPad.Host.UI;

namespace NextPad.Host;

public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // Handle UAC-elevated silent helper modes without spawning the desktop UI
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

        base.OnStartup(e);
        var mainWindow = new MainWindow();
        MainWindow = mainWindow;
        mainWindow.Show();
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
}
