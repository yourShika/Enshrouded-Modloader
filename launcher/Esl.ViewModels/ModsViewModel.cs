using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>The installed mods with switch and state, and what stands in the way of a start.</summary>
public sealed class ModsViewModel : PageViewModel
{
    private IReadOnlyList<Notice> notices = Array.Empty<Notice>();

    internal ModsViewModel(ShellViewModel shell) : base(shell, "Mods") =>
        OpenPackagesCommand = new Command(() => Shell.SelectedPage = Shell.Packages);

    public ObservableCollection<ModRow> Rows { get; } = new();

    public IReadOnlyList<Notice> Notices { get => notices; private set => Set(ref notices, value); }

    public Command OpenPackagesCommand { get; }

    internal override Action Read(TargetState state)
    {
        List<Notice> found = FindNotices(state);
        HashSet<string> locked = state.Mods.Where(m => Quarantine.Read(state.Install).Contains((m.Id, m.EntrySha256))).Select(m => m.Id).ToHashSet();
        // With a locked mod its own button releases the set, too.
        if (locked.Count == 0 && state.Active is Profile active && Quarantine.IsSetLocked(state.Install, active.EnabledMods) && !ModeSwitch.IsReleaseWaiting(state.Install))
            found.Add(new Notice("Diese Auswahl von Mods ist nach mehreren Abbrüchen gesperrt. Mit ihr laufen beim Start nur die zuletzt guten Mods oder keine.", Tone.Attention, "Sperre aufheben", new Command(() => Release(state))));
        return () =>
        {
            if (!Notices.Select(n => n.Text).SequenceEqual(found.Select(n => n.Text)))
                Notices = found;
            NotReady = state.Mods.Count > 0 ? "" : state.CutOff.Pending.Length > 0 ? state.CutOff.Pending
                : "Hier sind noch keine Mods installiert. Du brauchst zuerst das Paket des Modloaders und dann die Pakete der Mods.";
            Rows.Sync(state.Status.Mods, (row, mod) => row.Id == mod.Id, mod => new ModRow(Shell, mod.Id),
                (row, mod) => row.Update(mod, state.Mods.First(m => m.Id == mod.Id).Manifest, state.Active, locked.Contains(mod.Id)));
        };
    }

    private Task Release(TargetState state) => Shell.RunAsync("Wird freigegeben …", () =>
    {
        ModeSwitch.ReleaseQuarantine(state.Install, state.Mods[0].Id, ShellViewModel.ChangedBy);
        return () => Shell.ShowForNextStart("Die Sperre ist aufgehoben. Beim nächsten Start werden alle eingeschalteten Mods wieder versucht.");
    });

    private List<Notice> FindNotices(TargetState state)
    {
        List<Notice> found = new();
        if (state.CutOff.Pending.Length > 0)
            found.Add(new Notice(state.CutOff.Pending, Tone.Problem));
        if (state.LedgerProblem.Length > 0)
            found.Add(new Notice(state.LedgerProblem, Tone.Problem, "Zu den Paketen", OpenPackagesCommand));
        if (state.Proxy == ProxyState.Missing && state.Mods.Count > 0)
            found.Add(new Notice("Der Modloader fehlt. Ohne ihn startet keine dieser Mods.", Tone.Problem, "Zu den Paketen", OpenPackagesCommand));
        if (state.Proxy == ProxyState.Foreign)
            found.Add(new Notice("Im Spielordner liegt eine „dinput8.dll“ von einem anderen Programm. Der Modloader kann deshalb nicht starten.", Tone.Problem, "Andere Loader ansehen", ShowOthers()));
        bool isIncomplete = state.Proxy is ProxyState.Ours or ProxyState.Off && state.IsCoreMissing;
        if (isIncomplete && state.Mods.Count > 0)
            found.Add(new Notice("Der Modloader ist unvollständig, „esl/loader/esl_core.dll“ fehlt. So startet keine dieser Mods. Bitte den Modloader neu installieren.", Tone.Problem, "Zu den Paketen", OpenPackagesCommand));
        if (state.Proxy is ProxyState.Ours or ProxyState.Off && !isIncomplete && !state.Mode.On && state.Mods.Count > 0)
            found.Add(new Notice($"Eigene Mods sind aus. „{(state.Install.Side == Side.Server ? "Server starten" : "Mit Profil starten")}“ oder ein anderes Profil schaltet sie wieder ein.", Tone.Neutral));
        if (state.Status.Running && state.Status.Mode is "safe" or "fallback")
            found.Add(new Notice($"Abgesicherter Start. {state.Status.FallbackReason}", Tone.Attention));
        if (state.Foreign.ShroudtopiaMods.Count > 0)
            found.Add(new Notice($"Shroudtopia lädt selbst Mods: {string.Join(", ", state.Foreign.ShroudtopiaMods.Order())}. Dieselbe Mod startet hier dann nicht noch einmal.", Tone.Attention, "Andere Loader ansehen", ShowOthers()));
        return found;

        Command ShowOthers() => new(() => Shell.SelectedPage = Shell.Others);
    }
}

/// <summary>One mod in the list.</summary>
public sealed class ModRow : ObservableObject
{
    private readonly ShellViewModel shell;
    private ModStatus? status;
    private Manifest? manifest;
    private bool isOn;

    internal ModRow(ShellViewModel shell, string id)
    {
        this.shell = shell;
        Id = id;
        ToggleCommand = new Command(Toggle);
        SettingsCommand = new Command(() =>
        {
            shell.Settings.Choose(id);
            shell.SelectedPage = shell.Settings;
        });
        PanelCommand = new Command(() => shell.SelectedPage = HasExclusions ? shell.Exclusions : shell.Permissions);
        ReleaseCommand = new Command(Release);
    }

    public string Id { get; }
    public string Name => status!.Name;

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;

    public string Version => status!.Version;
    /// <summary>Where the mod is installed.</summary>
    public string Sides => manifest == null ? "" : string.Join(" und ", manifest.Sides.Order().Select(s => s.Title()));
    public string Counterpart => manifest?.CounterpartNote ?? "";
    public string Description => manifest?.Description ?? "";
    public bool IsExperimental => manifest?.IsExperimental ?? false;

    public bool IsOn => isOn;
    public string SwitchName => $"{Name} im Profil einschalten";

    public string StatusText => status!.Text;
    public string Explanation => string.Join(" ", new[] { status!.Detail, status.Remedy }.Where(t => t.Length > 0));
    public bool IsUntested => status!.IsUntested;

    public Tone Tone => status!.Kind switch
    {
        ModStatusKind.Loaded => status.IsLimited ? Tone.Attention : Tone.Good,
        ModStatusKind.Conflict or ModStatusKind.Error => Tone.Problem,
        ModStatusKind.WaitingForRestart or ModStatusKind.InactiveOnServer => Tone.Attention,
        ModStatusKind.Enabled when status.Detail.Length > 0 => Tone.Attention,
        _ => Tone.Neutral,
    };

    public bool HasSettings => manifest?.SettingsFile != null;
    public bool HasExclusions => manifest?.Panels.Contains("loot-exclusions") ?? false;
    public bool HasPanel => HasExclusions || (manifest?.Panels.Contains("loot-server-players") ?? false);
    public string PanelText => HasExclusions ? "Ausschlüsse" : "Freigaben";
    public bool IsQuarantined { get; private set; }

    public Command ToggleCommand { get; }
    public Command SettingsCommand { get; }
    public Command PanelCommand { get; }
    public Command ReleaseCommand { get; }

    internal void Update(ModStatus next, Manifest? nextManifest, Profile? profile, bool isQuarantined)
    {
        status = next;
        manifest = nextManifest;
        isOn = profile?.IsEnabled(Id) ?? false;
        IsQuarantined = isQuarantined;
        // Also without a change: after a refusal the switch in the window has to go back.
        Raise("");
    }

    private Task Toggle()
    {
        TargetState state = shell.State!;
        bool next = !isOn;
        return shell.RunAsync("Wird geändert …", () =>
        {
            Profile profile = state.RequireProfile();
            Profiles.SetEnabled(state.Install, profile.Id, Id, next);
            return () => shell.ShowForNextStart($"„{Name}“ ist im Profil „{profile.Name}“ {(next ? "eingeschaltet" : "ausgeschaltet")}.");
        });
    }

    private Task Release()
    {
        TargetState state = shell.State!;
        return shell.RunAsync("Wird freigegeben …", () =>
        {
            ModeSwitch.ReleaseQuarantine(state.Install, Id, ShellViewModel.ChangedBy);
            return () => shell.ShowForNextStart($"„{Name}“ wird beim nächsten Start wieder geladen.");
        });
    }
}
