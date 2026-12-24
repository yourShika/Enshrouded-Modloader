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
    private readonly Func<object?, Task> action;

    public Command(Func<object?, Task> action) => this.action = action;

    public Command(Func<Task> action) : this(_ => action()) { }

    public Command(Action action) : this(_ =>
    {
        action();
        return Task.CompletedTask;
    })
    { }

    event EventHandler? ICommand.CanExecuteChanged
    {
        add { }
        remove { }
    }

    public bool CanExecute(object? parameter) => true;

    public async void Execute(object? parameter) => await action(parameter);
}
