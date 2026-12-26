using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Everything about one mod, in the place of the list. Its tabs depend on what the mod brings along.</summary>
public sealed class ModDetailViewModel : TabbedPageViewModel
{
    private string mod = "";
    private ModRow? row;

    internal ModDetailViewModel(ShellViewModel shell) : base(shell, "Mod")
    {
        Settings = new SettingsViewModel(shell);
        Exclusions = new ExclusionsViewModel(shell);
        Players = new PlayersViewModel(shell);
    }

    public SettingsViewModel Settings { get; }
    public ExclusionsViewModel Exclusions { get; }
    public PlayersViewModel Players { get; }

    /// <summary>State and switch of the mod, the same as in the list. Null until the list has been read.</summary>
    public ModRow? Row { get => row; private set => Set(ref row, value); }

    /// <summary>True if there is anything to show about a mod.</summary>
    internal static bool HasParts(Manifest? manifest) => manifest != null && (manifest.SettingsFile != null || HasExclusions(manifest) || HasPlayers(manifest));

    /// <summary>Opens a mod with this part, else with its first one.</summary>
    internal Task Show(string id, PageViewModel? part = null)
    {
        mod = id;
        Settings.Choose(id);
        // Known already, so that nothing jumps when the page has been read.
        Manifest? manifest = Shell.State?.Mods.FirstOrDefault(m => m.Id == id)?.Manifest;
        Title = manifest?.Name ?? id;
        Tabs = PartsOf(manifest);
        Row = Shell.Mods.Rows.FirstOrDefault(r => r.Id == id);
        SelectedTab = part ?? Tabs.FirstOrDefault();
        return Shell.Mods.Open(this);
    }

    internal override Action Read(TargetState state)
    {
        Manifest? manifest = state.Mods.FirstOrDefault(m => m.Id == mod)?.Manifest;
        IReadOnlyList<PageViewModel> parts = PartsOf(manifest);
        if (parts.Count == 0)
            return () => NotReady = "Diese Mod ist nicht mehr da.";
        // The same choice as in Tabs.
        Action show = (SelectedTab is { } chosen && parts.Contains(chosen) ? chosen : parts[0]).Read(state);
        return () =>
        {
            NotReady = "";
            Title = manifest!.Name;
            Row = Shell.Mods.Rows.FirstOrDefault(r => r.Id == mod);
            Tabs = parts;
            show();
        };
    }

    // For whom the server collects comes first: without it the settings do nothing.
    private IReadOnlyList<PageViewModel> PartsOf(Manifest? manifest)
    {
        List<PageViewModel> parts = new();
        if (manifest != null && HasPlayers(manifest))
            parts.Add(Players);
        if (manifest?.SettingsFile != null)
            parts.Add(Settings);
        if (manifest != null && HasExclusions(manifest))
            parts.Add(Exclusions);
        return parts;
    }

    private static bool HasExclusions(Manifest manifest) => manifest.Panels.Contains("loot-exclusions");
    private static bool HasPlayers(Manifest manifest) => manifest.Panels.Contains("loot-server-players");
}
