using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Esl.Launcher;
using Esl.ViewModels;

namespace Esl.Views;

/// <summary>Lays out the real content of the window in memory and draws it into a picture. No window exists.</summary>
internal sealed class Stage
{
    private readonly MainView view = new();
    private readonly string folder;
    private readonly bool isDark;
    private readonly string shownFolder;
    private Size size = new(1164, 761);

    /// <summary>shownFolder: printed in place of the game folder, which lies in a private folder here.</summary>
    public Stage(string folder, bool isDark, string shownFolder = "")
    {
        this.folder = folder;
        this.isDark = isDark;
        this.shownFolder = shownFolder;
        // The colours of the application only reach windows that exist, so the view gets its own.
        view.Resources.MergedDictionaries.Add(new ResourceDictionary());
    }

    /// <summary>Every command that is bound to a control, as "ShellViewModel.StartCommand".</summary>
    public static HashSet<string> Bound { get; } = new();

    /// <summary>What a user could not read or use.</summary>
    public static List<string> Problems { get; } = new();

    public void Use(ShellViewModel shell) => view.DataContext = shell;

    public void Resize(double width, double height) => size = new Size(width, height);

    /// <summary>Draws the page, checks its controls and saves the picture.</summary>
    public void Shoot(string name)
    {
        ShellViewModel shell = (ShellViewModel)view.DataContext;
        Appearance.Apply(view.Resources, isDark, shell.IsServer);
        LayOut();
        foreach (FrameworkElement element in Visible(view))
            Inspect(name, element);
        foreach (KeyBinding key in view.InputBindings)
            Remember(BindingOperations.GetBindingExpression(key, InputBinding.CommandProperty));
        if (shownFolder.Length > 0)
            HidePaths(name, shell.Folder);

        RenderTargetBitmap picture = new((int)size.Width, (int)size.Height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(view);
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using FileStream file = File.Create(Path.Combine(folder, $"{name}{(isDark ? "-dunkel" : "")}.png"));
        encoder.Save(file);
    }

    private void HidePaths(string page, string gameFolder)
    {
        Visible(view).OfType<TextBlock>().Single(t => t.Text == gameFolder).SetCurrentValue(TextBlock.TextProperty, shownFolder);
        LayOut();
        foreach (string text in Visible(view).Select(e => e is TextBox box ? box.Text : (e as TextBlock)?.Text ?? ""))
        {
            if ((text.Contains(":\\", StringComparison.Ordinal) && text != shownFolder) || text.Contains(Environment.UserName, StringComparison.OrdinalIgnoreCase))
                Problems.Add($"{page}: „{text}“ does not belong into a published picture");
        }
    }

    /// <summary>The visible control with this name for screen readers.</summary>
    public T Find<T>(string name) where T : FrameworkElement
    {
        LayOut();
        return Visible(view).OfType<T>().FirstOrDefault(e => NameOf(e) == name) ?? throw new InvalidOperationException($"no visible {typeof(T).Name} „{name}“");
    }

    /// <summary>Scrolls the page down, for the parts below the edge.</summary>
    public void ScrollToEnd()
    {
        LayOut();
        foreach (ScrollViewer viewer in Visible(view).OfType<ScrollViewer>().Where(v => v.TemplatedParent == null))
            viewer.ScrollToEnd();
        LayOut();
    }

    // New parts get their values from the queue of the thread, and the values can bring new parts. In a window
    // the next picture shows them; here it takes some rounds until nothing changes any more.
    private void LayOut()
    {
        for (int i = 0; i < 6; ++i)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            view.Measure(size);
            view.Arrange(new Rect(size));
            view.UpdateLayout();
        }
    }

    private void Inspect(string page, FrameworkElement element)
    {
        // Parts of a control are its own business.
        if (element.TemplatedParent is Control)
            return;
        if (element is ButtonBase button)
        {
            Remember(button.GetBindingExpression(ButtonBase.CommandProperty));
            if (button.Command == null && button.GetBindingExpression(ToggleButton.IsCheckedProperty)?.ParentBinding.Mode == BindingMode.OneWay)
                Problems.Add($"{page}: „{NameOf(button)}“ does nothing");
            if (button is Button && button.Command == null)
                Problems.Add($"{page}: „{NameOf(button)}“ has no command");
        }
        if (element is ButtonBase or TextBox or ComboBox or ListBox && NameOf(element).Length == 0)
            Problems.Add($"{page}: a {element.GetType().Name} has no name for screen readers");
        if (element is ButtonBase or TextBox or ComboBox or TextBlock)
        {
            Rect area = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
            if (area.Right > size.Width + 0.5 || area.Left < -0.5)
                Problems.Add($"{page}: „{NameOf(element)}“ is outside of the window");
            // Clipped by its parent, although it wanted more room.
            if (LayoutInformation.GetLayoutClip(element) is Geometry clip && element is not TextBlock { TextTrimming: not TextTrimming.None } && clip.Bounds.Width < element.ActualWidth - 1)
                Problems.Add($"{page}: „{NameOf(element)}“ is cut off");
        }
    }

    private static void Remember(BindingExpression? binding)
    {
        if (binding is { ResolvedSource: object owner, ResolvedSourcePropertyName: string property })
            Bound.Add($"{owner.GetType().Name}.{property}");
    }

    private static string NameOf(FrameworkElement element) => element is TextBlock text ? text.Text : UIElementAutomationPeer.CreatePeerForElement(element)?.GetName() ?? "";

    private static IEnumerable<FrameworkElement> Visible(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); ++i)
        {
            DependencyObject child = VisualTreeHelper.GetChild(parent, i);
            if (child is UIElement { Visibility: not Visibility.Visible })
                continue;
            if (child is FrameworkElement element)
                yield return element;
            foreach (FrameworkElement below in Visible(child))
                yield return below;
        }
    }
}

/// <summary>A wrong name in a binding is only a line in the debugger. Here it is a failure.</summary>
internal sealed class BindingErrors : TraceListener
{
    public static void Watch()
    {
        PresentationTraceSources.Refresh();
        PresentationTraceSources.DataBindingSource.Listeners.Add(new BindingErrors());
        PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Warning;
    }

    public override void Write(string? message) { }

    public override void WriteLine(string? message) => Stage.Problems.Add("binding: " + message);
}
