using System.Windows;
using Microsoft.Win32;

namespace Esl.Launcher;

/// <summary>Light or dark like Windows, and one accent colour per target, so that the two are never mixed up.</summary>
internal static class Appearance
{
    private static readonly string[] AccentKeys = { "Accent", "AccentHover", "OnAccent", "AccentSoft" };

    /// <summary>The choice of the user in the settings of Windows. Light if there is none.</summary>
    public static bool IsWindowsDark =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    public static void Apply(ResourceDictionary resources, bool isDark, bool isServer)
    {
        ResourceDictionary colours = new() { Source = new Uri($"pack://application:,,,/EslLauncher;component/Theme/{(isDark ? "Dark" : "Light")}.xaml") };
        foreach (string key in AccentKeys)
            colours[key] = colours[(isServer ? "Server" : "Client") + key];
        resources.MergedDictionaries[0] = colours;
    }
}
