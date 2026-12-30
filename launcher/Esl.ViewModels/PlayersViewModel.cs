using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>For whom the server collects: for all players, and below it who has something of his own.</summary>
public sealed class PlayersViewModel : PageViewModel
{
    private IReadOnlyList<Notice> notices = Array.Empty<Notice>();
    private string introText = "";
    private string profileText = "";
    private bool isEmpty;
    private bool hasEveryone;

    internal PlayersViewModel(ShellViewModel shell) : base(shell, "Für wen?") => Everyone = new PlayerRow(this, ServerPermissions.Everyone);

    public string IntroText { get => introText; private set => Set(ref introText, value); }

    public string ProfileText { get => profileText; private set => Set(ref profileText, value); }

    /// <summary>Why nothing is collected although a player is switched on.</summary>
    public IReadOnlyList<Notice> Notices { get => notices; private set => Set(ref notices, value); }

    /// <summary>What counts for every player without settings of his own.</summary>
    public PlayerRow Everyone { get; }

    /// <summary>False for a mod before 2.1.0: it only collects for the players of the list.</summary>
    public bool HasEveryone { get => hasEveryone; private set => Set(ref hasEveryone, value); }

    public ObservableCollection<PlayerRow> Players { get; } = new();

    /// <summary>The server has not seen anybody yet.</summary>
    public bool IsEmpty { get => isEmpty; private set => Set(ref isEmpty, value); }

    private const string UnknownProfile = "Der Server läuft, aber ESL Loader kann nicht sehen, mit welchem Profil.";

    /// <summary>What is wrong with the file and what the server does meanwhile; empty if it can be shown.</summary>
    internal static string WhyUnreadable(TargetState state, Profile profile)
    {
        (List<string> problems, string help) = new ServerPermissions(state.Install, profile.Id).Examine();
        // The help tells what a server with this file does.
        string running = state.RunningOther is (_, string other) ? $"Der Server läuft noch mit dem Profil „{other}“, also gilt, was dort steht. Um das zu ändern, wähle dieses Profil unter „Mods“. Hier geht es um „{profile.Name}“: "
            : state.IsProfileUnknown ? $"{UnknownProfile} Hier geht es um „{profile.Name}“: " : "";
        return problems.Count == 0 ? "" : $"{running}Für wen der Server sammelt, kann hier nicht gezeigt werden. {string.Join(" ", problems)} {help}".TrimEnd();
    }

    internal override Action Read(TargetState state)
    {
        if (state.Install.Side == Side.Client || state.Active is not Profile profile || state.Mods.All(m => m.Id != ServerPermissions.ModId))
            return () => Reject("Das gehört zum Server-Teil von Loot Magnet. Er ist hier nicht installiert.");
        if (WhyUnreadable(state, profile) is { Length: > 0 } reason)
            return () => Reject(reason);
        ServerPermissions permissions = new(state.Install, profile.Id);
        ServerLimits limits = permissions.Limits();
        List<PlayerPermission> known = permissions.Players();
        PlayerPermission forAll = permissions.ForEveryone();
        IReadOnlyDictionary<string, string> names = permissions.Names();
        List<SeenPlayer> seen = permissions.Seen();
        ItemCatalog catalog = Shell.ReadItemNames(state.Install);
        (string Id, string Name)? running = state.RunningOther;
        List<PlayerPermission>? runningFor = running == null ? new List<PlayerPermission>() : ReadOther(state.Install, running.Value.Id);
        // The newest first. Not by anything that changes, else a row would move away from the mouse.
        List<(string Key, PlayerPermission? Permission, SeenPlayer? Seen)> players = known.Select(a => a.Key).Union(seen.Select(s => s.Key)).Union((runningFor ?? new()).Where(p => p.IsActive && p.Key != ServerPermissions.Everyone).Select(p => p.Key))
            .Select(k => (k, known.FirstOrDefault(a => a.Key == k), seen.FirstOrDefault(s => s.Key == k)))
            .OrderByDescending(p => p.Item3?.First, StringComparer.Ordinal).ThenBy(p => p.Item3?.Slot).ToList();
        List<Notice> found = forAll.IsActive || known.Any(p => p.IsActive) ? Obstacles(limits, running != null || state.IsProfileUnknown ? profile.Name : "") : new List<Notice>();
        if (running != null)
            found.Insert(0, new Notice($"Der Server läuft noch mit dem Profil „{running.Value.Name}“. Diese Seite gehört zu „{profile.Name}“: Was du hier änderst, gilt ab dem nächsten Start. Nur was du hier ausschaltest, geht auch dort aus."
                + (runningFor == null ? " Für wen er dort sammelt, lässt sich gerade nicht lesen." : ""), Tone.Attention));
        // One that is just starting will say it in a moment.
        else if (state.IsProfileUnknown && state.Phase != ServerPhase.Starting)
            found.Insert(0, new Notice($"{UnknownProfile} Diese Seite gehört zu „{profile.Name}“. Läuft er mit einem anderen Profil oder ohne Mods, gilt hier alles erst ab dem nächsten Start, auch das Ausschalten. "
                + "Soll der Server sofort nichts mehr sammeln, muss er gestoppt werden.", Tone.Attention));
        return () =>
        {
            NotReady = "";
            HasEveryone = permissions.KnowsEveryone;
            IntroText = HasEveryone ? "Was oben eingestellt ist, gilt für jeden, der auf deinen Server kommt. Einzelne Spieler kannst du darunter anders einstellen."
                : "Diese Version der Mod sammelt nur für Spieler, die du hier einschaltest. Jeder taucht in der Liste auf, sobald er einmal auf dem Server war. Für alle auf einmal geht es ab Loot Magnet Server 2.1.0.";
            ProfileText = $"Diese Seite gehört zum Profil „{profile.Name}“. Hast du mehrere Welten, nimm für jede ein eigenes Profil, sonst gilt sie in allen.";
            if (!Notices.Select(n => n.Text).SequenceEqual(found.Select(n => n.Text)))
                Notices = found;
            Everyone.Update(forAll, forAll, null, "", limits, catalog, state.IsRunning, IsOnThere(ServerPermissions.Everyone));
            Players.Sync(players, (row, p) => row.Key == p.Key, p => new PlayerRow(this, p.Key), (row, p) => row.Update(p.Permission, HasEveryone ? forAll : null, p.Seen,
                names.GetValueOrDefault(p.Key, ""), limits, catalog, state.IsRunning, IsOnThere(p.Key)));
            IsEmpty = Players.Count == 0;
        };

        // The name of the other profile if the server collects for him there.
        string IsOnThere(string key) => runningFor != null && Counts(runningFor, key) ? running!.Value.Name : "";
    }

    // The administrator may edit the file by hand and the server adds seen players.
    internal override IEnumerable<string> WatchedFiles(TargetState state) => state.Active is Profile profile
        ? new[] { profile.Id, state.RunningOther?.Id }.OfType<string>().Select(p => Path.Combine(state.Install.ConfigOf(p, ServerPermissions.ModId), "loot_server_settings.json"))
            .Append(Path.Combine(state.Install.DataOf(ServerPermissions.ModId), "seen_players.json"))
        : Array.Empty<string>();

    /// <summary>All players of this profile, and Everyone. Null if that cannot be read.</summary>
    private static List<PlayerPermission>? ReadOther(Installation install, string profile)
    {
        try
        {
            return ReadOf(new ServerPermissions(install, profile));
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static List<PlayerPermission> ReadOf(ServerPermissions permissions) => permissions.Players().Append(permissions.ForEveryone()).ToList();

    /// <summary>The entry of a player wins, else it is Everyone that counts.</summary>
    private static bool Counts(IReadOnlyList<PlayerPermission> all, string key) =>
        (all.FirstOrDefault(p => p.Key == key) ?? all.FirstOrDefault(p => p.Key == ServerPermissions.Everyone))?.IsActive == true;

    /// <summary>
    /// Off has to mean off: it ends in the profile that the server runs with, too, and there first, because that is
    /// what counts now. who: "Beispiel" or "alle Spieler".
    /// </summary>
    internal Task SwitchOff(string key, string who)
    {
        TargetState state = Shell.State!;
        return Shell.RunAsync("Wird gespeichert …", () =>
        {
            Profile profile = state.RequireProfile();
            Message? done = state.IsProfileUnknown ? new Message($"Für {who} ist das Einsammeln im Profil „{profile.Name}“ ausgeschaltet. {ServerPermissions.AppliesWhen}", Tone.Attention) : null;
            if (state.RunningOther is (string id, string name))
            {
                try
                {
                    ServerPermissions there = new(state.Install, id);
                    if (Counts(ReadOf(there), key))
                    {
                        there.Disable(key);
                        done = new Message($"Für {who} ist das Einsammeln ausgeschaltet, auch im Profil „{name}“, mit dem der Server gerade läuft.", Tone.Good);
                    }
                }
                catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
                {
                    done = new Message($"Für {who} ist das Einsammeln nur hier ausgeschaltet. Im Profil „{name}“, mit dem der Server gerade läuft, ging es nicht. Stoppe den Server, damit es dort aufhört. {FileErrors.TextOf(e)}", Tone.Attention);
                }
            }
            ServerPermissions here = new(state.Install, profile.Id);
            if (Counts(ReadOf(here), key))
                here.Disable(key);
            return done == null ? null : () => Shell.Show(done.Text, done.Tone);
        });
    }

    /// <summary>Applies one change to the newest content of the file.</summary>
    internal Task Change(Action<ServerPermissions> change) => Change(p =>
    {
        change(p);
        return null;
    });

    /// <summary>The change returns what the user has to know about it.</summary>
    internal Task Change(Func<ServerPermissions, Message?> change)
    {
        TargetState state = Shell.State!;
        return Shell.RunAsync("Wird gespeichert …", () =>
        {
            Message? done = change(new ServerPermissions(state.Install, state.RequireProfile().Id));
            return done == null ? null : () => Shell.Show(done.Text, done.Tone);
        });
    }

    /// <summary>What to say after a player or all were switched on: from when it counts, or why it does not yet.</summary>
    internal Message AfterEnabling(ServerPermissions permissions, string who)
    {
        string isOn = $"Für {who} ist das Einsammeln eingeschaltet.";
        ServerLimits limits = permissions.Limits();
        TargetState state = Shell.State!;
        ModStatus? mod = state.Status.Mods.FirstOrDefault(m => m.Id == ServerPermissions.ModId);
        bool isOnNext = state.Mode.On && state.Active?.IsEnabled(ServerPermissions.ModId) == true;
        return !limits.Enabled || limits.ObserveOnly ? new Message($"{isOn} Der Server sammelt aber noch nichts, der Grund steht oben auf der Seite.", Tone.Attention)
            : mod?.Kind == ModStatusKind.Off ? new Message($"{isOn} Die Mod selbst ist noch ausgeschaltet.", Tone.Attention)
            : state.Status.Running && !isOnNext ? new Message($"{isOn} Die Mod selbst ist ab dem nächsten Start ausgeschaltet.", Tone.Attention)
            // Not if something else will keep the mod from starting.
            : state.RunningOther != null && mod?.Kind is ModStatusKind.Loaded or ModStatusKind.WaitingForRestart or ModStatusKind.Enabled ? new Message($"Ab dem nächsten Start sammelt der Server für {who}.", Tone.Good)
            // It runs, but what it does cannot be seen.
            : state.IsProfileUnknown ? new Message($"{isOn} {ServerPermissions.AppliesWhen}", Tone.Good)
            : new Message(mod?.Kind == ModStatusKind.Loaded ? $"Der Server sammelt jetzt für {who}." : $"Sobald der Server mit dieser Mod startet, sammelt er für {who}.", Tone.Good);
    }

    /// <summary>profile: its name if the server runs with another one, or perhaps does. Then nothing can be said about the server itself.</summary>
    private List<Notice> Obstacles(ServerLimits limits, string profile)
    {
        List<Notice> found = new();
        if (!limits.Enabled)
            found.Add(new Notice(profile.Length > 0 ? $"Im Profil „{profile}“ ist das Einsammeln ganz ausgeschaltet. Mit diesem Profil sammelt der Server für niemanden." : "Das Einsammeln ist für den ganzen Server ausgeschaltet. So lange sammelt er für niemanden.", Tone.Attention, "Einschalten", new Command(() => Change(p => p.SetLimits(true, null, null, null)))));
        if (limits.ObserveOnly)
            found.Add(new Notice(profile.Length > 0 ? $"Im Profil „{profile}“ ist „Nur prüfen“ eingeschaltet. Mit diesem Profil sammelt der Server für niemanden." : "„Nur prüfen“ ist eingeschaltet. So lange sammelt der Server für niemanden.", Tone.Attention, "Ausschalten", new Command(() => Change(p => p.SetLimits(null, false, null, null)))));
        return found;
    }

    private void Reject(string reason)
    {
        NotReady = reason;
        Players.Clear();
    }
}

/// <summary>What the server may collect at most, for all players together.</summary>
public sealed class ServerLimitsViewModel : ObservableObject
{
    private readonly PlayersViewModel page;
    private double maxRadius;

    internal ServerLimitsViewModel(PlayersViewModel page)
    {
        this.page = page;
        Categories = CategoryRow.All((id, on) => page.Change(p => p.SetLimitCategory(id, on)));
    }

    public IReadOnlyList<CategoryRow> Categories { get; }

    public double MaxRadius
    {
        get => maxRadius;
        set
        {
            if (value != maxRadius)
                _ = SaveAsync(value);
        }
    }

    internal void Update(ServerLimits limits)
    {
        Set(ref maxRadius, limits.MaxRadius, nameof(MaxRadius));
        foreach (CategoryRow category in Categories)
            category.Update(limits.Categories.Contains(category.Id));
    }

    private async Task SaveAsync(double value)
    {
        await page.Change(p => p.SetLimits(null, null, null, value));
        // After a refusal the slider goes back.
        Raise(nameof(MaxRadius));
    }
}

/// <summary>One kind of thing to collect, for the server or for one player.</summary>
public sealed class CategoryRow : ObservableObject
{
    private const double NormalRadius = 6;

    private readonly Func<string, double?, Task>? saveRadius;
    private readonly bool isForEveryone;
    private double? own;

    private CategoryRow(Choice category, Func<string, bool, Task> toggle, Func<string, double?, Task>? saveRadius, bool isForEveryone)
    {
        this.isForEveryone = isForEveryone;
        Id = category.Id;
        Label = category.Name;
        this.saveRadius = saveRadius;
        ToggleCommand = new Command(() => toggle(Id, !IsOn));
        ResetCommand = new Command(() => saveRadius?.Invoke(Id, null) ?? Task.CompletedTask);
    }

    /// <summary>Without the kind that the server part cannot collect: a switch without effect only confuses.</summary>
    internal static IReadOnlyList<CategoryRow> All(Func<string, bool, Task> toggle, Func<string, double?, Task>? saveRadius = null, bool isForEveryone = false) =>
        Texts.Categories.Where(c => c.Id != ServerPermissions.WithoutEffect).Select(c => new CategoryRow(c, toggle, saveRadius, isForEveryone)).ToList();

    internal string Id { get; }
    public string Label { get; }
    public bool IsOn { get; private set; }
    /// <summary>False if it is switched off for the whole server.</summary>
    public bool IsAllowed { get; private set; } = true;
    public bool HasRadius => IsOn && IsAllowed;
    public string Note => !IsAllowed ? "Auf diesem Server nicht erlaubt, siehe „Einstellungen“."
        : saveRadius == null ? ""
        : Id == "ground_pickables" ? isForEveryone ? "Nur bei Spielern, die in ihrem Spiel das automatische Aufheben an haben." : "Nur wenn er in seinem Spiel das automatische Aufheben an hat."
        : Id == "world_chests" ? "Jede Truhe gibt es nur einmal für alle: Wer zuerst in der Nähe ist, bekommt den Inhalt." : "";
    public string RadiusName => $"Reichweite in Metern: {Label}";
    public Command ToggleCommand { get; }
    public Command ResetCommand { get; }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Label;

    /// <summary>The range has a value of its own. A new player has none.</summary>
    public bool IsChanged => own != null;
    public double Maximum { get; private set; } = 12;

    /// <summary>In metres, never more than the server allows.</summary>
    public double Radius
    {
        get => Math.Min(own ?? NormalRadius, Maximum);
        set
        {
            if (value != Radius && saveRadius != null)
                _ = SaveAsync(saveRadius, value);
        }
    }

    private async Task SaveAsync(Func<string, double?, Task> save, double value)
    {
        await save(Id, value);
        // After a refusal the slider goes back.
        Raise(nameof(Radius));
    }

    internal void Update(bool isOn, bool isAllowed = true, double? radius = null, double maximum = 12)
    {
        IsOn = isOn;
        IsAllowed = isAllowed;
        own = radius;
        // The file takes no more for chests.
        Maximum = Id == "world_chests" ? Math.Min(maximum, 8) : maximum;
        Raise("");
    }
}

/// <summary>
/// A player that the server has seen or that has settings of his own, or with the key ServerPermissions.Everyone
/// all others. The key of a player is personal data and stays here.
/// </summary>
public sealed class PlayerRow : ObservableObject
{
    private readonly PlayersViewModel page;
    private PlayerPermission? permission;
    private PlayerPermission? forAll;
    private bool hasChoice;
    private string label = "";
    private SeenPlayer? seen;
    private bool isServerOn;
    private string runningProfile = "";
    private bool isOpen;

    internal PlayerRow(PlayersViewModel page, string key)
    {
        this.page = page;
        Key = key;
        ToggleCommand = new Command(Toggle);
        SwitchOffThereCommand = new Command(() => page.SwitchOff(Key, Name));
        OwnCommand = new Command(() => page.Change(p => p.Enable(Key)));
        ForgetCommand = new Command(() => page.Change(p => p.Remove(Key)));
        Categories = CategoryRow.All((id, on) => page.Change(p => p.SetCategory(Key, id, on)),
            (id, radius) => page.Change(p => p.Set(Key, null, new Dictionary<string, double?> { [id] = radius }, null)), IsEveryone);
        Picker = new ItemPickerViewModel(items => Exclude(items.Select(i => i.Id).ToList(), add: true));
    }

    internal string Key { get; }
    private bool IsEveryone => Key == ServerPermissions.Everyone;

    public string Name => IsEveryone ? "alle Spieler" : label.Length > 0 ? label : seen != null ? $"Spieler auf Platz {seen.Slot}" : $"Spieler {Key[..6]}…{Key[^4..]}";
    public string SwitchName => $"Für {Name} einsammeln";

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;

    /// <summary>A note of the administrator, for example the name of the friend.</summary>
    public string Label
    {
        get => label;
        set
        {
            if (value != null && value.Trim() != label)
                _ = SaveLabelAsync(value.Trim());
        }
    }

    private async Task SaveLabelAsync(string next)
    {
        await page.Change(p => p.SetLabel(Key, next));
        // After a refusal the old one stands there again.
        Raise(nameof(Label));
    }

    /// <summary>A server that went off leaves its last list behind, so it alone does not say who is there.</summary>
    public string SeenText => seen == null ? "War noch nicht auf diesem Server" : seen.Online && isServerOn ? "Gerade auf dem Server" : $"Zuletzt da: {Texts.Time(seen.Last)}";

    public string RightsProblem => IsActive && seen is { MayOpenInventories: false }
        ? "Seine Rolle auf dem Server hat zu wenig Rechte. Er bekommt nur, was lose am Boden liegt, nichts von Gegnern, aus Truhen oder von Pflanzen." : "";

    /// <summary>The server collects for him, with his own settings or with those for all.</summary>
    public bool IsActive => (permission ?? forAll)?.IsActive ?? false;

    /// <summary>Whose settings count. Empty if the mod only knows single players.</summary>
    public string SourceText
    {
        get
        {
            string nothing = IsActive && !hasChoice ? " Darin ist nichts ausgewählt, also sammelt der Server so nichts." : "";
            if (IsEveryone)
                return IsActive ? "Gilt für jeden, der unten nichts Eigenes hat." + nothing : "Ausgeschaltet. Gesammelt wird nur für Spieler, die du unten einschaltest.";
            if (forAll == null)
                return nothing.Trim();
            if (permission?.IsListedTwice == true)
                return $"Er {ServerPermissions.TwiceReason} „Wieder einstellen wie alle“ unter „Name und Einzelheiten“ behebt das.";
            return permission == null ? "Es gilt, was für alle eingestellt ist." + nothing
                : permission.IsActive ? "Hat eigene Einstellungen." + nothing : "Für ihn ausgeschaltet, egal was für alle eingestellt ist.";
        }
    }

    /// <summary>He is off here, but the server runs with another profile and goes on collecting for him.</summary>
    public string StillOnText => !IsActive && runningProfile.Length > 0 ? $"Im Profil „{runningProfile}“, mit dem der Server gerade läuft, {(IsEveryone ? "sammelt er noch für alle Spieler" : "ist er noch eingeschaltet")}." : "";
    public string SwitchOffThereName => $"Für {Name} im Profil „{runningProfile}“ ausschalten";

    /// <summary>There is something to set for him alone.</summary>
    public bool HasDetails => permission is { IsListedTwice: false } && (permission.IsActive || (!IsEveryone && permission.Categories.Count > 0));

    /// <summary>What counts for all counts for him, too, and he can get settings of his own.</summary>
    public bool CanGetOwn => !IsEveryone && permission == null && IsActive;
    public string OwnName => $"Eigene Einstellungen für {Name}";

    /// <summary>He can go back to what counts for all.</summary>
    public bool CanForget => !IsEveryone && permission != null && forAll != null;
    public string ForgetName => $"{Name} wieder einstellen wie alle";

    /// <summary>The part below the row is open. It stays so when the page is read again.</summary>
    public bool IsOpen { get => isOpen; set => Set(ref isOpen, value); }

    public IReadOnlyList<CategoryRow> Categories { get; }
    public ObservableCollection<ItemRow> Exclusions { get; } = new();
    public string ExclusionsTitle => Exclusions.Count == 0 ? "Nie einsammeln" : $"Nie einsammeln ({Exclusions.Count})";
    public ItemPickerViewModel Picker { get; }

    public Command ToggleCommand { get; }
    public Command SwitchOffThereCommand { get; }
    public Command OwnCommand { get; }
    public Command ForgetCommand { get; }

    /// <summary>
    /// everyone: what counts for him without settings of his own, null if the mod does not know that. activeIn: the name
    /// of the other profile that the server runs with, if this player is on there.
    /// </summary>
    internal void Update(PlayerPermission? nextPermission, PlayerPermission? everyone, SeenPlayer? nextSeen, string nextLabel, ServerLimits limits, ItemCatalog catalog, bool isRunning, string activeIn)
    {
        bool isRenamed = label != nextLabel;
        label = nextLabel;
        forAll = everyone;
        hasChoice = (nextPermission ?? everyone)?.HasChoice(limits) == true;
        isServerOn = isRunning;
        runningProfile = activeIn;
        permission = nextPermission;
        seen = nextSeen;
        foreach (CategoryRow category in Categories)
        {
            category.Update(permission?.Categories.Contains(category.Id) ?? false, limits.Categories.Contains(category.Id),
                permission != null && permission.Radii.TryGetValue(category.Id, out double own) ? own : null, limits.MaxRadius);
        }
        IReadOnlyList<string> exclude = permission?.Exclude ?? Array.Empty<string>();
        ItemRow.Sync(Exclusions, exclude.Select(i => (i, "")), catalog, ids => Exclude(ids, add: false));
        Picker.Show(catalog, exclude.ToHashSet());
        Raise(nameof(Name), nameof(SwitchName), nameof(SeenText), nameof(RightsProblem), nameof(IsActive), nameof(HasDetails), nameof(StillOnText), nameof(SwitchOffThereName),
            nameof(SourceText), nameof(CanGetOwn), nameof(OwnName), nameof(CanForget), nameof(ForgetName), nameof(ExclusionsTitle));
        // Without a change this would undo what is being typed.
        if (isRenamed)
            Raise(nameof(Label));
    }

    private Task Exclude(IReadOnlyList<string> items, bool add) => page.Change(p =>
    {
        foreach (string item in items)
            p.Exclude(Key, item, add);
    });

    private Task Toggle() => IsActive ? page.SwitchOff(Key, Name) : page.Change(p =>
    {
        p.Enable(Key);
        return page.AfterEnabling(p, Name);
    });
}
