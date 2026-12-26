using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Esl.Launcher.Controls;

/// <summary>
/// A password: hidden until the eye is pressed, with a button to copy it. Like the text fields it hands over
/// what was typed when the focus leaves it, with Enter and before every action.
/// </summary>
[TemplatePart(Name = HiddenPart, Type = typeof(PasswordBox))]
[TemplatePart(Name = ShownPart, Type = typeof(TextBox))]
public sealed class SecretBox : Control
{
    private const string HiddenPart = "PART_Hidden";
    private const string ShownPart = "PART_Shown";

    public static readonly DependencyProperty TextProperty = DependencyProperty.Register(nameof(Text), typeof(string), typeof(SecretBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, e) => ((SecretBox)d).Type((string?)e.NewValue ?? "")));
    public static readonly DependencyProperty IsRevealedProperty = DependencyProperty.Register(nameof(IsRevealed), typeof(bool), typeof(SecretBox), new PropertyMetadata(false));
    public static readonly DependencyProperty IsReadOnlyProperty = DependencyProperty.Register(nameof(IsReadOnly), typeof(bool), typeof(SecretBox), new PropertyMetadata(false));
    public static readonly DependencyProperty CopyCommandProperty = DependencyProperty.Register(nameof(CopyCommand), typeof(ICommand), typeof(SecretBox));

    private PasswordBox? hidden;
    private TextBox? shown;
    private string typed = "";

    /// <summary>The password. Setting it from the binding replaces what is being typed.</summary>
    public string Text { get => (string)GetValue(TextProperty); set => SetValue(TextProperty, value); }
    public bool IsRevealed { get => (bool)GetValue(IsRevealedProperty); set => SetValue(IsRevealedProperty, value); }
    public bool IsReadOnly { get => (bool)GetValue(IsReadOnlyProperty); set => SetValue(IsReadOnlyProperty, value); }
    /// <summary>Copies the password. Without a command there is no button.</summary>
    public ICommand? CopyCommand { get => (ICommand?)GetValue(CopyCommandProperty); set => SetValue(CopyCommandProperty, value); }

    /// <summary>Something was typed that is not handed over yet.</summary>
    public bool IsDirty => typed != (Text ?? "");

    public void Commit() => SetCurrentValue(TextProperty, typed);

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        hidden = GetTemplateChild(HiddenPart) as PasswordBox;
        shown = GetTemplateChild(ShownPart) as TextBox;
        Type(typed);
        if (hidden != null)
            hidden.PasswordChanged += (_, _) => Type(hidden.Password);
        if (shown != null)
            shown.TextChanged += (_, _) => Type(shown.Text);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        if (e.NewFocus is not Visual next || !IsAncestorOf(next))
            Commit();
    }

    // Both boxes always hold the same, so that the eye loses nothing.
    private void Type(string text)
    {
        typed = text;
        if (hidden != null && hidden.Password != text)
            hidden.Password = text;
        if (shown != null && shown.Text != text)
            shown.Text = text;
    }
}
