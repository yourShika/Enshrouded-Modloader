using System.Collections.Concurrent;
using System.ComponentModel;
using System.Reflection;
using System.Text.Json.Nodes;
using System.Windows.Input;
using Esl.Core;
using Esl.ViewModels;

namespace Esl.Tests;

/// <summary>A thread that works like the one of a window: what is awaited on it goes on there.</summary>
internal sealed class UiThread : SynchronizationContext
{
    private readonly BlockingCollection<(SendOrPostCallback Work, object? State)> queue = new();

    public static void Run(Func<Task> test)
    {
        SynchronizationContext? before = Current;
        UiThread thread = new();
        SetSynchronizationContext(thread);
        try
        {
            Task task = test();
            task.ContinueWith(_ => thread.queue.CompleteAdding(), TaskScheduler.Default);
            foreach ((SendOrPostCallback work, object? state) in thread.queue.GetConsumingEnumerable())
                work(state);
            task.GetAwaiter().GetResult();
        }
        finally
        {
            SetSynchronizationContext(before);
        }
    }

    public override void Post(SendOrPostCallback d, object? state) => queue.Add((d, state));
}

/// <summary>Answers of the user to the dialogs of Windows, and what was opened.</summary>
internal sealed class FakeDesktop : IDesktop
{
    public string? Folder { get; set; }
    public string[] Packages { get; set; } = Array.Empty<string>();
    public string? ReportFile { get; set; }
    public List<string> Opened { get; } = new();
    public (string Text, bool IsSecret)? Copied { get; private set; }
    /// <summary>What Windows answers instead of opening or copying something.</summary>
    public Exception? Refusal { get; set; }

    public string? AskFolder(string title) => Folder;
    public IReadOnlyList<string> AskPackages() => Packages;
    public string? AskReportFile(string suggestedName) => ReportFile;
    public void ShowFolder(string path) => Open(path);
    public void OpenUri(string uri) => Open(uri);

    public void CopyText(string text, bool isSecret)
    {
        if (Refusal != null)
            throw Refusal;
        Copied = (text, isSecret);
    }

    private void Open(string target)
    {
        if (Refusal != null)
            throw Refusal;
        Opened.Add(target);
    }
}

/// <summary>The window without a window: presses buttons and reads what would be shown.</summary>
internal sealed class TestWindow
{
    /// <summary>Every command that any test has pressed, as "ShellViewModel.StartCommand".</summary>
    public static readonly HashSet<string> Pressed = new();

    private readonly int thread = Environment.CurrentManagedThreadId;

    private TestWindow(string dataRoot, string? steamPath)
    {
        Shell = new ShellViewModel(Desktop, steamPath, dataRoot);
        Watch(Shell);
        // Nobody asks the real server that perhaps runs on this PC.
        Shell.AskServer = _ => null;
        // The addresses of this PC belong into no picture.
        Shell.ServerOverview.ReadJoin = install => JoinInfo.Of(install) with { LanAddresses = new[] { "192.168.0.20" } };
        foreach (INotifyPropertyChanged part in new INotifyPropertyChanged[]
        {
            Shell.Mods, Shell.ModDetail, Shell.ModDetail.Settings, Shell.ModDetail.Exclusions, Shell.ModDetail.Players, Shell.Others, Shell.OtherDetail,
            Shell.ServerOverview, Shell.ServerOverview.Backups, Shell.ServerRoles, Shell.ServerSettings, Shell.Help, Shell.Help.Installation, Shell.Help.Log, Shell.Help.Report,
        })
            Watch(part);
    }

    public ShellViewModel Shell { get; }
    public FakeDesktop Desktop { get; } = new();

    /// <summary>Opens the window for prepared folders. Without any it finds nothing.</summary>
    public static async Task<TestWindow> Open(params TestInstall[] installs)
    {
        string dataRoot = installs.Length > 0 ? installs[0].DataRoot : TestFolder.New("window");
        JsonObject settings = new() { ["schema"] = 1 };
        foreach (TestInstall install in installs)
            settings[install.Install.Side.Id()] = install.Folder;
        if (installs.Length > 0)
            settings["side"] = installs[0].Install.Side.Id();
        Core.Files.WriteAtomic(Path.Combine(dataRoot, "EnshroudedModloader", "launcher.json"), Documents.ToBytes(settings));
        return await Open(dataRoot, null);
    }

    public static async Task<TestWindow> Open(string dataRoot, string? steamPath)
    {
        TestWindow window = new(dataRoot, steamPath);
        await window.Shell.StartAsync();
        return window;
    }

    /// <summary>Presses a button and waits until everything is done.</summary>
    public async Task Press(object owner, string command)
    {
        PropertyInfo property = owner.GetType().GetProperty(command) ?? throw new InvalidOperationException($"{owner.GetType().Name} has no {command}");
        Pressed.Add($"{property.DeclaringType!.Name}.{command}");
        ICommand button = (ICommand)property.GetValue(owner)!;
        button.Execute(null);
        await Shell.Settled();
        // Between two steps of one action nothing runs for a moment.
        while (!button.CanExecute(null))
        {
            await Task.Delay(5);
            await Shell.Settled();
        }
    }

    /// <summary>Goes to a page of the navigation or a tab of the help.</summary>
    public async Task Show(PageViewModel page)
    {
        if (Shell.Help.Tabs.Contains(page))
        {
            await Shell.Help.Show(page);
        }
        else
        {
            Shell.SelectedEntry = Shell.Entries.Where(e => e.Page == page).MinBy(e => e.Side == Shell.Side ? 0 : 1)!;
        }
        await Shell.Settled();
        Check.That(Shell.SelectedPage.Shown == page || Shell.Help.SelectedTab == page, $"{page.Title} is not shown");
    }

    /// <summary>Opens a mod from the list with one of its tabs, else with the first one.</summary>
    public async Task ShowMod(string id, PageViewModel? part = null)
    {
        await Show(Shell.Mods);
        await Shell.ModDetail.Show(id, part);
        await Shell.Settled();
        Check.That(Shell.SelectedPage.Shown == Shell.ModDetail && Shell.ModDetail.SelectedTab == (part ?? Shell.ModDetail.Tabs[0]), $"{id} is not shown");
    }

    /// <summary>Accepts the open dialog.</summary>
    public async Task Accept()
    {
        Check.That(Shell.Dialog is { HasAccept: true, CanAccept: true }, "no dialog can be accepted");
        await Press(Shell.Dialog!, nameof(DialogViewModel.AcceptCommand));
    }

    /// <summary>Changes a value like a text field or a list does.</summary>
    public async Task Enter(Action change)
    {
        change();
        await Shell.Settled();
    }

    public async Task Answer(bool yes)
    {
        Check.That(Shell.HasQuestion, "no question is open");
        await Press(Shell.Question!, yes ? nameof(Question.YesCommand) : nameof(Question.NoCommand));
        Check.That(!Shell.HasQuestion);
    }

    public void Says(string part, Tone tone)
    {
        Check.That(Shell.Message != null, $"no message, expected „{part}“");
        Check.That(Shell.Message!.Text.Contains(part), $"message is „{Shell.Message.Text}“, expected „{part}“");
        Check.Equal(tone, Shell.Message.Tone);
    }

    // The window may only be told about changes on its own thread.
    private void Watch(INotifyPropertyChanged source) => source.PropertyChanged += (_, e) =>
    {
        if (Environment.CurrentManagedThreadId != thread)
            throw new InvalidOperationException($"{source.GetType().Name}.{e.PropertyName} changed on another thread");
    };
}
