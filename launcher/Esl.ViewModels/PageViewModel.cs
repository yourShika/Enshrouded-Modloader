using Esl.Core;

namespace Esl.ViewModels;

/// <summary>One entry of the navigation.</summary>
public abstract class PageViewModel : ObservableObject
{
    private string notReady = "";

    protected PageViewModel(ShellViewModel shell, string title)
    {
        Shell = shell;
        Title = title;
    }

    public string Title { get; }

    /// <summary>Why the page has nothing to show; empty if it has.</summary>
    public string NotReady
    {
        get => notReady;
        protected set
        {
            if (Set(ref notReady, value))
                Raise(nameof(IsReady));
        }
    }

    public bool IsReady => NotReady.Length == 0;

    protected ShellViewModel Shell { get; }

    public virtual bool IsFor(Side side) => true;

    /// <summary>
    /// Reads what the page shows, in the background. The returned action puts it into the properties and
    /// runs where the window lives.
    /// </summary>
    internal abstract Action Read(TargetState state);

    /// <summary>Files that another program may change while the page is open.</summary>
    internal virtual IEnumerable<string> WatchedFiles(TargetState state) => Array.Empty<string>();
}
