using System.Windows;
using Microsoft.Win32;
using NextPad.Core.Models;

namespace NextPad.Host;

public partial class App : System.Windows.Application
{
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
