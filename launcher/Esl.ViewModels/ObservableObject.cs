using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;

namespace Esl.ViewModels;

/// <summary>Tells the window which value changed.</summary>
public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string name = "")
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        Raise(name);
        return true;
    }

    protected void Raise(params string[] names)
    {
        foreach (string name in names)
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}

/// <summary>An action for a button. Whether the button can be used is a property of its own next to it.</summary>
public sealed class Command : ICommand
{
    private readonly Func<Task> action;
    private readonly bool oneAtATime;
    private bool isRunning;

    /// <summary>oneAtATime: a second click while the first still works does nothing. For everything that must not happen twice.</summary>
    public Command(Func<Task> action, bool oneAtATime = false)
    {
        this.action = action;
        this.oneAtATime = oneAtATime;
    }

    public Command(Action action) : this(() =>
    {
        action();
        return Task.CompletedTask;
    })
    { }

    public event EventHandler? CanExecuteChanged;

    public bool CanExecute(object? parameter) => !(oneAtATime && isRunning);

    public async void Execute(object? parameter)
    {
        if (!CanExecute(parameter))
            return;
        SetRunning(true);
        try
        {
            await action();
        }
        finally
        {
            SetRunning(false);
        }
    }

    private void SetRunning(bool value)
    {
        isRunning = value;
        if (oneAtATime)
            CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
