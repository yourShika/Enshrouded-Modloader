using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Esl.ViewModels;
using Microsoft.Win32;

namespace Esl.Launcher;

/// <summary>The window around MainView: title bar, clock and closing.</summary>
public partial class MainWindow : Window
{
    private const int UseDarkTitleBar = 20;

    private readonly ShellViewModel shell;
    private readonly DispatcherTimer clock = new() { Interval = TimeSpan.FromSeconds(2) };
    private bool mayClose;

    public MainWindow()
    {
        InitializeComponent();
        shell = new ShellViewModel(new Desktop(this));
        DataContext = shell;
        Application.Current.DispatcherUnhandledException += (_, e) =>
        {
            shell.Report(e.Exception);
            e.Handled = true;
        };
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;
        clock.Tick += async (_, _) =>
        {
            if (!View.IsMessageRead)
                shell.CloseOldMessage();
            // A refresh would replace what is being typed.
            if (!View.HasOpenEdit)
                await shell.PollAsync();
        };
        SourceInitialized += (_, _) => ApplyLook();
        Loaded += async (_, _) =>
        {
            await shell.StartAsync();
            clock.Start();
        };
    }

    /// <summary>Both keys read the page again, and that would replace what is being typed.</summary>
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (e.Key == Key.F5 || e.SystemKey == Key.Left)
            View.CommitEdit();
    }

    /// <summary>Closing ends neither the game nor the server. It only waits for files that are being written.</summary>
    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (mayClose)
            return;
        e.Cancel = true;
        View.CommitEdit();
        if (!await shell.PrepareToCloseAsync() || mayClose)
            return;
        mayClose = true;
        clock.Stop();
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        // Closing again inside the first Closing is not allowed.
        _ = Dispatcher.BeginInvoke(Close);
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category is UserPreferenceCategory.General or UserPreferenceCategory.Accessibility or UserPreferenceCategory.Window)
            Dispatcher.BeginInvoke(ApplyLook);
    }

    private void ApplyLook()
    {
        bool isDark = Appearance.IsWindowsDark;
        Appearance.Apply(Application.Current.Resources, isDark, Appearance.WindowsTextScale);
        int value = isDark ? 1 : 0;
        // Windows 10 before 2004 does not know it and keeps the light title bar.
        _ = DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, UseDarkTitleBar, ref value, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
}
