using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>The words that the user sees (brief 8.2). An untested game version is an extra mark.</summary>
public enum ModStatusKind
{
    Off,
    Enabled,
    Loaded,
    WaitingForRestart,
    InactiveOnServer,
    Conflict,
    Error,
}

/// <summary>Detail: why. Remedy: what the user can do.</summary>
public sealed record ModStatus(string Id, string Name, string Version, ModStatusKind Kind, string Detail, string Remedy, bool IsLimited, bool IsUntested)
{
    public string Text => Kind switch
    {
        ModStatusKind.Off => "aus",
        ModStatusKind.Enabled => "aktiviert",
        ModStatusKind.Loaded => IsLimited ? "tatsächlich geladen, eingeschränkt" : "tatsächlich geladen",
        ModStatusKind.WaitingForRestart => "wartet auf Neustart",
        ModStatusKind.InactiveOnServer => "auf diesem Server inaktiv",
        ModStatusKind.Conflict => "Konflikt",
        _ => "Fehler",
    };
}

/// <summary>Mode and FallbackReason as the running core reports them; empty if nothing runs.</summary>
public sealed record InstallStatus(bool Running, string Mode, string Profile, string FallbackReason, IReadOnlyList<ModStatus> Mods);

/// <summary>Combines profile, installed packages and status.json of the core (table in contracts 6).</summary>
public static class StatusReader
{
    private const string Reinstall = "Bitte die Mod neu installieren.";

    public static InstallStatus Read(Installation install) => Read(install, Processes.Find);

    /// <summary>findProcess is replaced by the tests.</summary>
    internal static InstallStatus Read(Installation install, Func<int, ProcessIdentity?> findProcess)
    {
        Profile? profile = Profiles.Active(install);
        LoadMode mode = ModeSwitch.Read(install);
        List<ModCandidate> store = ModStore.Load(install);
        Resolution preview = Profiles.Preview(install, profile?.EnabledMods ?? new HashSet<string>(), store);
        JsonObject? status = Documents.Read(install.State("status.json"), "status").Root;
        ProcessIdentity? process = status == null ? null : findProcess((int)status.Number("pid"));
        if (status == null || process == null || process.CreatedText != status.Text("processCreated"))
            return new InstallStatus(false, "", profile?.Id ?? "", "", store.Select(Planned).ToList());

        bool isSetLocked = Quarantine.IsSetLocked(install, profile?.EnabledMods ?? new HashSet<string>(), store);
        bool isChanged = IsChangedSince(install, status, mode, store);
        Dictionary<string, JsonObject> reported = status.Objects("mods").GroupBy(m => m.Text("id")).ToDictionary(g => g.Key, g => g.First());
        List<ModStatus> mods = store.Select(c => isChanged ? Waiting(c)
            : reported.TryGetValue(c.Folder, out JsonObject? mod) ? Running(c, mod, isSetLocked) : Planned(c)).ToList();
        return new InstallStatus(true, status.Text("mode"), status.Text("profile"), status.Text("fallbackReason"), mods);

        // Nothing of ours runs: only what is planned can be said.
        ModStatus Planned(ModCandidate mod)
        {
            bool isWanted = mode.On && profile?.IsEnabled(mod.Id) == true;
            ProxyState proxy = Proxy.StateOf(install);
            bool isOn = isWanted && proxy == ProxyState.Ours && !install.IsCoreMissing;
            bool isUntested = mod.Manifest != null && !mod.Manifest.TestedBuilds.Contains(install.Build);
            ModDecision decision = preview.Decisions[mod.Folder];
            string detail = decision.State is ModState.Load or ModState.Disabled ? mod.ManifestProblem + mod.FileProblem : $"Startet so nicht. {decision.Reason}";
            if (isWanted && !isOn)
            {
                detail = proxy switch
                {
                    ProxyState.Missing => "Der Modloader ist nicht installiert.",
                    ProxyState.Foreign => "„dinput8.dll“ gehört einem anderen Programm.",
                    ProxyState.Off => "Der Modloader ist abgeschaltet.",
                    _ => "Der Modloader ist unvollständig.",
                };
            }
            return new ModStatus(mod.Id, NameOf(mod), VersionOf(mod), isOn ? ModStatusKind.Enabled : ModStatusKind.Off, detail, "", false, isUntested);
        }
    }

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

    private static ModStatus Waiting(ModCandidate mod) => new(mod.Id, NameOf(mod), VersionOf(mod), ModStatusKind.WaitingForRestart,
        "Das Profil wurde nach dem Start geändert.", "Die Änderung gilt nach einem Neustart.", false, false);

    private static ModStatus Running(ModCandidate mod, JsonObject reported, bool isSetLocked)
    {
        const int serverOnly = 3, limited = 4, conflict = 5, unsupported = 6, failed = 7;
        string state = reported.Text("state");
        long status = reported.Number("status");
        string text = reported.Text("modText");
        string reason = reported.Text("reason");
        if (state is "skipped_foreign" or "conflict" || status == conflict)
        {
            return Result(ModStatusKind.Conflict, state is "skipped_foreign" or "conflict" ? reason : text, state == "skipped_foreign"
                ? "Unter „Andere Loader“ hilft „Shroudtopia ausschalten …“. Die Schalter der einzelnen Mods in Shroudtopia genügen nicht. Oder lass die Mod dort laufen."
                : "Bitte nur eine der beiden Mods einschalten.");
        }
        if (state == "disabled")
            return Result(ModStatusKind.Off, "", "");
        if (state == "fallback_off" && isSetLocked)
            return Result(ModStatusKind.Error, reason, "Diese Auswahl von Mods ist nach mehreren Abbrüchen gesperrt. Das bleibt so, bis du sie änderst oder die Sperre aufhebst.");
        if (state is not ("loaded" or "active"))
            return Result(ModStatusKind.Error, reason, RemedyFor(state));
        if (status is unsupported or failed)
        {
            return Result(ModStatusKind.Error, text.Length > 0 ? text : reason, status == unsupported
                ? "Die Mod passt nicht zu dieser Spielversion. Bitte nach einem Update der Mod sehen."
                : "Bitte das Spiel neu starten. Hilft das nicht, erstelle einen Diagnosebericht.");
        }
        if (state == "loaded")
            return Result(ModStatusKind.Enabled, "Die Mod startet gerade.", "");
        if (status == serverOnly)
            return Result(ModStatusKind.InactiveOnServer, text, "");
        return Result(ModStatusKind.Loaded, text, "") with { IsLimited = status == limited };

        ModStatus Result(ModStatusKind kind, string detail, string remedy) =>
            new(mod.Id, NameOf(mod), reported.Text("version"), kind, detail, remedy, false, !reported.Flag("testedBuild"));
    }

    private static string RemedyFor(string state) => state switch
    {
        "quarantined" => "Die Mod hat einen Start zum Absturz gebracht. Installiere eine neue Version oder gib sie wieder frei.",
        "missing_dep" => "Bitte installieren oder einschalten, was fehlt.",
        "cycle" => "Bitte eine der beteiligten Mods ausschalten.",
        "wrong_side" => "Diese Mod gehört auf die andere Seite (Spielclient oder Dedicated Server). Bitte hier entfernen.",
        "duplicate_id" => "Bitte den doppelten Ordner in „esl\\mods“ entfernen.",
        "fallback_off" => "Der letzte Start ist abgebrochen. Deshalb läuft nur, was zuletzt funktioniert hat. Der nächste Start versucht es wieder.",
        "bad_manifest" or "bad_file" => Reinstall,
        _ => "Bitte das Spiel neu starten. Hilft das nicht, erstelle einen Diagnosebericht.",
    };
}
