using Esl.Core;

namespace Esl.ViewModels;

/// <summary>
/// A page about enshrouded_server.json. The running server writes that file, too, so then the page can only be read.
/// Every change is saved at once.
/// </summary>
public abstract class ServerFileViewModel : PageViewModel
{
    private bool hasSettings;
    private bool isMissing;
    private bool isLocked;
    private IReadOnlyList<Notice> notices = Array.Empty<Notice>();

    private protected ServerFileViewModel(ShellViewModel shell, string title) : base(shell, title) =>
        OverviewCommand = new Command(() => Shell.GoTo(Shell.ServerOverview));

    /// <summary>The file was read, so there is something to show.</summary>
    public bool HasSettings { get => hasSettings; private set => Set(ref hasSettings, value); }

    /// <summary>The server has no settings yet: it has to be set up first.</summary>
    public bool IsMissing { get => isMissing; private set => Set(ref isMissing, value); }

    /// <summary>The server runs.</summary>
    public bool IsLocked
    {
        get => isLocked;
        private set
        {
            if (Set(ref isLocked, value))
                Raise(nameof(CanChange));
        }
    }

    public bool CanChange => !IsLocked;

    public IReadOnlyList<Notice> Notices
    {
        get => notices;
        private set
        {
            if (!notices.SequenceEqual(value))
                Set(ref notices, value);
        }
    }

    /// <summary>The way to the place where the server is set up.</summary>
    public Command OverviewCommand { get; }

    internal sealed override Action Read(TargetState state)
    {
        ServerSettings settings = ServerConfig.Read(state.Install);
        bool isReadable = settings.Exists && settings.Problem.Length == 0;
        List<Notice> remarks = settings.Problems.Select(p => new Notice($"So startet der Server nicht: {p}", Tone.Problem)).ToList();
        if (state.IsRunning)
            remarks.Insert(0, new Notice(Texts.StopFirst(state), Tone.Attention));
        return () =>
        {
            NotReady = settings.Problem;
            IsMissing = !settings.Exists;
            IsLocked = state.IsRunning;
            Notices = remarks;
            if (isReadable)
                Show(settings);
            // Nobody could correct a refused input now, and it would pass for what is in force.
            if (IsLocked)
                DropInputs();
            HasSettings = isReadable;
        };
    }

    private protected abstract void Show(ServerSettings settings);

    /// <summary>All inputs show again what the file holds.</summary>
    private protected abstract void DropInputs();

    internal override IEnumerable<string> WatchedFiles(TargetState state) => new[] { ServerConfig.PathOf(state.Install) };

    /// <summary>
    /// Changes the file. The work returns what to say about it and what else to do in the window. If the input
    /// itself is refused, the reason comes back for the place next to it. Everything else is said as a message.
    /// </summary>
    internal async Task<string> SaveAsync(Func<Installation, (string Done, Action? Then)> work)
    {
        if (Shell.State is not TargetState state)
            return "";
        string refusal = "";
        await Shell.RunAsync("Wird gespeichert …", () =>
        {
            try
            {
                (string done, Action? then) = work(state.Install);
                return () =>
                {
                    then?.Invoke();
                    Shell.Show(done, Tone.Good);
                };
            }
            catch (EslException e) when (e.Code == ExitCode.Usage)
            {
                refusal = e.Message;
                return null;
            }
        });
        // The user has gone on to another page and would not see it here.
        if (refusal.Length > 0 && Shell.SelectedPage.Shown != this)
            Shell.Show(refusal, Tone.Problem);
        return refusal;
    }

    internal Task<string> SaveAsync(string done, Action<Installation> work) => SaveAsync(install =>
    {
        work(install);
        return (done, null);
    });

    /// <summary>A number from 0 on as a list, and the present one if it is higher.</summary>
    internal static IReadOnlyList<Choice> Numbers(int first, int last, int present, string zero = "0") =>
        Enumerable.Range(first, Math.Max(0, last - first + 1)).Append(present).Distinct().Order().Select(n => ToChoice(n, zero)).ToList();

    internal static Choice ToChoice(int number, string zero = "0") => new($"{number}", number == 0 ? zero : $"{number}");
}
