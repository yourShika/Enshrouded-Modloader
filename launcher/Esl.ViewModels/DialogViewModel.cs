namespace Esl.ViewModels;

/// <summary>
/// A dialog inside the window (Shell.Open). The window draws title, problem and buttons, a DataTemplate for the
/// class draws what is between them. Enter accepts, Esc closes, the first input gets the focus.
/// </summary>
public abstract class DialogViewModel : ObservableObject
{
    private bool canAccept = true;
    private bool isIdle = true;
    private string problem = "";

    protected DialogViewModel(ShellViewModel shell, string title)
    {
        Shell = shell;
        Title = title;
        AcceptCommand = new Command(() => CanAccept ? AcceptAsync() : Task.CompletedTask, oneAtATime: true);
        ExtraCommand = new Command(ExtraAsync, oneAtATime: true);
        CloseCommand = new Command(() =>
        {
            if (IsIdle)
                Close();
        });
    }

    public ShellViewModel Shell { get; }
    public string Title { get; }

    /// <summary>The button that does it, a verb. Empty: there is only the one to close.</summary>
    public virtual string AcceptText => "";
    public bool HasAccept => AcceptText.Length > 0;
    public string CloseText => HasAccept ? "Abbrechen" : "Schließen";

    /// <summary>A third button on the left, for example "Profil löschen …".</summary>
    public virtual string ExtraText => "";
    public bool HasExtra => ExtraText.Length > 0;

    public bool CanAccept { get => canAccept; protected set => Set(ref canAccept, value); }

    /// <summary>False while the dialog works. It cannot be closed then: nothing would be cancelled, and a refusal would be lost.</summary>
    public bool IsIdle { get => isIdle; private set => Set(ref isIdle, value); }

    /// <summary>Why it did not work. The dialog stays, so that it can be corrected.</summary>
    public string Problem
    {
        get => problem;
        protected set
        {
            Set(ref problem, value);
            Raise(nameof(HasProblem));
        }
    }

    public bool HasProblem => Problem.Length > 0;

    public Command AcceptCommand { get; }
    public Command ExtraCommand { get; }
    public Command CloseCommand { get; }

    protected virtual Task AcceptAsync() => Task.CompletedTask;
    protected virtual Task ExtraAsync() => Task.CompletedTask;

    internal void Close() => Shell.CloseDialog(this);

    /// <summary>Like Shell.RunAsync, but a refusal is said in the dialog and not behind it.</summary>
    internal async Task RunAsync(string busy, Func<Action?> work)
    {
        Problem = "";
        IsIdle = false;
        try
        {
            await Shell.RunAsync(busy, () =>
            {
                try
                {
                    return work();
                }
                catch (Exception e)
                {
                    return () => Problem = ShellViewModel.Failure(e);
                }
            });
        }
        finally
        {
            IsIdle = true;
        }
    }
}
