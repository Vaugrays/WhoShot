using System;
using System.Linq;
using System.Windows;
using Microsoft.Win32;

namespace WhoShot.UI.Helpers;

/// <summary>
/// Manages runtime switching between Studio Dark, Light, and Windows System theme dictionaries.
/// </summary>
public static class ThemeManager
{
    private const string DarkUri = "Themes/Dark.xaml";
    private const string LightUri = "Themes/Light.xaml";

    public static void ApplyTheme(string? mode)
    {
        if (System.Windows.Application.Current == null) return;

        bool useLight = string.Equals(mode, "light", StringComparison.OrdinalIgnoreCase)
            || (string.Equals(mode, "system", StringComparison.OrdinalIgnoreCase) && IsWindowsLightTheme());

        string targetUri = useLight ? LightUri : DarkUri;
        var merged = System.Windows.Application.Current.Resources.MergedDictionaries;

        var existing = merged.FirstOrDefault(d =>
            d.Source != null &&
            (d.Source.OriginalString.EndsWith("Dark.xaml", StringComparison.OrdinalIgnoreCase) ||
             d.Source.OriginalString.EndsWith("Light.xaml", StringComparison.OrdinalIgnoreCase)));

        var newDict = new ResourceDictionary { Source = new Uri(targetUri, UriKind.Relative) };

        if (existing != null)
        {
            int idx = merged.IndexOf(existing);
            merged[idx] = newDict;
        }
        else
        {
            merged.Insert(0, newDict);
        }
    }

    private static bool IsWindowsLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int val)
            {
                return val == 1;
            }
        }
        catch { }
        return false;
    }
}
