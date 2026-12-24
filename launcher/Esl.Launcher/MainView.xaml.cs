using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Esl.ViewModels;

namespace Esl.Launcher;

/// <summary>Everything inside the window. Only keyboard, focus and mouse wheel need code.</summary>
public partial class MainView : UserControl
{
    private IInputElement? focusBeforeQuestion;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is ShellViewModel shell)
                shell.PropertyChanged += OnShellChanged;
        };
        Main.GotKeyboardFocus += (_, e) => focusBeforeQuestion = e.NewFocus;
        // Click comes before the command, so a button always works with the text that is visible.
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => CommitEdit()));
    }

    /// <summary>True while a text field holds a text that is not saved yet.</summary>
    public bool HasOpenEdit => EditedText is { IsDirty: true };

    /// <summary>Text fields save when the focus leaves them, with Enter, and before every action.</summary>
    public void CommitEdit()
    {
        if (HasOpenEdit)
            EditedText!.UpdateSource();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Enter && HasOpenEdit)
        {
            CommitEdit();
            e.Handled = true;
        }
    }

    /// <summary>The wheel scrolls the page and never changes a value that the mouse happens to be over.</summary>
    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        for (DependencyObject? part = e.OriginalSource as DependencyObject; part is Visual; part = VisualTreeHelper.GetParent(part))
        {
            if (part is ComboBox { IsDropDownOpen: false } box && VisualTreeHelper.GetParent(box) is UIElement parent)
            {
                e.Handled = true;
                parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = parent });
                return;
            }
        }
    }

    private static BindingExpression? EditedText => (Keyboard.FocusedElement as TextBox)?.GetBindingExpression(TextBox.TextProperty);

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        ShellViewModel shell = (ShellViewModel)sender!;
        if (e.PropertyName == nameof(ShellViewModel.HasQuestion))
        {
            // After the layout: a button that is not visible yet takes no focus.
            IInputElement? next = shell.HasQuestion ? NoButton : focusBeforeQuestion;
            Dispatcher.BeginInvoke(() => next?.Focus(), DispatcherPriority.Input);
        }
        if (e.PropertyName == nameof(ShellViewModel.HasMessage) && shell.HasMessage)
            Dispatcher.BeginInvoke(() => UIElementAutomationPeer.FromElement(MessageText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged), DispatcherPriority.Background);
    }
}
