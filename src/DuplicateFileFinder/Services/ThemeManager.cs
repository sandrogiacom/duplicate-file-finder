using System.Windows;
using DuplicateFileFinder.Models;
using Microsoft.Win32;

namespace DuplicateFileFinder.Services;

/// <summary>Applies the Light/Dark resource dictionary and follows the Windows app theme in System mode.</summary>
public static class ThemeManager
{
    private const string LightUri = "pack://application:,,,/DuplicateFileFinder;component/Themes/Light.xaml";
    private const string DarkUri = "pack://application:,,,/DuplicateFileFinder;component/Themes/Dark.xaml";

    public static bool IsDarkActive { get; private set; }

    public static void Apply(AppTheme mode)
    {
        var app = Application.Current;
        if (app is null) return;

        bool dark = mode switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => IsSystemDark()
        };
        IsDarkActive = dark;

        var merged = app.Resources.MergedDictionaries;
        int index = -1;
        for (int i = 0; i < merged.Count; i++)
        {
            string? source = merged[i].Source?.OriginalString;
            if (source is null) continue;
            if (source.EndsWith("/Themes/Light.xaml", StringComparison.OrdinalIgnoreCase) ||
                source.EndsWith("/Themes/Dark.xaml", StringComparison.OrdinalIgnoreCase) ||
                source.EndsWith("Themes/Light.xaml", StringComparison.OrdinalIgnoreCase) ||
                source.EndsWith("Themes/Dark.xaml", StringComparison.OrdinalIgnoreCase))
            {
                index = i;
                break;
            }
        }

        var themeDictionary = new ResourceDictionary { Source = new Uri(dark ? DarkUri : LightUri, UriKind.Absolute) };
        if (index >= 0) merged[index] = themeDictionary;
        else merged.Insert(0, themeDictionary);
    }

    public static bool IsSystemDark()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int value && value == 0;
        }
        catch
        {
            return false;
        }
    }
}
