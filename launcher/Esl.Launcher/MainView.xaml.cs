using System.ComponentModel;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Esl.Launcher.Controls;
using Esl.ViewModels;

namespace Esl.Launcher;

/// <summary>Everything inside the window. Only keyboard, focus, mouse wheel and dragged files need code.</summary>
public partial class MainView : UserControl
{
    // What a browser gives instead of a file when a link is dragged.
    private const string LinkFormat = "UniformResourceLocatorW";

    private static readonly Duration FadeTime = TimeSpan.FromMilliseconds(120);

    private IInputElement? focusBehind;
    private IInputElement? focusInDialog;
    private bool isDragging;

    public MainView()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.NewValue is ShellViewModel shell)
                shell.PropertyChanged += OnShellChanged;
        };
        Main.GotKeyboardFocus += (_, e) => focusBehind = e.NewFocus;
        DialogLayer.GotKeyboardFocus += (_, e) => focusInDialog = e.NewFocus;
        // Click comes before the command, so a button always works with the text that is visible.
        AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((_, _) => CommitEdit()));
        Navigation.PreviewMouseLeftButtonUp += (_, e) => ChooseAgain(e.OriginalSource as DependencyObject);
        PreviewDragEnter += OnDrag;
        PreviewDragOver += OnDrag;
        PreviewDragLeave += (_, _) =>
        {
            isDragging = false;
            // Also comes between two parts of the window; then the next one says that the files are still here.
            Dispatcher.BeginInvoke(() =>
            {
                if (!isDragging)
                    Shell?.DragLeave();
            }, DispatcherPriority.Input);
        };
        PreviewDrop += OnDropped;
    }

    /// <summary>True while an input holds a text that is not saved yet.</summary>
    public bool HasOpenEdit => EditedText is { IsDirty: true } || EditedSecret is { IsDirty: true };

    /// <summary>The mouse is over the message, so somebody reads it.</summary>
    public bool IsMessageRead => MessageBar.IsMouseOver;

    /// <summary>Inputs save when the focus leaves them, with Enter, and before every action.</summary>
    public void CommitEdit()
    {
        if (EditedText is { IsDirty: true } text)
            text.UpdateSource();
        EditedSecret?.Commit();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Enter && HasOpenEdit)
        {
            CommitEdit();
            // In a dialog the same key goes on to its button.
            e.Handled = Shell is not { HasDialog: true };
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

    private static SecretBox? EditedSecret => (Keyboard.FocusedElement as FrameworkElement)?.TemplatedParent as SecretBox;

    private ShellViewModel? Shell => DataContext as ShellViewModel;

    /// <summary>A click on the entry that is chosen already leads back from a detail to its page.</summary>
    private void ChooseAgain(DependencyObject? clicked)
    {
        if (clicked is Visual && ItemsControl.ContainerFromElement(Navigation, clicked) is ListBoxItem { DataContext: NavEntry entry }
            && Shell is { } shell && shell.SelectedEntry == entry && entry.Page.Detail != null)
            shell.SelectedEntry = entry;
    }

    // --- dialogs ---

    private void OnShellChanged(object? sender, PropertyChangedEventArgs e)
    {
        ShellViewModel shell = (ShellViewModel)sender!;
        if (e.PropertyName == nameof(ShellViewModel.HasQuestion))
        {
            if (shell.HasQuestion)
                FadeIn(QuestionLayer);
            FocusLater(() => shell.HasQuestion ? NoButton : shell.HasDialog ? focusInDialog : focusBehind);
        }
        if (e.PropertyName == nameof(ShellViewModel.HasDialog))
        {
            if (shell.HasDialog)
                FadeIn(DialogLayer);
            FocusLater(() => shell.HasDialog ? FirstInput(DialogContent) as IInputElement ?? (AcceptButton.IsVisible ? AcceptButton : CloseButton) : focusBehind);
        }
        if (e.PropertyName == nameof(ShellViewModel.HasMessage) && shell.HasMessage)
            Dispatcher.BeginInvoke(() => UIElementAutomationPeer.FromElement(MessageText)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged), DispatcherPriority.Background);
    }

    // After the layout: a control that is not visible yet takes no focus.
    private void FocusLater(Func<IInputElement?> find) => Dispatcher.BeginInvoke(() =>
    {
        IInputElement? next = find();
        next?.Focus();
        (next as TextBox)?.SelectAll();
    }, DispatcherPriority.Input);

    private static TextBox? FirstInput(DependencyObject part)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); ++i)
        {
            DependencyObject child = VisualTreeHelper.GetChild(part, i);
            if ((child as TextBox ?? FirstInput(child)) is { IsVisible: true, IsEnabled: true, IsReadOnly: false } found)
                return found;
        }
        return null;
    }

    private static void FadeIn(UIElement layer)
    {
        // Without a window nothing would ever move, and the pictures of the tests would stay empty.
        if (SystemParameters.ClientAreaAnimation && PresentationSource.FromVisual(layer) != null)
            layer.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, FadeTime) { FillBehavior = FillBehavior.Stop });
    }

    // --- dragged files ---

    // A dragged text is none of our business: text fields take it.
    private static IReadOnlyList<string>? FilesOf(DragEventArgs e) =>
        e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] ?? Array.Empty<string>()
        : e.Data.GetDataPresent(LinkFormat) ? Array.Empty<string>() : null;

    private void OnDrag(object sender, DragEventArgs e)
    {
        if (Shell is not { } shell || FilesOf(e) is not { } files)
            return;
        isDragging = true;
        e.Effects = shell.DragEnter(files) ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDropped(object sender, DragEventArgs e)
    {
        if (Shell is not { } shell || FilesOf(e) is not { } files)
            return;
        isDragging = false;
        e.Handled = true;
        _ = shell.DropAsync(files);
    }
}
