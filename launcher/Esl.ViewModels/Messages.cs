namespace Esl.ViewModels;

/// <summary>Result of the last action, shown until the next one or until the user closes it.</summary>
public sealed record Message(string Text, Tone Tone);

/// <summary>A question inside the window. Nothing happens before the user answers.</summary>
public sealed class Question
{
    internal Question(string title, string text, string yesLabel, bool isDangerous, Command yes, Command no)
    {
        Title = title;
        Text = text;
        YesLabel = yesLabel;
        IsDangerous = isDangerous;
        YesCommand = yes;
        NoCommand = no;
    }

    public string Title { get; }
    public string Text { get; }
    public string YesLabel { get; }
    public bool IsDangerous { get; }
    public Command YesCommand { get; }
    public Command NoCommand { get; }
}

/// <summary>A remark above a page, with a button if something can be done about it.</summary>
public sealed record Notice(string Text, Tone Tone, string ActionText = "", Command? ActionCommand = null)
{
    public bool HasAction => ActionCommand != null;

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Text;
}
