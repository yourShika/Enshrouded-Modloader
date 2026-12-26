using System.Windows;
using System.Windows.Markup;

// So that tests/Esl.Views can use the controls in its XAML without the name of this program.
[assembly: XmlnsDefinition("urn:esl-loader", "Esl.Launcher")]
[assembly: XmlnsDefinition("urn:esl-loader", "Esl.Launcher.Controls")]

namespace Esl.Launcher.Controls;

/// <summary>Small additions to controls of WPF.</summary>
public static class Ui
{
    /// <summary>A sign of Segoe Fluent Icons in front of the text of a button.</summary>
    public static readonly DependencyProperty GlyphProperty =
        DependencyProperty.RegisterAttached("Glyph", typeof(string), typeof(Ui), new PropertyMetadata(""));

    public static string GetGlyph(DependencyObject element) => (string)element.GetValue(GlyphProperty);
    public static void SetGlyph(DependencyObject element, string value) => element.SetValue(GlyphProperty, value);
}
