using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Esl.Launcher.Controls;

/// <summary>
/// A slider with its value as text, for example "125 %". Bind Committed, not Value: it changes when the user
/// lets go, so that not every step on the way is saved.
/// </summary>
public sealed class ValueSlider : Slider
{
    public static readonly DependencyProperty CommittedProperty = DependencyProperty.Register(nameof(Committed), typeof(double), typeof(ValueSlider),
        new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, (d, _) => ((ValueSlider)d).Follow()));
    public static readonly DependencyProperty UnitProperty =
        DependencyProperty.Register(nameof(Unit), typeof(string), typeof(ValueSlider), new PropertyMetadata("%", (d, _) => ((ValueSlider)d).ShowValue()));
    private static readonly DependencyPropertyKey ValueTextKey = DependencyProperty.RegisterReadOnly(nameof(ValueText), typeof(string), typeof(ValueSlider), new PropertyMetadata("0 %"));
    public static readonly DependencyProperty ValueTextProperty = ValueTextKey.DependencyProperty;

    private bool isKeyDown;

    public double Committed { get => (double)GetValue(CommittedProperty); set => SetValue(CommittedProperty, value); }
    /// <summary>Stands behind the number: "%", "Minuten". Empty for a plain number.</summary>
    public string Unit { get => (string)GetValue(UnitProperty); set => SetValue(UnitProperty, value); }
    public string ValueText => (string)GetValue(ValueTextProperty);

    protected override void OnValueChanged(double oldValue, double newValue)
    {
        base.OnValueChanged(oldValue, newValue);
        ShowValue();
        // A screen reader sets the value without mouse and keys. Not at once: new limits also move the value, and
        // then it goes back to the committed one first.
        if (!isKeyDown && !IsMouseCaptureWithin)
            Dispatcher.BeginInvoke(Commit);
    }

    // The limits can come after the value.
    protected override void OnMinimumChanged(double oldMinimum, double newMinimum)
    {
        base.OnMinimumChanged(oldMinimum, newMinimum);
        Follow();
    }

    protected override void OnMaximumChanged(double oldMaximum, double newMaximum)
    {
        base.OnMaximumChanged(oldMaximum, newMaximum);
        Follow();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        isKeyDown = true;
    }

    protected override void OnPreviewKeyUp(KeyEventArgs e)
    {
        base.OnPreviewKeyUp(e);
        Release();
    }

    protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
    {
        base.OnLostKeyboardFocus(e);
        Release();
    }

    protected override void OnThumbDragCompleted(DragCompletedEventArgs e)
    {
        base.OnThumbDragCompleted(e);
        Commit();
    }

    protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonUp(e);
        // A click beside the knob drags nothing.
        if (e.OriginalSource is not Thumb)
            Dispatcher.BeginInvoke(Commit);
    }

    private void Release()
    {
        isKeyDown = false;
        Commit();
    }

    // A committed value outside of the limits is shown at the edge. That is no change by the user.
    private void Commit()
    {
        if (Value != Math.Clamp(Committed, Minimum, Maximum))
            SetCurrentValue(CommittedProperty, Value);
    }

    private void Follow()
    {
        SetCurrentValue(ValueProperty, Committed);
        ShowValue();
    }

    private void ShowValue() => SetValue(ValueTextKey, $"{Value.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',')} {Unit}".TrimEnd());
}
