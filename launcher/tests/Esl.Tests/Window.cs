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
    public string? Package { get; set; }
    public string? ReportFile { get; set; }
    public List<string> Opened { get; } = new();

    public string? AskFolder(string title) => Folder;
    public string? AskPackage() => Package;
    public string? AskReportFile(string suggestedName) => ReportFile;
    public void ShowFolder(string path) => Opened.Add(path);
    public void OpenUri(string uri) => Opened.Add(uri);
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
        foreach (PageViewModel page in new PageViewModel[] { Shell.Mods, Shell.Settings, Shell.Exclusions, Shell.Permissions, Shell.ProfileList, Shell.Packages, Shell.Others, Shell.Log, Shell.Diagnosis })
            Watch(page);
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
        Pressed.Add($"{owner.GetType().Name}.{command}");
        ((ICommand)property.GetValue(owner)!).Execute(null);
        await Shell.Settled();
    }

    /// <summary>Goes to a page, like a click on the navigation.</summary>
    public async Task Show(PageViewModel page)
    {
        Check.That(Shell.Pages.Contains(page), $"{page.Title} is not in the navigation");
        Shell.SelectedPage = page;
        await Shell.Settled();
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
