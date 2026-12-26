using System.Diagnostics;

namespace Esl.Core;

/// <summary>Starts the client or the server with a profile or without our mods (contracts 14).</summary>
public sealed class GameStart
{
    private readonly Installation install;
    private readonly string changedBy;

    public GameStart(Installation install, string changedBy)
    {
        this.install = install;
        this.changedBy = changedBy;
    }

    /// <summary>Opens a steam:// address. The window and the tests put their own in.</summary>
    public Action<string> OpenUri { get; init; } = uri => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();

    /// <summary>Starts with a profile. Returns remarks for the user, for example what the other side needs.</summary>
    public List<string> WithProfile(string profileId)
    {
        RefuseElevated();
        List<string> remarks = new();
        using (Operation operation = Operation.Begin(install))
        {
            if (operation.Recovered != null)
                remarks.Add(operation.Recovered);
            Profile profile = Profiles.Require(install, profileId);
            remarks.AddRange(Remarks(install, profile));
            ModeSwitch.UseProfile(install, profile.Id, changedBy);
        }
        remarks.AddRange(BeforeServerStart(install));
        StartProgram();
        return remarks;
    }

    /// <summary>Starts without our mods. Returns the honest text about what is still active.</summary>
    public string WithoutMods()
    {
        RefuseElevated();
        // Where our loader cannot start, nobody switches it off: whoever sets it up later wants his mods on.
        if (Proxy.StateOf(install) is ProxyState.Ours or ProxyState.Off && !install.IsCoreMissing)
        {
            using (Operation.Begin(install))
                ModeSwitch.SwitchOff(install, changedBy);
        }
        else
        {
            Processes.RequireStopped(install.ExePath, $"{install.Side.Subject()} läuft schon.");
        }
        string text = string.Join(" ", BeforeServerStart(install).Prepend(OffText(install)));
        StartProgram();
        return text;
    }

    /// <summary>
    /// "Ohne Mods" is only said if nothing else was found: also no switched-off entry of foreign.json and no DLL
    /// that our own dinput8.dll still starts for others.
    /// </summary>
    private static string OffText(Installation install)
    {
        ForeignReport foreign = ForeignScanner.Scan(install);
        List<string> active = foreign.StillActive();
        if (Proxy.StateOf(install) == ProxyState.Ours)
            active.AddRange(Proxy.ChainedDlls(install).Select(d => $"{d} (über dinput8-chain.ini)"));
        List<string> inactive = foreign.Hits.Where(h => !h.Active).Select(h => h.Name).ToList();
        if (active.Count + inactive.Count == 0)
            return "Ohne Mods. Andere Loader wurden nicht gefunden.";
        return "Die Mods des ESL Loaders sind aus."
            + (active.Count == 0 ? "" : $" Andere Loader starten trotzdem: {string.Join(", ", active)}.")
            + (inactive.Count == 0 ? "" : $" Vorhanden, aber ausgeschaltet: {string.Join(", ", inactive)}.")
            + " Mehr dazu steht unter „Andere Loader“.";
    }

    /// <summary>What the user should know before a start: needs of the other side and mods that will not load.</summary>
    public static List<string> Remarks(Installation install, Profile profile)
    {
        List<string> remarks = CounterpartNotes(install, profile);
        foreach (ModDecision decision in Profiles.Preview(install, profile.EnabledMods).Decisions.Values)
        {
            if (decision.State is not (ModState.Load or ModState.Disabled))
                remarks.Add($"„{decision.Folder}“ wird nicht geladen: {decision.Reason}");
        }
        return remarks;
    }

    /// <summary>Requirements for the other side, shown before the start.</summary>
    public static List<string> CounterpartNotes(Installation install, Profile profile) => ModStore.Load(install)
        .Select(c => c.Manifest).OfType<Manifest>()
        .Where(m => m.CounterpartRequired && profile.IsEnabled(m.Id))
        .Select(m => $"„{m.Name}“ wird auch auf der Gegenseite gebraucht. {m.CounterpartNote}").ToList();

    /// <summary>
    /// For a server: saves the world and names what the server would not accept in its settings. Both are only
    /// remarks: a later version may accept more than this program knows. Nothing for the game.
    /// </summary>
    public static List<string> BeforeServerStart(Installation install)
    {
        if (install.Side != Side.Server)
            return new List<string>();
        ServerSettings settings = ServerConfig.Read(install);
        List<string> remarks = settings.Problems.Prepend(settings.Problem).Append(WorldBackups.BeforeStart(install)).Where(r => r.Length > 0).ToList();
        if (settings.Problem.Length + settings.Problems.Count > 0)
            remarks.Insert(0, "Der Server beendet sich vielleicht gleich wieder, weil etwas in seinen Einstellungen nicht stimmt:");
        return remarks;
    }

    // An elevated game ignores the overlay layers of the mods, and Steam would pass the rights on.
    private static void RefuseElevated()
    {
        if (Environment.IsPrivilegedProcess)
            throw new EslException(ExitCode.StartFailed, "Bitte dieses Programm nicht als Administrator ausführen. Das Spiel darf keine Administratorrechte bekommen.");
    }

    private void StartProgram()
    {
        if (install.Side == Side.Server)
        {
            new ServerControl(install).Start();
            return;
        }
        try
        {
            OpenUri(Steam.ClientStartUri);
        }
        catch (System.ComponentModel.Win32Exception e)
        {
            throw new EslException(ExitCode.StartFailed, $"Steam konnte nicht geöffnet werden: {e.Message}", e);
        }
    }
}
