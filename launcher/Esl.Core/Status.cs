using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>The words that the user sees (brief 8.2). An untested game version is an extra mark.</summary>
public enum ModStatusKind
{
    Off,
    Enabled,
    /// <summary>On in the profile, but nothing starts: the loader is off, missing, foreign or incomplete.</summary>
    Paused,
    Loaded,
    WaitingForRestart,
    InactiveOnServer,
    Conflict,
    Error,
}

/// <summary>A mod that is on in the profile is never Off. Detail: why. Remedy: what the user can do.</summary>
public sealed record ModStatus(string Id, string Name, string Version, Side Side, ModStatusKind Kind, string Detail, string Remedy, bool IsLimited, bool IsUntested)
{
    /// <summary>Empty if the reason already ends with it: nothing is said twice.</summary>
    public string Remedy { get; init; } = Remedy.Length > 0 && (Detail.EndsWith(Remedy, StringComparison.Ordinal) || (Remedy == Reinstall && Detail.EndsWith("neu installieren.", StringComparison.Ordinal))) ? "" : Remedy;

    internal const string Reinstall = "Bitte die Mod neu installieren.";

    public string Text => Kind switch
    {
        ModStatusKind.Off => "Ausgeschaltet",
        ModStatusKind.Enabled => Side == Side.Server ? "Startet mit dem Server" : "Startet mit dem Spiel",
        ModStatusKind.Paused => "Pausiert",
        ModStatusKind.Loaded => IsLimited ? "Läuft eingeschränkt" : "Läuft",
        ModStatusKind.WaitingForRestart => "Ab dem nächsten Start",
        ModStatusKind.InactiveOnServer => "Auf diesem Server ohne Wirkung",
        ModStatusKind.Conflict => "Konflikt",
        _ => "Fehler",
    };
}

/// <summary>Mode and FallbackReason as the running core reports them; empty if nothing runs.</summary>
public sealed record InstallStatus(bool Running, string Mode, string Profile, string FallbackReason, IReadOnlyList<ModStatus> Mods)
{
    /// <summary>What runs is not what the next start will bring, also if it is the same mods with other settings.</summary>
    public bool IsChanged { get; init; }
}

/// <summary>Combines profile, installed packages and status.json of the core (table in contracts 6).</summary>
public static class StatusReader
{
    public static InstallStatus Read(Installation install) => Read(install, pid => Processes.FindEvenClosed(pid, install.ExePath));

    /// <summary>findProcess is replaced by the tests.</summary>
    internal static InstallStatus Read(Installation install, Func<int, ProcessIdentity?> findProcess)
    {
        Profile? profile = Profiles.Active(install);
        LoadMode mode = ModeSwitch.Read(install);
        List<ModCandidate> store = ModStore.Load(install);
        IReadOnlySet<string> enabled = profile?.EnabledMods ?? new HashSet<string>();
        Resolution preview = Profiles.Preview(install, enabled, store);
        List<string> releases = ModeSwitch.WaitingReleases(install);
        bool isSetLocked = Quarantine.IsSetLocked(install, enabled, store);
        (string Detail, string Remedy)? pause = FindPause();
        JsonObject? status = Documents.Read(install.State("status.json"), "status").Root;
        ProcessIdentity? process = status == null ? null : findProcess((int)status.Number("pid"));
        if (status == null || process == null || process.CreatedText != status.Text("processCreated"))
            return new InstallStatus(false, "", profile?.Id ?? "", "", store.Select(Planned).ToList());

        string fallback = status.Text("fallbackReason");
        bool isChanged = IsChangedSince(install, status, mode, store);
        Dictionary<string, JsonObject> reported = status.Objects("mods").GroupBy(m => m.Text("id")).ToDictionary(g => g.Key, g => g.First());
        Resolution atStart = Profiles.Preview(install, store.Where(c => StateOf(c) != "disabled").Select(c => c.Id).ToHashSet(), store);
        IReadOnlySet<string> chosen = mode.On ? Profiles.EnabledAtStart(install, mode.Profile) : new HashSet<string>();
        List<ModStatus> mods = store.Select(c => isChanged && IsWaiting(c) ? Waiting(install.Side, c)
            : reported.TryGetValue(c.Folder, out JsonObject? mod) ? Reported(c, mod) : NotReported(c)).ToList();
        return new InstallStatus(true, status.Text("mode"), status.Text("profile"), fallback, mods) { IsChanged = isChanged };

        // Only a mod for which the next start changes something: one that runs and stays on still runs.
        bool IsWaiting(ModCandidate mod)
        {
            string state = status.Text("mode") != "off" ? StateOf(mod) : "disabled";
            bool isOn = chosen.Contains(mod.Id);
            return isOn != (state != "disabled") || (isOn && releases.Count > 0 && state is not ("loaded" or "active"))
                || (isOn && IsAboutSwitches(mod, state) && pause == null && preview.Decisions[mod.Folder].State == ModState.Load);
        }

        string StateOf(ModCandidate mod) => reported.TryGetValue(mod.Folder, out JsonObject? now) ? now.Text("state") : "disabled";

        // A switch of another mod can end this state. The core reports the same states for what only shows while it runs: a
        // second copy of a mod, or a needed one that failed. The switches at the start do not explain those, so no switch solves them.
        bool IsAboutSwitches(ModCandidate mod, string state) => state is "conflict" or "missing_dep" or "cycle" && atStart.Decisions[mod.Folder].State != ModState.Load;

        // The core reports all mods as off if it cannot use the chosen profile. The one that is shown instead has its own switches.
        // And a reason that lies in the switches is an old one after a change: what counts is what the next start will say.
        ModStatus Reported(ModCandidate mod, JsonObject reported) => enabled.Contains(mod.Id) && reported.Text("state") is string state
            && (state == "disabled" || (isChanged && IsAboutSwitches(mod, state))) ? Planned(mod) : Running(install, mod, reported, isSetLocked);

        // A safe start reads no mods at all.
        ModStatus NotReported(ModCandidate mod) => enabled.Contains(mod.Id) && mode.On && fallback.Length > 0
            ? Planned(mod) with { Kind = ModStatusKind.Paused, Detail = fallback, Remedy = "" } : Planned(mod);

        // Why no mod at all will start.
        (string, string)? FindPause()
        {
            switch (Proxy.StateOf(install))
            {
                case ProxyState.Missing:
                    return ("Der ESL Loader ist noch nicht eingerichtet.", "");
                case ProxyState.Foreign:
                    return ("„dinput8.dll“ gehört einem anderen Programm.", $"Solange sie im {install.Side.FolderTitle()} liegt, kann der ESL Loader nicht starten. Unter „Andere Loader“ steht, wem sie gehört.");
                case ProxyState.Ours or ProxyState.Off when install.IsCoreMissing:
                    return ("Der ESL Loader ist unvollständig.", "Bitte den ESL Loader neu einrichten.");
                case ProxyState.Off:
                    return (SwitchedOff, "");
            }
            if (!mode.On)
                return (SwitchedOff, "");
            if (!Profiles.EnabledAtStart(install, mode.Profile).SetEquals(enabled))
                return ("Das gewählte Profil fehlt oder ist beschädigt.", "Bitte ein anderes Profil wählen.");
            return isSetLocked && releases.Count == 0 ? ("Diese Auswahl von Mods ist nach mehreren Abbrüchen gesperrt.", LockedSetRemedy) : null;
        }

        // Nothing of ours runs: only what is planned can be said.
        ModStatus Planned(ModCandidate mod)
        {
            bool isUntested = mod.Manifest != null && !mod.Manifest.TestedBuilds.Contains(install.Build);
            ModDecision decision = preview.Decisions[mod.Folder];
            if (!enabled.Contains(mod.Id))
                return Result(ModStatusKind.Off, mod.ManifestProblem + mod.FileProblem, "");
            if (pause != null)
                return Result(ModStatusKind.Paused, pause.Value.Detail, pause.Value.Remedy);
            if (decision.State == ModState.Quarantined && releases.Contains(mod.Id))
                return Result(ModStatusKind.Enabled, "Die Sperre endet mit dem nächsten Start.", "");
            return decision.State switch
            {
                ModState.Load => Result(ModStatusKind.Enabled, "", ""),
                ModState.Conflict or ModState.SkippedForeign => Result(ModStatusKind.Conflict, decision.Reason, ConflictRemedy(decision.State == ModState.SkippedForeign)),
                _ => Result(ModStatusKind.Error, decision.Reason, RemedyFor(CoreNameOf(decision.State), install.Side)),
            };

            ModStatus Result(ModStatusKind kind, string detail, string remedy) =>
                new(mod.Id, NameOf(mod), VersionOf(mod), install.Side, kind, detail, remedy, false, isUntested);
        }
    }

    private const string SwitchedOff = "Mods sind gerade insgesamt ausgeschaltet.";
    private const string LockedSetRemedy = "Das bleibt so, bis du sie änderst oder die Sperre aufhebst.";

    private static string ConflictRemedy(bool isForeign) => isForeign
        ? "Schalte sie unter „Andere Loader“ bei Shroudtopia aus. Oder schalte sie hier aus und lass sie dort laufen."
        : "Bitte nur eine der beiden Mods einschalten.";

    // The names of the states in status.json.
    private static string CoreNameOf(ModState state) => state switch
    {
        ModState.BadManifest => "bad_manifest",
        ModState.DuplicateId => "duplicate_id",
        ModState.WrongSide => "wrong_side",
        ModState.BadFile => "bad_file",
        ModState.Quarantined => "quarantined",
        ModState.MissingDep => "missing_dep",
        ModState.Cycle => "cycle",
        _ => "",
    };

    // Compares what runs with what is chosen, so a change that was taken back does not count.
    private static bool IsChangedSince(Installation install, JsonObject status, LoadMode mode, List<ModCandidate> store)
    {
        bool wasOn = status.Text("mode") != "off";
        if (wasOn != mode.On || (mode.On && mode.Profile != status.Text("profile")))
            return true;
        if (!mode.On)
            return false;
        // The core reports the folder of a mod, and "disabled" exactly for those that were off in the profile.
        HashSet<string> enabled = Profiles.EnabledAtStart(install, mode.Profile);
        return ModeSwitch.IsReleaseWaiting(install) || status.Objects("mods").Any(m =>
            store.FirstOrDefault(c => c.Folder == m.Text("id")) is ModCandidate mod && (m.Text("state") != "disabled") != enabled.Contains(mod.Id));
    }

    private static string NameOf(ModCandidate mod) => mod.Manifest?.Name ?? mod.Folder;

    private static string VersionOf(ModCandidate mod) => mod.Manifest?.Version.ToString() ?? "";

    private static ModStatus Waiting(Side side, ModCandidate mod) => new(mod.Id, NameOf(mod), VersionOf(mod), side, ModStatusKind.WaitingForRestart,
        "Das Profil wurde nach dem Start geändert.", "Die Änderung gilt nach einem Neustart.", false, false);

    private static ModStatus Running(Installation install, ModCandidate mod, JsonObject reported, bool isSetLocked)
    {
        const int serverOnly = 3, limited = 4, conflict = 5, unsupported = 6, failed = 7;
        string state = reported.Text("state");
        long status = reported.Number("status");
        string text = reported.Text("modText");
        string reason = reported.Text("reason");
        if (state is "skipped_foreign" or "conflict" || status == conflict)
        {
            return Result(ModStatusKind.Conflict, state is "skipped_foreign" or "conflict" ? reason : text, ConflictRemedy(state == "skipped_foreign"));
        }
        if (state == "disabled")
            return Result(ModStatusKind.Off, "", "");
        if (state == "fallback_off" && isSetLocked)
            return Result(ModStatusKind.Error, reason, $"Diese Auswahl von Mods ist nach mehreren Abbrüchen gesperrt. {LockedSetRemedy}");
        if (state is not ("loaded" or "active"))
            return Result(ModStatusKind.Error, reason, RemedyFor(state, install.Side));
        if (status is unsupported or failed)
        {
            return Result(ModStatusKind.Error, text.Length > 0 ? text : reason, status == unsupported
                ? "Die Mod passt nicht zu dieser Spielversion. Bitte nach einem Update der Mod sehen."
                : RestartRemedy(install.Side));
        }
        if (state == "loaded")
            return Result(ModStatusKind.Enabled, "Die Mod startet gerade.", "");
        if (status == serverOnly)
            return Result(ModStatusKind.InactiveOnServer, text, "");
        return Result(ModStatusKind.Loaded, text, "") with { IsLimited = status == limited };

        ModStatus Result(ModStatusKind kind, string detail, string remedy) =>
            new(mod.Id, NameOf(mod), reported.Text("version"), install.Side, kind, detail, remedy, false, !reported.Flag("testedBuild"));
    }

    private static string RemedyFor(string state, Side side) => state switch
    {
        "quarantined" => "Installiere eine neue Version oder hebe die Sperre auf.",
        "missing_dep" => "Bitte installieren oder einschalten, was fehlt.",
        "cycle" => "Bitte eine der beteiligten Mods ausschalten.",
        "wrong_side" => "Bitte hier entfernen und auf der anderen Seite installieren.",
        "duplicate_id" => "Bitte den doppelten Ordner in „esl\\mods“ entfernen.",
        "fallback_off" => "Der letzte Start ist abgebrochen. Deshalb läuft nur, was zuletzt funktioniert hat. Der nächste Start versucht es wieder.",
        "bad_manifest" or "bad_file" => ModStatus.Reinstall,
        _ => RestartRemedy(side),
    };

    private static string RestartRemedy(Side side) => $"Bitte {(side == Side.Server ? "den Server" : "das Spiel")} neu starten. Hilft das nicht, speichere unter „Hilfe“ einen Bericht.";
}
