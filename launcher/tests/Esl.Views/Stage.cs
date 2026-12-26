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
using System.Windows.Shapes;
using System.Windows.Threading;
using Esl.Launcher;
using Esl.Launcher.Controls;
using Esl.ViewModels;

namespace Esl.Views;

/// <summary>Lays out the real content of the window in memory and draws it into a picture. No window exists.</summary>
internal sealed class Stage
{
    // The inside of a window of 1180 x 760 and of the smallest one, 980 x 640.
    private static readonly Size Usual = new(1164, 721), Smallest = new(964, 601);

    private readonly MainView view = new();
    private readonly string folder;
    private readonly bool isDark;
    private readonly string shownFolder;
    private readonly double textScale;
    private Size size = Usual;

    /// <summary>shownFolder: printed in place of the game folder, which lies in a private folder here.</summary>
    public Stage(string folder, bool isDark, string shownFolder = "", double textScale = 1)
    {
        this.textScale = textScale;
        this.folder = folder;
        this.isDark = isDark;
        this.shownFolder = shownFolder;
        // The colours of the application only reach windows that exist, so the view gets its own.
        view.Resources.MergedDictionaries.Add(new ResourceDictionary());
        view.Resources.MergedDictionaries.Add(new ResourceDictionary());
    }

    /// <summary>Every command that is bound to a control, as "ShellViewModel.StartCommand".</summary>
    public static HashSet<string> Bound { get; } = new();

    /// <summary>What a user could not read or use.</summary>
    public static List<string> Problems { get; } = new();

    public void Use(ShellViewModel shell) => view.DataContext = shell;

    public void UseSmallestWindow() => size = Smallest;
    public void UseUsualWindow() => size = Usual;
    public void Resize(double width, double height) => size = new Size(width, height);

    /// <summary>Draws something else than the window, with the same colours.</summary>
    public void Shoot(string name, FrameworkElement other, double width)
    {
        other.Resources.MergedDictionaries.Add(new ResourceDictionary());
        other.Resources.MergedDictionaries.Add(new ResourceDictionary());
        Appearance.Apply(other.Resources, isDark, textScale);
        LayOut(other, new Size(width, double.PositiveInfinity));
        foreach (TextBlock text in Visible(other).OfType<TextBlock>())
            CheckContrast(name, text, other);
        Save(name, other, new Size(width, Math.Ceiling(other.DesiredSize.Height)));
    }

    /// <summary>Draws the page, checks its controls and saves the picture.</summary>
    public void Shoot(string name)
    {
        ShellViewModel shell = (ShellViewModel)view.DataContext;
        Appearance.Apply(view.Resources, isDark, textScale);
        LayOut();
        foreach (MenuButton button in Visible(view).OfType<MenuButton>())
            button.Prepare();
        LayOut();
        foreach (FrameworkElement element in Visible(view))
            Inspect(name, element);
        if (shownFolder.Length > 0)
            HidePaths(name, shell.Folder);

        Save(name, view, size);
    }

    private void Save(string name, Visual what, Size area)
    {
        RenderTargetBitmap picture = new((int)area.Width, (int)area.Height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(what);
        PngBitmapEncoder encoder = new();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        using FileStream file = File.Create(System.IO.Path.Combine(folder, $"{name}{(isDark ? "-dunkel" : "")}.png"));
        encoder.Save(file);
    }

    private void HidePaths(string page, string gameFolder)
    {
        foreach (TextBlock text in Visible(view).OfType<TextBlock>().Where(t => t.Text == gameFolder).ToList())
            text.SetCurrentValue(TextBlock.TextProperty, shownFolder);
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
        foreach (ScrollViewer viewer in Visible(view).OfType<ScrollViewer>().Where(v => v.TemplatedParent is null or PageFrame))
            viewer.ScrollToEnd();
        LayOut();
    }

    // New parts get their values from the queue of the thread, and the values can bring new parts. In a window
    // the next picture shows them; here it takes some rounds until nothing changes any more.
    private void LayOut() => LayOut(view, size);

    private static void LayOut(FrameworkElement what, Size room)
    {
        for (int i = 0; i < 6; ++i)
        {
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            what.Measure(room);
            what.Arrange(new Rect(0, 0, room.Width, Math.Min(room.Height, double.IsInfinity(room.Height) ? what.DesiredSize.Height : room.Height)));
            what.UpdateLayout();
        }
    }

    private void Inspect(string page, FrameworkElement element)
    {
        if (element is TextBlock label)
            CheckContrast(page, label, view);
        // Parts of a control are its own business.
        if (element.TemplatedParent is Control and not (PageFrame or Field))
            return;
        if (element is MenuButton { ContextMenu: ContextMenu menu })
        {
            foreach (MenuItem item in menu.Items.OfType<MenuItem>())
            {
                Remember(item.GetBindingExpression(MenuItem.CommandProperty));
                if (item.Command == null)
                    Problems.Add($"{page}: „{item.Header}“ has no command");
            }
        }
        if (element is TabControl { SelectedItem: not null } tabs && !Visible(tabs).OfType<UserControl>().Any())
            Problems.Add($"{page}: the selected tab shows nothing");
        if (element is ButtonBase button)
        {
            Remember(button.GetBindingExpression(ButtonBase.CommandProperty));
            if (button.Command == null && button.GetBindingExpression(ToggleButton.IsCheckedProperty)?.ParentBinding.Mode == BindingMode.OneWay)
                Problems.Add($"{page}: „{NameOf(button)}“ does nothing");
            if (button is Button and not (MenuButton or KeyBox) && button.Command == null)
                Problems.Add($"{page}: „{NameOf(button)}“ has no command");
        }
        if (element is SecretBox secret)
            Remember(secret.GetBindingExpression(SecretBox.CopyCommandProperty));
        if (element is ButtonBase or TextBox or ComboBox or ListBox && NameOf(element).Length == 0)
            Problems.Add($"{page}: a {element.GetType().Name} has no name for screen readers");
        if (element is ButtonBase or TextBox or ComboBox or TextBlock)
        {
            Rect area = element.TransformToAncestor(view).TransformBounds(new Rect(element.RenderSize));
            if (area.Right > size.Width + 0.5 || area.Left < -0.5)
                Problems.Add($"{page}: „{NameOf(element)}“ is outside of the window");
            // Clipped by its parent, although it wanted more room.
            if (LayoutInformation.GetLayoutClip(element) is Geometry clip && element is not TextBlock { TextTrimming: not TextTrimming.None } && (clip.Bounds.Width < element.ActualWidth - 1 || clip.Bounds.Height < element.ActualHeight - 1))
                Problems.Add($"{page}: „{NameOf(element)}“ is cut off");
        }
    }

    private static void Remember(BindingExpression? binding)
    {
        if (binding is { ResolvedSource: object owner, ResolvedSourcePropertyName: string property })
            Bound.Add($"{owner.GetType().GetProperty(property)?.DeclaringType?.Name}.{property}");
    }

    /// <summary>The keys that work everywhere in the window.</summary>
    public static void RememberKeys(Window window)
    {
        foreach (KeyBinding key in window.InputBindings)
            Remember(BindingOperations.GetBindingExpression(key, InputBinding.CommandProperty));
    }

    /// <summary>Text needs 4.5 to 1 against what is behind it. What cannot be used may be paler.</summary>
    private void CheckContrast(string page, TextBlock text, Visual root)
    {
        if (!text.IsEnabled || text.Text.Length == 0 || text.Foreground is not SolidColorBrush ink)
            return;
        double ratio = Contrast.Of(ink.Color, Behind(text, root));
        if (ratio < Contrast.Text)
            Problems.Add($"{page}{(isDark ? ", dark" : "")}: „{text.Text}“ has a contrast of only {ratio:0.0}");
    }

    /// <summary>The colour behind a part: the next one above it that is painted without letting anything through.</summary>
    private static Color Behind(DependencyObject part, Visual root)
    {
        for (DependencyObject child = part, parent; child != root; child = parent)
        {
            parent = VisualTreeHelper.GetParent(child);
            Brush? paint = parent switch
            {
                Border border => border.Background,
                Panel panel => panel.Children.OfType<Rectangle>().FirstOrDefault(r => r != child)?.Fill is SolidColorBrush { Color.A: 255 } fill ? fill : panel.Background,
                Control control when control == root => control.Background,
                _ => null,
            };
            if (paint is SolidColorBrush { Color.A: 255 } solid)
                return solid.Color;
        }
        throw new InvalidOperationException("nothing is painted behind it");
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

/// <summary>How well two colours can be told apart, as defined by WCAG: 1 to 21.</summary>
internal static class Contrast
{
    public const double Text = 4.5;
    private const double Sign = 3;

    /// <summary>Frames and signs that tell something and are not text.</summary>
    private static readonly (string Paint, string Behind)[] Signs =
    {
        ("LineStrong", "Surface"), ("LineStrong", "Window"), ("LineStrong", "SurfaceMuted"),
        ("Accent", "Surface"), ("Accent", "Window"), ("Accent", "Sidebar"), ("Accent", "RowSelected"), ("Accent", "SurfaceMuted"),
        ("OnAccent", "Accent"), ("OnAccent", "AccentHover"), ("Good", "Sidebar"), ("Attention", "Sidebar"), ("Problem", "Surface"), ("Problem", "ProblemSoft"),
    };

    public static double Of(Color a, Color b)
    {
        (double light, double dark) = (Math.Max(Luminance(a), Luminance(b)), Math.Min(Luminance(a), Luminance(b)));
        return (light + 0.05) / (dark + 0.05);
    }

    public static void CheckSigns(bool isDark)
    {
        ResourceDictionary resources = new();
        resources.MergedDictionaries.Add(new ResourceDictionary());
        resources.MergedDictionaries.Add(new ResourceDictionary());
        Appearance.Apply(resources, isDark, 1);
        foreach ((string paint, string behind) in Signs)
        {
            double ratio = Of(((SolidColorBrush)resources[paint]).Color, ((SolidColorBrush)resources[behind]).Color);
            if (ratio < Sign)
                Stage.Problems.Add($"{paint} on {behind} has a contrast of only {ratio:0.0}{(isDark ? ", dark" : "")}");
        }
    }

    private static double Luminance(Color c) => 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);

    private static double Linear(byte part)
    {
        double value = part / 255.0;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
