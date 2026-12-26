using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Esl.Launcher;
using Esl.Launcher.Controls;
using Esl.Tests;
using Esl.ViewModels;

namespace Esl.Views;

/// <summary>What the controls do, apart from their look.</summary>
internal static class Checks
{
    /// <summary>Switches run their command, for a screen reader, too, and show the truth after a refusal.</summary>
    public static async Task SwitchesFollowTheirCommand(Stage stage)
    {
        TestInstall client = WindowTests.Client();
        TestWindow window = await TestWindow.Open(client);
        stage.Use(window.Shell);
        ModRow loot = window.Shell.Mods.Rows.First(r => r.Id == "loot_mod");
        CommandToggle toggle = stage.Find<CommandToggle>(loot.SwitchName);
        Check.Equal(true, toggle.IsChecked);
        await Toggle();
        Check.That(!loot.IsOn && toggle.IsChecked == false);
        client.Write("powrprof.dll", "x");
        client.Write("plugins/AutolootCoop.dll", "x");
        await Toggle();
        window.Says("wurde nicht eingeschaltet", Tone.Problem);
        Check.That(!loot.IsOn && toggle.IsChecked == false, "refused, so it stays off");
        Console.WriteLine("ok    switches follow their command");

        async Task Toggle()
        {
            ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(toggle).GetPattern(PatternInterface.Toggle)).Toggle();
            await window.Shell.Settled();
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
    }

    public static async Task WheelOverAListScrollsThePage(Stage stage)
    {
        TestWindow window = await TestWindow.Open(WindowTests.ClientWithAllKinds());
        stage.Use(window.Shell);
        stage.Resize(964, 400);
        await window.ShowMod("loot_mod");
        ComboBox list = stage.Find<ComboBox>("Platz des Menüs");
        DependencyObject parent = list;
        while (parent is not ScrollViewer)
            parent = VisualTreeHelper.GetParent(parent);
        MouseWheelEventArgs wheel = new(Mouse.PrimaryDevice, 0, -Mouse.MouseWheelDeltaForOneLine) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
        list.RaiseEvent(wheel);
        stage.Find<ComboBox>("Platz des Menüs");
        Check.That(wheel.Handled && ((ScrollViewer)parent).VerticalOffset > 0, $"offset {((ScrollViewer)parent).VerticalOffset}");
        Check.Equal("Links Mitte", window.Shell.ModDetail.Settings.Fields.First(f => f.IsChoice).SelectedChoice!.Name);
        Console.WriteLine("ok    the wheel over a closed list scrolls the page");
    }

    /// <summary>A page that is opened or left writes nothing, whatever comes first and whatever stands in the file.</summary>
    public static async Task SliderWritesOnlyWhatTheUserSets()
    {
        ValueSlider slider = new() { Committed = 125 };
        slider.Minimum = 25;
        slider.Maximum = 100;
        await Leave();
        Check.Equal(125.0, slider.Committed, "the limits came later");
        Check.Equal(100.0, slider.Value);
        slider.Maximum = 400;
        await Leave();
        Check.Equal(125.0, slider.Committed);
        Check.Equal(125.0, slider.Value);
        ((IRangeValueProvider)UIElementAutomationPeer.CreatePeerForElement(slider).GetPattern(PatternInterface.RangeValue)).SetValue(200);
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check.Equal(200.0, slider.Committed, "set by a screen reader");
        Console.WriteLine("ok    a slider writes only what the user sets");

        async Task Leave()
        {
            slider.RaiseEvent(new KeyboardFocusChangedEventArgs(Keyboard.PrimaryDevice, 0, slider, slider) { RoutedEvent = Keyboard.LostKeyboardFocusEvent });
            await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        }
    }

    /// <summary>Creates the real window object, which reads nothing and has no handle before it is shown.</summary>
    public static async Task WindowIsComplete()
    {
        MainWindow window = new();
        Check.That(window.View.DataContext is ShellViewModel && new WindowInteropHelper(window).Handle == IntPtr.Zero);
        Check.That(window is { Title: "ESL Loader", MinWidth: 980, MinHeight: 640 });
        ShellViewModel shell = (ShellViewModel)window.View.DataContext;
        await Dispatcher.Yield(DispatcherPriority.ApplicationIdle);
        Check.That(window.InputBindings.Cast<KeyBinding>().Select(k => k.Command).SequenceEqual(new[] { shell.RefreshCommand, shell.SelectedPage.BackCommand }), "F5 and Alt+Left");
        Stage.RememberKeys(window);
        Console.WriteLine("ok    the window can be created");
    }
}
