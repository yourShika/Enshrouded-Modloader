using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Esl.Launcher;

/// <summary>Hides what stands around a list or a text that is empty; bind its Count or Length.</summary>
public sealed class VisibleIfAny : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}

/// <summary>The opposite of BooleanToVisibilityConverter.</summary>
public sealed class Hidden : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is true ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
