using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Esl.Launcher.Controls;

/// <summary>
/// Shows a key and takes another one by pressing it. A click starts it; Esc, a second click or leaving it ends
/// it without a change. Which keys are allowed is the business of the view model.
/// </summary>
public sealed class KeyBox : Button
{
    public static readonly DependencyProperty KeyNameProperty = DependencyProperty.Register(nameof(KeyName), typeof(string), typeof(KeyBox),
        new FrameworkPropertyMetadata("", FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));
    public static readonly DependencyProperty KeyTextProperty = DependencyProperty.Register(nameof(KeyText), typeof(string), typeof(KeyBox), new PropertyMetadata(""));
    private static readonly DependencyPropertyKey IsWaitingKey = DependencyProperty.RegisterReadOnly(nameof(IsWaiting), typeof(bool), typeof(KeyBox), new PropertyMetadata(false));
    public static readonly DependencyProperty IsWaitingProperty = IsWaitingKey.DependencyProperty;

    /// <summary>The key as the settings files write it, for example "PageUp".</summary>
    public string KeyName { get => (string)GetValue(KeyNameProperty); set => SetValue(KeyNameProperty, value); }
    /// <summary>The key as the user reads it, for example "Bild auf".</summary>
    public string KeyText { get => (string)GetValue(KeyTextProperty); set => SetValue(KeyTextProperty, value); }
    /// <summary>The next key is taken.</summary>
    public bool IsWaiting => (bool)GetValue(IsWaitingProperty);

    /// <summary>What a pressed key does. False: it is none of our business.</summary>
    public bool Press(Key key)
    {
        if (!IsWaiting)
            return false;
        Wait(false);
        if (key == Key.Escape)
            return true;
        // Goes on to the next control, as everywhere.
        if (key == Key.Tab)
            return false;
        string name = NameOf(key);
        SetCurrentValue(KeyNameProperty, name);
        // A refused key must not stay here: pressed again it would be no change.
        GetBindingExpression(KeyNameProperty)?.UpdateTarget();
        return true;
    }

    protected override void OnClick()
    {
        base.OnClick();
        Wait(!IsWaiting);
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        // Held since the click with Enter; and Shift alone is no choice yet.
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;
        if (IsWaiting && (e.IsRepeat || key is Key.LeftShift or Key.RightShift or Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt))
            e.Handled = true;
        else
            e.Handled = Press(key);
        base.OnPreviewKeyDown(e);
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Wait(false);
    }

    private void Wait(bool value) => SetValue(IsWaitingKey, value);

    // Two of them have a second name in WPF, and nobody knows which one ToString takes.
    private static string NameOf(Key key) => key switch
    {
        Key.PageUp => "PageUp",
        Key.PageDown => "PageDown",
        Key.Back => "Backspace",
        _ => key.ToString(),
    };
}
