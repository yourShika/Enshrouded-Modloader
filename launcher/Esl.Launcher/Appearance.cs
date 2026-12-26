using System.Windows;
using Microsoft.Win32;

namespace Esl.Launcher;

/// <summary>Light or dark and the size of the texts, both as chosen in the settings of Windows.</summary>
internal static class Appearance
{
    private static readonly string Theme = $"pack://application:,,,/{typeof(Appearance).Assembly.GetName().Name};component/Theme/";

    /// <summary>Light if the user has chosen nothing.</summary>
    public static bool IsWindowsDark =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1) is 0;

    /// <summary>"Textgröße" under "Barrierefreiheit": 1 to 2.25. WPF does not look at it by itself.</summary>
    public static double WindowsTextScale =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Accessibility", "TextScaleFactor", 100) is int percent ? Math.Clamp(percent, 100, 225) / 100.0 : 1;

    /// <summary>Exchanges the first two dictionaries: colours and sizes.</summary>
    public static void Apply(ResourceDictionary resources, bool isDark, double textScale)
    {
        ResourceDictionary sizes = new() { Source = new Uri(Theme + "Sizes.xaml") };
        foreach (object key in sizes.Keys.Cast<object>().ToList())
            sizes[key] = (double)sizes[key] * textScale;
        resources.MergedDictionaries[0] = new ResourceDictionary { Source = new Uri($"{Theme}{(isDark ? "Dark" : "Light")}.xaml") };
        resources.MergedDictionaries[1] = sizes;
    }
}
