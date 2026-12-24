using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace Esl.Launcher;

/// <summary>Hides the frame around a list that is empty.</summary>
public sealed class VisibleIfAny : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) => value is > 0 ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) => throw new NotSupportedException();
}
