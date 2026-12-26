using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Esl.Launcher.Controls;

/// <summary>
/// An input with its label, help and error. The label is above the input; with the style FieldRow it stands at
/// the left. The input gets label and help as its name for screen readers.
/// </summary>
public sealed class Field : HeaderedContentControl
{
    public static readonly DependencyProperty HelpProperty =
        DependencyProperty.Register(nameof(Help), typeof(string), typeof(Field), new PropertyMetadata("", (d, _) => ((Field)d).NameContent()));
    public static readonly DependencyProperty ErrorProperty = DependencyProperty.Register(nameof(Error), typeof(string), typeof(Field), new PropertyMetadata(""));

    public string Help { get => (string)GetValue(HelpProperty); set => SetValue(HelpProperty, value); }

    /// <summary>What is wrong with the input; empty if nothing is.</summary>
    public string Error { get => (string)GetValue(ErrorProperty); set => SetValue(ErrorProperty, value); }

    protected override void OnHeaderChanged(object oldHeader, object newHeader)
    {
        base.OnHeaderChanged(oldHeader, newHeader);
        NameContent();
    }

    protected override void OnContentChanged(object oldContent, object newContent)
    {
        base.OnContentChanged(oldContent, newContent);
        NameContent();
    }

    private void NameContent()
    {
        if (Content is not DependencyObject input)
            return;
        // A name in the XAML wins.
        if (Header is string label && DependencyPropertyHelper.GetValueSource(input, AutomationProperties.NameProperty).BaseValueSource == BaseValueSource.Default)
            input.SetCurrentValue(AutomationProperties.NameProperty, label);
        input.SetCurrentValue(AutomationProperties.HelpTextProperty, Help);
    }
}
