using System.Windows;
using System.Windows.Controls;

namespace Esl.Launcher.Controls;

/// <summary>
/// The outside of every page: title, button back, actions at the right, scrolling and the widest line. Its
/// DataContext is the PageViewModel. As a tab of another page it shows neither title nor button.
/// </summary>
public sealed class PageFrame : ContentControl
{
    public static readonly DependencyProperty ActionsProperty = DependencyProperty.Register(nameof(Actions), typeof(object), typeof(PageFrame));
    public static readonly DependencyProperty IsScrollingProperty = DependencyProperty.Register(nameof(IsScrolling), typeof(bool), typeof(PageFrame), new PropertyMetadata(true));

    /// <summary>Buttons for the page as a whole, in the line of the title.</summary>
    public object? Actions { get => GetValue(ActionsProperty); set => SetValue(ActionsProperty, value); }

    /// <summary>False for a page that fills the area itself: a long text or tabs.</summary>
    public bool IsScrolling { get => (bool)GetValue(IsScrollingProperty); set => SetValue(IsScrollingProperty, value); }
}
