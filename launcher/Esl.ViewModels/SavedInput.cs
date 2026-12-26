namespace Esl.ViewModels;

/// <summary>
/// An input that is saved at once. While that happens it shows what the user entered. After a refusal, too,
/// then with the reason, so that it can be corrected.
/// </summary>
public sealed class SavedInput<T> : ObservableObject where T : notnull
{
    private readonly Func<T, Task<string>> save;
    private T saved;
    private T entered;
    private bool isEntered;
    private string error = "";
    private int number;

    /// <summary>save returns why it was refused, or nothing.</summary>
    internal SavedInput(T start, Func<T, Task<string>> save)
    {
        saved = entered = start;
        this.save = save;
    }

    public T Value
    {
        get => isEntered ? entered : saved;
        set
        {
            // A list sets null while its entries change.
            if (value is not null && !value.Equals(Value))
                Saving = SaveAsync(value);
        }
    }

    /// <summary>Why the input was not saved; empty if it was.</summary>
    public string Error { get => error; private set => Set(ref error, value); }

    /// <summary>Done as soon as the last input is saved or refused.</summary>
    internal Task Saving { get; private set; } = Task.CompletedTask;

    /// <summary>What the file holds now. Without a change nothing is raised: that would undo what is being typed.</summary>
    internal void Update(T next)
    {
        if (next.Equals(saved))
            return;
        saved = next;
        if (!isEntered)
            Raise(nameof(Value));
    }

    /// <summary>Goes back to what the file holds: the value was set in another way, or it cannot be corrected now.</summary>
    internal void Drop()
    {
        if (!isEntered)
            return;
        ++number;
        isEntered = false;
        Error = "";
        Raise(nameof(Value));
    }

    private async Task SaveAsync(T value)
    {
        int mine = ++number;
        entered = value;
        isEntered = true;
        // Now and not after saving: that would undo what is typed meanwhile.
        Raise(nameof(Value));
        string refusal = await save(value);
        // Something newer was entered meanwhile.
        if (mine != number)
            return;
        isEntered = refusal.Length > 0;
        Error = refusal;
        if (!Value.Equals(value))
            Raise(nameof(Value));
    }
}
