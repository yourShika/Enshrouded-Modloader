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
        StartProgram();
        return remarks;
    }

    /// <summary>Starts without our mods. Returns the honest text about what is still active.</summary>
    public string WithoutMods()
    {
        RefuseElevated();
        if (Directory.Exists(install.EslDirectory))
        {
            using (Operation.Begin(install))
                ModeSwitch.SwitchOff(install, changedBy);
        }
        else if (Processes.IsRunning(install.ExePath))
        {
            throw new EslException(ExitCode.GameRunning, $"Der {install.Side.Title()} läuft schon.");
        }
        string text = OffText(ForeignScanner.Scan(install));
        StartProgram();
        return text;
    }

    /// <summary>"Vanilla" is only said if nothing else was found.</summary>
    public static string OffText(ForeignReport foreign)
    {
        List<string> active = foreign.StillActive();
        return active.Count == 0
            ? "Vanilla: Es wurden keine Mods und keine anderen Loader gefunden."
            : $"Eigene Mods aus. Fremde Loader sind noch aktiv: {string.Join(", ", active)}. Ein völlig unverändertes Spiel ist damit nicht nachgewiesen.";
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
