using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>For whom the server collects. Nobody is on before the administrator confirms the player's wish.</summary>
public sealed class PermissionsViewModel : PageViewModel
{
    private PlayerRow? selected;
    private string selectedKey = "";
    private bool isEnabled;
    private bool isObserveOnly;
    private string maxRadius = "";
    private string radiusError = "";
    private string profileText = "";

    internal PermissionsViewModel(ShellViewModel shell) : base(shell, "Freigaben")
    {
        EnabledCommand = new Command(() => Change(p => p.SetLimits(!isEnabled, null, null, null)));
        ObserveCommand = new Command(() => Change(p => p.SetLimits(null, !isObserveOnly, null, null)));
        ServerCommand = new Command(() => Shell.SelectServerCommand.Execute(null));
        Categories = Texts.Categories.Select(c => new CategoryRow(c, on =>
            Change(p => p.SetLimitCategory(c.Id, on)))).ToList();
    }

    /// <summary>Permissions live on the server only; on the client the page just says so.</summary>
    public string Heading => ServerPermissions.OnlyHere;
    public bool IsOnClient => Shell.IsClient;

    public string ProfileText { get => profileText; private set => Set(ref profileText, value); }

    // --- the whole server ---

    public bool IsEnabled { get => isEnabled; private set => Set(ref isEnabled, value); }
    public bool IsObserveOnly { get => isObserveOnly; private set => Set(ref isObserveOnly, value); }
    public IReadOnlyList<CategoryRow> Categories { get; }

    public string MaxRadius
    {
        get => maxRadius;
        set
        {
            if (value != null && value != maxRadius)
                _ = SaveMaxRadius(value);
        }
    }

    public string RadiusError { get => radiusError; private set => Set(ref radiusError, value); }

    // --- players ---

    public ObservableCollection<PlayerRow> Players { get; } = new();
    public bool HasNoPlayers => Players.Count == 0;

    public PlayerRow? SelectedPlayer
    {
        get => selected;
        set
        {
            if (value == null)
                return;
            selectedKey = value.Key;
            Set(ref selected, value);
        }
    }

    public Command EnabledCommand { get; }
    public Command ObserveCommand { get; }
    public Command ServerCommand { get; }

    internal override Action Read(TargetState state)
    {
        if (state.Install.Side == Side.Client)
            return () => Reject("");
        if (state.Active is not Profile profile || state.Mods.All(m => m.Id != ServerPermissions.ModId))
            return () => Reject("Freigaben gehören zum Server-Teil von Loot Magnet. Er ist hier nicht installiert.");
        ServerPermissions permissions = new(state.Install, profile.Id);
        (List<string> problems, string help) = permissions.Examine();
        if (problems.Count > 0)
            return () => Reject($"Die Freigaben können hier nicht gezeigt werden. {string.Join(" ", problems)} {help}".TrimEnd());
        ServerLimits limits = permissions.Limits();
        List<PlayerPermission> allowed = permissions.Players();
        List<SeenPlayer> seen = permissions.Seen();
        ItemCatalog catalog = Shell.ReadItemNames(state.Install);
        List<(string Key, PlayerPermission? Permission, SeenPlayer? Seen)> players = allowed.Select(a => a.Key).Union(seen.Select(s => s.Key))
            .Select(k => (k, allowed.FirstOrDefault(a => a.Key == k), seen.FirstOrDefault(s => s.Key == k)))
            .OrderByDescending(p => p.Item2?.IsActive == true).ThenByDescending(p => p.Item3?.Last, StringComparer.Ordinal).ToList();
        return () =>
        {
            NotReady = "";
            Raise(nameof(IsOnClient));
            ProfileText = $"Gilt für das Serverprofil „{profile.Name}“. Jede Welt braucht ein eigenes Profil, sonst gelten Freigaben auch in der anderen Welt.";
            IsEnabled = limits.Enabled;
            IsObserveOnly = limits.ObserveOnly;
            maxRadius = Texts.Number(limits.MaxRadius);
            foreach (CategoryRow category in Categories)
                category.Update(limits.Categories.Contains(category.Id), "", category.Id == ServerPermissions.WithoutEffect ? "In dieser Version ohne Wirkung." : "");
            Raise(nameof(IsEnabled), nameof(IsObserveOnly), nameof(MaxRadius));
            Players.Sync(players, (row, p) => row.Key == p.Key, p => new PlayerRow(this, p.Key), (row, p) => row.Update(p.Permission, p.Seen, limits, catalog));
            selected = Players.FirstOrDefault(p => p.Key == selectedKey) ?? Players.FirstOrDefault();
            Raise(nameof(SelectedPlayer), nameof(HasNoPlayers));
        };
    }

    // The administrator may edit the file by hand and the server adds seen players.
    internal override IEnumerable<string> WatchedFiles(TargetState state) => state.Active is Profile profile
        ? new[] { Path.Combine(state.Install.ConfigOf(profile.Id, ServerPermissions.ModId), "loot_server_settings.json"), Path.Combine(state.Install.DataOf(ServerPermissions.ModId), "seen_players.json") }
        : Array.Empty<string>();

    /// <summary>Applies one change to the newest content of the file.</summary>
    internal Task Change(Action<ServerPermissions> change, string done = "") => Change(p =>
    {
        change(p);
        return (done, Tone.Good);
    });

    internal Task Change(Func<ServerPermissions, (string Text, Tone Tone)> change)
    {
        TargetState state = Shell.State!;
        return Shell.RunAsync("Wird gespeichert …", () =>
        {
            (string done, Tone tone) = change(new ServerPermissions(state.Install, state.RequireProfile().Id));
            return () =>
            {
                if (done.Length > 0)
                    Shell.Show(done, tone);
            };
        });
    }

    private void Reject(string reason)
    {
        NotReady = reason;
        Raise(nameof(IsOnClient));
        Players.Clear();
    }

    private async Task SaveMaxRadius(string text)
    {
        if (Texts.ParseNumber(text) is not double radius)
        {
            RadiusError = "Bitte eine Zahl eingeben, zum Beispiel 8.";
            return;
        }
        RadiusError = "";
        await Change(p => p.SetLimits(null, null, null, radius));
    }
}

/// <summary>One kind of thing to collect, for the server or for one player.</summary>
public sealed class CategoryRow : ObservableObject
{
    private readonly Func<string, Task>? saveRadius;
    private string radius = "";

    internal CategoryRow(Choice category, Func<bool, Task> toggle, Func<string, Task>? saveRadius = null)
    {
        Id = category.Id;
        Label = category.Name;
        this.saveRadius = saveRadius;
        ToggleCommand = new Command(() => toggle(!IsOn));
    }

    internal string Id { get; }
    public string Label { get; }
    public bool IsOn { get; private set; }
    public string Note { get; private set; } = "";
    public Command ToggleCommand { get; }
    public string RadiusName => $"Reichweite in Metern: {Label}";

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Label;

    /// <summary>Own range of the player in metres; empty for the default.</summary>
    public string Radius
    {
        get => radius;
        set
        {
            if (value != null && value != radius && saveRadius != null)
                _ = saveRadius(value);
        }
    }

    internal void Update(bool isOn, string nextRadius, string note)
    {
        IsOn = isOn;
        radius = nextRadius;
        Note = note;
        Raise("");
    }
}

/// <summary>A player that the server has seen or that has a permission. The key is personal data and stays here.</summary>
public sealed class PlayerRow : ObservableObject
{
    private readonly PermissionsViewModel page;
    private PlayerPermission? permission;
    private SeenPlayer? seen;
    private bool hasAgreed;
    private ServerLimits? limits;

    internal PlayerRow(PermissionsViewModel page, string key)
    {
        this.page = page;
        Key = key;
        EnableCommand = new Command(Enable);
        DisableCommand = new Command(() => page.Change(p => p.Disable(Key), $"Der Server sammelt nicht mehr für {Name}."));
        Categories = Texts.Categories.Select(c => new CategoryRow(c,
            on => page.Change(p => p.SetCategory(Key, c.Id, on)),
            text => SaveRadius(c.Id, text))).ToList();
        Picker = new ItemPickerViewModel(items => page.Change(p =>
        {
            foreach (Exclusion item in items)
                p.Exclude(Key, item.Id, add: true);
        }));
    }

    private static readonly IReadOnlyDictionary<string, double?> NoRadius = new Dictionary<string, double?>();

    internal string Key { get; }

    /// <summary>The short form of the key: enough to tell players apart.</summary>
    public string ShortKey => $"{Key[..6]}…{Key[^4..]}";

    public string Name => permission?.Label is { Length: > 0 } label ? label : seen != null ? $"Spieler auf Platz {seen.Slot}" : $"Spieler {ShortKey}";

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;

    /// <summary>A note of the administrator, for example the name of the friend.</summary>
    public string Label
    {
        get => permission?.Label ?? "";
        set
        {
            if (value != null && permission != null && value != Label)
                _ = page.Change(p => p.Set(Key, null, NoRadius, value.Trim()));
        }
    }

    public string SeenText => seen == null ? "Auf diesem Server noch nicht gesehen." : seen.Online ? "Gerade online." : $"Zuletzt gesehen: {Texts.Time(seen.Last)}.";
    public string StatusText => IsActive ? limits switch
    {
        { Enabled: false } => "freigegeben, aber der Server-Teil ist aus",
        { ObserveOnly: true } => "freigegeben, aber der Server beobachtet nur",
        _ => "freigegeben",
    } : permission != null ? "ausgeschaltet" : "nicht freigegeben";
    public Tone Tone => !IsActive ? Tone.Neutral : limits is { Enabled: true, ObserveOnly: false } ? Tone.Good : Tone.Attention;

    public string RightsProblem => seen is { MayOpenInventories: false }
        ? "Die Rechte seiner Gruppe auf dem Server reichen nicht für Gegner, Truhen und Pflanzen. Für ihn wird nur Herumliegendes gesammelt." : "";

    public bool IsActive => permission?.IsActive ?? false;
    public bool IsInactive => !IsActive;
    /// <summary>Details can only be changed once the player is in the file.</summary>
    public bool HasDetails => permission != null;

    /// <summary>The mandatory tick. It counts for one release and is asked again the next time.</summary>
    public bool HasAgreed
    {
        get => hasAgreed;
        set => Set(ref hasAgreed, value);
    }

    public IReadOnlyList<CategoryRow> Categories { get; }
    public ObservableCollection<ItemRow> Exclusions { get; } = new();
    public ItemPickerViewModel Picker { get; }

    public Command EnableCommand { get; }
    public Command DisableCommand { get; }

    internal void Update(PlayerPermission? nextPermission, SeenPlayer? nextSeen, ServerLimits nextLimits, ItemCatalog catalog)
    {
        permission = nextPermission;
        seen = nextSeen;
        limits = nextLimits;
        foreach (CategoryRow category in Categories)
        {
            bool isAllowed = limits.Categories.Contains(category.Id);
            double? radius = permission != null && permission.Radii.TryGetValue(category.Id, out double own) ? own : null;
            category.Update(permission?.Categories.Contains(category.Id) ?? false, radius != null ? Texts.Number(radius.Value) : "",
                !isAllowed ? "Auf dem Server ausgeschaltet." : category.Id == ServerPermissions.WithoutEffect ? "In dieser Version ohne Wirkung."
                : radius > limits.MaxRadius ? $"Es gilt die Grenze des Servers: {Texts.Number(limits.MaxRadius)} m." : "");
        }
        Exclusions.Sync((permission?.Exclude ?? Array.Empty<string>()).Select(i => (Id: i, Name: ItemRow.NameOf(catalog, i))).ToList(),
            (row, item) => row.Id == item.Id && row.Name == item.Name,
            item => new ItemRow(item.Id, item.Name, new Command(() => page.Change(p => p.Exclude(Key, item.Id, add: false)))), (_, _) => { });
        Picker.Show(catalog, permission?.Exclude.ToHashSet() ?? new HashSet<string>());
        Raise("");
    }

    private async Task Enable()
    {
        bool agreed = HasAgreed;
        await page.Change(p =>
        {
            p.Enable(Key, agreed, null);
            string obstacle = p.WhyNothingIsCollected();
            return obstacle.Length > 0 ? ($"{Name} ist freigegeben. {obstacle}", Tone.Attention)
                : ($"{Name} ist freigegeben. {ServerPermissions.AppliesWhen}", Tone.Good);
        });
        HasAgreed = false;
    }

    private Task SaveRadius(string category, string text) => page.Change(p =>
    {
        double? radius = text.Trim().Length == 0 ? null
            : Texts.ParseNumber(text) ?? throw new EslException(ExitCode.Usage, "Bitte für die Reichweite eine Zahl eingeben, zum Beispiel 6. Ein leeres Feld steht für die Vorgabe.");
        p.Set(Key, null, new Dictionary<string, double?> { [category] = radius }, null);
    });
}
