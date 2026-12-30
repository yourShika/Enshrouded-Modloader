using System.Collections.ObjectModel;
using System.Runtime.CompilerServices;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>The installed mods with switch and state, and what stands in the way of a start.</summary>
public sealed class ModsViewModel : PageViewModel
{
    private readonly IReadOnlyList<ModTip> gameTips;
    private readonly IReadOnlyList<ModTip> serverTips;
    private IReadOnlyList<Notice> notices = Array.Empty<Notice>();
    private IReadOnlyList<Notice> elsewhere = Array.Empty<Notice>();
    private bool needsLoader;
    private bool isEmpty;

    internal ModsViewModel(ShellViewModel shell) : base(shell, "Mods")
    {
        NewProfileCommand = new Command(() => ProfileDialogViewModel.OpenNew(Shell), oneAtATime: true);
        EditProfileCommand = new Command(() => ProfileDialogViewModel.OpenActive(Shell));
        gameTips = new[]
        {
            new ModTip(shell, "Enshrouded Loot Magnet", "Sammelt Beute von selbst ein.", "Enshrouded-Loot-Magnet"),
            new ModTip(shell, "Enshrouded Minimap Plus", "Zeigt eine Minimap im Spiel.", "Enshrouded-Minimap-Plus"),
        };
        serverTips = new[]
        {
            new ModTip(shell, "Enshrouded Loot Magnet", "Sammelt auf dem Server Beute für alle Spieler. Sie müssen nichts installieren.", "Enshrouded-Loot-Magnet"),
        };
    }

    public ObservableCollection<ModRow> Rows { get; } = new();

    public IReadOnlyList<Notice> Notices { get => notices; private set => Show(ref notices, value); }

    /// <summary>Mods that run through other loaders, one line for each loader.</summary>
    public IReadOnlyList<Notice> Elsewhere { get => elsewhere; private set => Show(ref elsewhere, value); }

    /// <summary>Neither loader nor mods: the page explains the first step.</summary>
    public bool NeedsLoader { get => needsLoader; private set => Set(ref needsLoader, value); }

    /// <summary>The loader is there, but no mod yet.</summary>
    public bool IsEmpty { get => isEmpty; private set => Set(ref isEmpty, value); }

    /// <summary>What setting up means, for the page without a loader.</summary>
    public string SetUpHint => $"ESL Loader legt eine Datei in den {Shell.Side.FolderTitle()}, die deine Mods lädt. {Shell.Side.Subject()} selbst bleibt unverändert. Hast du schon die Zip-Datei einer Mod, ziehe sie einfach in dieses Fenster: Dann wird beides zusammen eingerichtet.";

    /// <summary>Where to get mods, for the page without any.</summary>
    public IReadOnlyList<ModTip> Tips => Shell.IsServer ? serverTips : gameTips;

    public string TipsHint => $"Lade dort unter „Assets“ die neueste Zip-Datei mit „{(Shell.IsServer ? "Server" : "esl")}“ im Namen herunter.";

    public Command NewProfileCommand { get; }
    /// <summary>Name and mods of the chosen profile, and deleting it.</summary>
    public Command EditProfileCommand { get; }

    internal override Action Read(TargetState state)
    {
        IReadOnlySet<(string, string)> quarantine = Quarantine.Read(state.Install);
        HashSet<string> locked = state.Mods.Where(m => quarantine.Contains((m.Id, m.EntrySha256))).Select(m => m.Id).ToHashSet();
        (List<Notice> found, bool saysPause) = FindNotices(state, locked);
        List<Notice> others = FindElsewhere(state);
        bool isForNobody = CollectsForNobody(state);
        return () =>
        {
            Notices = found;
            Elsewhere = others;
            // After a cut off installation nobody knows what is missing; the notice says what to do.
            bool isNothingThere = state.Mods.Count == 0 && state.CutOff.Pending.Length == 0;
            NeedsLoader = isNothingThere && !Shell.IsSetUp;
            IsEmpty = isNothingThere && Shell.IsSetUp;
            Raise(nameof(SetUpHint), nameof(Tips), nameof(TipsHint));
            Rows.Sync(state.Status.Mods, (row, mod) => row.Id == mod.Id, mod => new ModRow(Shell, mod.Id),
                (row, mod) => row.Update(mod, state, locked.Contains(mod.Id), saysPause, isForNobody && mod.Id == ServerPermissions.ModId));
        };
    }

    /// <summary>The server part of Loot Magnet does nothing if it is switched off for everybody, and "starts with the server" sounds like it does.</summary>
    private static bool CollectsForNobody(TargetState state)
    {
        // With another profile the row tells about that one.
        if (state.Install.Side != Side.Server || state.RunningOther != null || state.Active is not Profile profile || state.Mods.All(m => m.Id != ServerPermissions.ModId))
            return false;
        // Why a file cannot be read is said on the page of the players.
        return PlayersViewModel.WhyUnreadable(state, profile).Length == 0 && !new ServerPermissions(state.Install, profile.Id).CollectsForSomebody();
    }

    // The same notices again would only take the focus from their buttons.
    private void Show(ref IReadOnlyList<Notice> shown, IReadOnlyList<Notice> found, [CallerMemberName] string name = "")
    {
        if (!shown.Select(n => (n.Text, n.Tone)).SequenceEqual(found.Select(n => (n.Text, n.Tone))))
            Set(ref shown, found, name);
    }

    /// <summary>What concerns the whole page. SaysPause: also why the mods are paused, so the rows need not repeat it.</summary>
    private (List<Notice> Found, bool SaysPause) FindNotices(TargetState state, HashSet<string> locked)
    {
        List<Notice> found = new();
        bool saysPause = true, hasLoader = state.Proxy is ProxyState.Ours or ProxyState.Off;
        string program = state.Install.Side.Subject();
        if (state.CutOff.Pending.Length > 0)
            found.Add(new Notice(state.CutOff.Pending, Tone.Problem));
        if (state.LedgerProblem.Length > 0)
            found.Add(new Notice(state.LedgerProblem, Tone.Problem));
        if (state.Proxy == ProxyState.Foreign)
            found.Add(new Notice($"Im {state.Install.Side.FolderTitle()} liegt eine „dinput8.dll“ von einem anderen Programm. ESL Loader kann deshalb nicht starten.", Tone.Problem, "Andere Loader ansehen", ShowOthers()));
        else if (state.Mods.Count == 0)
            return (found, false);
        else if (!hasLoader)
            found.Add(new Notice("ESL Loader fehlt im Ordner. Ohne ihn startet keine dieser Mods.", Tone.Problem, "ESL Loader einrichten", Shell.SetUpCommand));
        else if (state.IsCoreMissing)
            found.Add(new Notice("ESL Loader ist unvollständig, „esl/loader/esl_core.dll“ fehlt. So startet keine dieser Mods.", Tone.Problem, "Reparieren", Shell.SetUpCommand));
        else if (state.Active is not Profile active)
            saysPause = false;
        else if (!state.Mode.On || state.Proxy == ProxyState.Off)
            found.Add(new Notice(state.Status.Running && state.Status.Mode != "off" ? $"{program} läuft noch mit Mods. Ab dem nächsten Start sind alle Mods ausgeschaltet."
                : "Alle Mods sind gerade ausgeschaltet. Deine Auswahl bleibt gespeichert und gilt wieder, sobald du sie einschaltest.", Tone.Attention, "Wieder einschalten", UseActive()));
        else if (state.Mode.Profile != active.Id)
            found.Add(new Notice("Das zuletzt gewählte Profil fehlt oder ist beschädigt. So startet keine Mod.", Tone.Problem, $"„{active.Name}“ verwenden", UseActive()));
        else if (Quarantine.IsSetLocked(state.Install, active.EnabledMods) && !ModeSwitch.IsReleaseWaiting(state.Install))
            found.Add(new Notice($"{program} ist mit dieser Auswahl von Mods mehrmals abgebrochen. Deshalb ist sie gesperrt. Wähle andere Mods oder hebe die Sperre auf.", Tone.Attention, "Sperre aufheben", new Command(() => ReleaseSet(locked))));
        else if (state.Status.IsChanged)
            found.Add(new Notice($"{program} läuft {(state.Status.Mode == "off" ? "gerade ohne Mods" : "noch mit der alten Auswahl")}. Deine Änderung gilt ab dem nächsten Start.", Tone.Neutral));
        else
            saysPause = false;
        if (state.Status.Running && state.Status.Mode is "safe" or "fallback")
        {
            found.Add(new Notice($"Abgesicherter Start: {state.Status.FallbackReason}", Tone.Attention));
            saysPause = true;
        }
        // Otherwise nobody would know: updating this program does not touch the folder of the game.
        if (hasLoader && !state.IsCoreMissing && BundledLoader.IsNewer(state.Install))
            found.Add(new Notice($"Im {state.Install.Side.FolderTitle()} ist noch eine ältere Version von ESL Loader. Die neue liegt diesem Programm bei.", Tone.Attention, "Aktualisieren", Shell.SetUpCommand));
        return (found, saysPause);

        Command ShowOthers() => new(() => Shell.GoTo(Shell.Others));
        // The profile of the moment of the click: the notice may be older.
        Command UseActive() => new(() => Shell.State?.Active is Profile now ? Shell.UseProfile(now.Id, now.Name) : Task.CompletedTask);
    }

    private List<Notice> FindElsewhere(TargetState state)
    {
        // Reading them all costs time, and most installations have none.
        if (!state.Foreign.Hits.Any(h => h.Active))
            return new List<Notice>();
        try
        {
            return OtherLoaders.Read(state.Install).Where(l => l.IsOn).Select(l => (l.Name, Count: l.Mods.Count(m => m.IsOn))).Where(l => l.Count > 0)
                .Select(l => new Notice(l.Count == 1 ? $"Über {l.Name} läuft noch 1 Mod." : $"Über {l.Name} laufen noch {l.Count} Mods.", Tone.Neutral,
                    "Ansehen", new Command(() => Shell.GoTo(Shell.Others)))).ToList();
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            // A file of somebody else is no reason to hide our own mods. The page of the other loaders says what is wrong.
            return new List<Notice>();
        }
    }

    private Task ReleaseSet(HashSet<string> locked)
    {
        TargetState state = Shell.State!;
        return Shell.RunAsync("Sperre wird aufgehoben …", () =>
        {
            // Any name frees the set. One that is not locked itself, because its own lock has its own button.
            ModeSwitch.ReleaseQuarantine(state.Install, (state.Mods.FirstOrDefault(m => !locked.Contains(m.Id)) ?? state.Mods[0]).Id, ShellViewModel.ChangedBy);
            return () => Shell.ShowForNextStart("Die Sperre ist aufgehoben. Beim nächsten Start werden alle eingeschalteten Mods wieder versucht.");
        });
    }
}

/// <summary>A mod that the empty page names, with the place to get it. Opened only by a click.</summary>
public sealed class ModTip
{
    internal ModTip(ShellViewModel shell, string name, string text, string repository)
    {
        Name = name;
        Text = text;
        OpenCommand = new Command(() => shell.Desktop.OpenUri($"https://github.com/yourShika/{repository}/releases"));
    }

    public string Name { get; }
    public string Text { get; }
    public Command OpenCommand { get; }

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;
}

/// <summary>One mod in the list.</summary>
public sealed class ModRow : ObservableObject
{
    private readonly ShellViewModel shell;
    private ModStatus? status;
    private Manifest? manifest;
    private bool isOn;
    private bool isModeOn;
    private bool isExplained;
    private bool isForNobody;

    internal ModRow(ShellViewModel shell, string id)
    {
        this.shell = shell;
        Id = id;
        ToggleCommand = new Command(Toggle);
        SettingsCommand = new Command(() => shell.ModDetail.Show(id));
        ReleaseCommand = new Command(Release);
        ShowFolderCommand = new Command(ShowFolder);
        ResetCommand = new Command(AskReset);
        RemoveCommand = new Command(() => shell.AskRemove(id), oneAtATime: true);
    }

    public string Id { get; }
    public string Name => status!.Name;

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;

    public string Version => status!.Version;
    public string Description => manifest?.Description ?? "";
    /// <summary>What the others on the server need, if they need something.</summary>
    public string Counterpart => manifest is { CounterpartRequired: true } ? manifest.CounterpartNote : "";
    /// <summary>The same if they need nothing.</summary>
    public string? CounterpartHint => manifest is { CounterpartRequired: false, CounterpartNote.Length: > 0 } ? manifest.CounterpartNote : null;
    public bool IsExperimental => manifest?.IsExperimental ?? false;
    public bool IsUntested => status!.IsUntested;

    public bool IsOn => isOn;
    public string SwitchName => $"{Name} einschalten";

    /// <summary>The words fit to the switch: what is on is never called off.</summary>
    public string StatusText => status!.Kind != ModStatusKind.WaitingForRestart ? status.Text
        : !isOn ? "Ab dem nächsten Start ausgeschaltet" : isModeOn ? status.Text : "Ab dem nächsten Start pausiert";

    /// <summary>Why, and what to do. Empty if a notice above the list says it for all mods.</summary>
    public string Explanation => isExplained ? "" : FullExplanation;
    /// <summary>The same for the page of the mod, which has no such notice.</summary>
    public string FullExplanation => string.Join(" ", new[] { status!.Detail, status.Remedy }.Where(t => t.Length > 0));
    /// <summary>What is still to do before the mod does something; empty if nothing.</summary>
    public string NextStep => isForNobody && status!.Kind is ModStatusKind.Enabled or ModStatusKind.Loaded ? "So sammelt der Server für niemanden. Unter „Einstellungen“ stellst du ein, für wen." : "";

    public string StatusGlyph => status!.Kind switch
    {
        ModStatusKind.Off => Glyphs.Off,
        ModStatusKind.Paused => Glyphs.Paused,
        ModStatusKind.WaitingForRestart => Glyphs.NextStart,
        ModStatusKind.InactiveOnServer => Glyphs.Info,
        _ => Tone switch { Tone.Good => Glyphs.Good, Tone.Problem => Glyphs.Problem, _ => Glyphs.Attention },
    };

    public Tone Tone => status!.Kind switch
    {
        ModStatusKind.Loaded => status.IsLimited ? Tone.Attention : Tone.Good,
        ModStatusKind.Enabled => status.Detail.Length > 0 ? Tone.Attention : Tone.Good,
        ModStatusKind.Conflict or ModStatusKind.Error => Tone.Problem,
        ModStatusKind.Paused or ModStatusKind.InactiveOnServer => Tone.Attention,
        _ => Tone.Neutral,
    };

    /// <summary>There is something to set.</summary>
    public bool HasDetail => ModDetailViewModel.HasParts(manifest);
    public bool HasSettings => manifest?.SettingsFile != null;
    /// <summary>Locked after a crash, and that is what keeps it from starting.</summary>
    public bool IsQuarantined { get; private set; }

    public Command ToggleCommand { get; }
    public Command SettingsCommand { get; }
    public Command ReleaseCommand { get; }
    public Command ShowFolderCommand { get; }
    public Command ResetCommand { get; }
    public Command RemoveCommand { get; }

    internal void Update(ModStatus next, TargetState state, bool isLocked, bool saysPause, bool collectsForNobody)
    {
        isForNobody = collectsForNobody;
        status = next;
        manifest = state.Mods.First(m => m.Id == Id).Manifest;
        isOn = state.Active?.IsEnabled(Id) ?? false;
        isModeOn = state.Mode.On;
        isExplained = saysPause && next.Kind is ModStatusKind.Paused or ModStatusKind.WaitingForRestart;
        IsQuarantined = isLocked && next.Kind == ModStatusKind.Error;
        // Also without a change: after a refusal the switch in the window has to go back.
        Raise("");
    }

    private void ShowFolder()
    {
        TargetState state = shell.State!;
        if (state.Mods.FirstOrDefault(m => m.Id == Id) is ModCandidate mod)
            shell.Desktop.ShowFolder(Path.Combine(state.Install.ModsDirectory, mod.Folder));
    }

    private void AskReset()
    {
        TargetState state = shell.State!;
        if (state.Active is not Profile profile)
            return;
        string also = manifest!.Panels.Contains("loot-exclusions") ? " Auch die Liste „Nie einsammeln“ beginnt neu."
            : !manifest.Panels.Contains("loot-server-players") ? ""
            : ServerPermissions.HasEveryone(state.Install) ? " Danach sammelt der Server wieder für alle Spieler, und was du unter „Für wen?“ für einzelne eingestellt hast, ist weg."
            : " Danach sammelt der Server für niemanden mehr, bis du unter „Für wen?“ wieder Spieler einschaltest.";
        shell.Ask("Einstellungen auf Vorgabe setzen?", $"„{Name}“ hat dann wieder die Einstellungen wie nach der Installation.{also} "
            + $"Das betrifft nur das Profil „{profile.Name}“. Die jetzigen Einstellungen kommen vorher in eine Sicherung.", "Auf Vorgabe setzen", () => shell.RunAsync("Einstellungen werden zurückgesetzt …", () =>
        {
            Profiles.Reset(state.Install, profile.Id, Id);
            return () => shell.ShowForNextStart($"„{Name}“ hat im Profil „{profile.Name}“ wieder die Einstellungen der Vorgabe.");
        }), isDangerous: true);
    }

    private Task Toggle()
    {
        TargetState state = shell.State!;
        bool next = !isOn;
        return shell.RunAsync("Wird geändert …", () =>
        {
            Profile profile = state.RequireProfile();
            Profiles.SetEnabled(state.Install, profile.Id, Id, next);
            string done = $"„{Name}“ ist im Profil „{profile.Name}“ {(next ? "eingeschaltet" : "ausgeschaltet")}.";
            if (!next || (ModeSwitch.Read(state.Install).On && Core.Proxy.StateOf(state.Install) == ProxyState.Ours))
                return () => ShowDone(done);
            try
            {
                // Who switches a mod on wants it to start.
                ModeSwitch.UseProfile(state.Install, profile.Id, ShellViewModel.ChangedBy);
            }
            catch (EslException e)
            {
                return () => shell.Show($"{done} {e.Message}", Tone.Attention);
            }
            return () => ShowDone(done + ShellViewModel.SwitchedOnAgain);
        });

        // If mods run, the notice above the list says when it counts, and it goes when the change is taken back.
        void ShowDone(string done)
        {
            if (state.Status.Running)
                shell.Show(done, Tone.Good);
            else
                shell.ShowForNextStart(done);
        }
    }

    private Task Release()
    {
        TargetState state = shell.State!;
        return shell.RunAsync("Sperre wird aufgehoben …", () =>
        {
            ModeSwitch.ReleaseQuarantine(state.Install, Id, ShellViewModel.ChangedBy);
            return () => shell.ShowForNextStart($"„{Name}“ wird beim nächsten Start wieder geladen.");
        });
    }
}
