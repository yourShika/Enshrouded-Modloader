using Esl.Core;

namespace Esl.ViewModels;

/// <summary>
/// What the window shows next to the navigation. A page can show another one in its place (Open), for example
/// the settings of a mod instead of the list of mods; that one then has a button back.
/// </summary>
public abstract class PageViewModel : ObservableObject
{
    private string title;
    private string notReady = "";
    private PageViewModel? detail;
    private PageViewModel? parent;

    protected PageViewModel(ShellViewModel shell, string title)
    {
        Shell = shell;
        this.title = title;
        // The key for it also works while something lies above the page.
        BackCommand = new Command(() => parent != null && shell.IsFree ? parent.Close() : Task.CompletedTask);
    }

    public ShellViewModel Shell { get; }

    public string Title { get => title; protected set => Set(ref title, value); }

    /// <summary>Why the page has nothing to show, and what to do; empty if it has.</summary>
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

    // --- a page in the place of this one ---

    public PageViewModel? Detail
    {
        get => detail;
        private set
        {
            if (detail != null)
                detail.Parent = null;
            Set(ref detail, value);
            if (value != null)
                value.Parent = this;
            Raise(nameof(Shown));
        }
    }

    /// <summary>What is on the screen: the detail if there is one, else the page itself.</summary>
    public PageViewModel Shown => Detail?.Shown ?? this;

    /// <summary>The page that the button back leads to.</summary>
    public PageViewModel? Parent
    {
        get => parent;
        private set
        {
            Set(ref parent, value);
            Raise(nameof(HasParent));
        }
    }

    public bool HasParent => Parent != null;

    /// <summary>A tab of another page: that one shows the title.</summary>
    public bool IsTab { get; internal set; }

    /// <summary>Leaves a detail. Does nothing on a page of the navigation.</summary>
    public Command BackCommand { get; }

    /// <summary>Shows another page in the place of this one.</summary>
    internal Task Open(PageViewModel page)
    {
        Detail = page;
        return Shell.RefreshAsync();
    }

    /// <summary>Back to the page itself.</summary>
    internal Task Close()
    {
        if (Detail == null)
            return Task.CompletedTask;
        LeaveDetail();
        return Shell.RefreshAsync();
    }

    /// <summary>Like Close, for a caller that reads again anyway.</summary>
    internal void LeaveDetail() => Detail = null;

    // --- reading ---

    /// <summary>
    /// Reads what the page shows, in the background. The returned action puts it into the properties and
    /// runs where the window lives.
    /// </summary>
    internal abstract Action Read(TargetState state);

    /// <summary>True for a page that has something to say without a game folder. For all others the window says that it is missing.</summary>
    public virtual bool WorksWithoutInstall => false;

    /// <summary>Read without a game folder.</summary>
    internal virtual Action ReadWithoutInstall() => () => NotReady = "Dafür braucht ESL Loader zuerst den Ordner des Spiels oder des Servers.";

    /// <summary>Files that another program may change while the page is open.</summary>
    internal virtual IEnumerable<string> WatchedFiles(TargetState state) => Array.Empty<string>();

    /// <summary>The page and everything that is open in it, outermost first.</summary>
    internal IEnumerable<PageViewModel> Chain() => Detail == null ? new[] { this } : Detail.Chain().Prepend(this);
}

/// <summary>A page with tabs. Only the chosen tab is read.</summary>
public abstract class TabbedPageViewModel : PageViewModel
{
    private IReadOnlyList<PageViewModel> tabs = Array.Empty<PageViewModel>();
    private PageViewModel? selectedTab;

    protected TabbedPageViewModel(ShellViewModel shell, string title) : base(shell, title) { }

    /// <summary>Setting them chooses the first one if the chosen one is gone.</summary>
    public IReadOnlyList<PageViewModel> Tabs
    {
        get => tabs;
        protected set
        {
            if (tabs.SequenceEqual(value))
                return;
            foreach (PageViewModel tab in value)
                tab.IsTab = true;
            Set(ref tabs, value);
            Raise(nameof(HasSeveralTabs));
            if (selectedTab == null || !value.Contains(selectedTab))
                selectedTab = value.FirstOrDefault();
            Raise(nameof(SelectedTab));
        }
    }

    /// <summary>One tab alone needs no row of tabs.</summary>
    public bool HasSeveralTabs => Tabs.Count > 1;

    public PageViewModel? SelectedTab
    {
        get => selectedTab;
        set
        {
            if (value != null && Tabs.Contains(value) && Set(ref selectedTab, value))
                _ = Shell.RefreshAsync();
        }
    }

    internal override Action Read(TargetState state) => SelectedTab?.Read(state) ?? (() => { });

    internal override Action ReadWithoutInstall() => SelectedTab?.ReadWithoutInstall() ?? (() => { });

    internal override IEnumerable<string> WatchedFiles(TargetState state) => SelectedTab?.WatchedFiles(state) ?? Array.Empty<string>();
}
