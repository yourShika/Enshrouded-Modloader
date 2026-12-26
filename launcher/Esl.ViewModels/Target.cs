using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Everything that the window shows about one installation, read at one moment. OldProfiles: what happened to
/// the ready-made profiles of old versions. Since: when the running program started, if that is known.</summary>
internal sealed record TargetState(Installation Install, ProxyState Proxy, LoadMode Mode, IReadOnlyList<Profile> Profiles, Profile? Active,
    bool IsRunning, ServerPhase Phase, InstallStatus Status, ForeignReport Foreign, IReadOnlyList<ModCandidate> Mods, CutOffOperation CutOff, Message? OldProfiles, string LedgerProblem, DateTime? Since)
{
    public bool IsCoreMissing { get; } = Install.IsCoreMissing;

    /// <summary>False for a server without a settings file: it has no name and no passwords yet.</summary>
    public bool HasServerSettings { get; } = Install.Side == Side.Client || File.Exists(ServerConfig.PathOf(Install));

    /// <summary>Set if the server went off without being stopped.</summary>
    public EndedRun? Ended { get; init; }

    /// <summary>
    /// The profile that the running program really uses, if it is another one than the chosen one, whose pages the
    /// window shows. Null also if no mods run.
    /// </summary>
    public (string Id, string Name)? RunningOther => Status is { Running: true, Mode: "profile" or "fallback", Profile: { Length: > 0 } id } && id != Active?.Id
        ? (id, Profiles.FirstOrDefault(p => p.Id == id)?.Name ?? id) : null;

    /// <summary>It runs, but nothing says with which profile: without our loader, or the loader has not reported yet.</summary>
    public bool IsProfileUnknown => IsRunning && !Status.Running;

    /// <summary>It runs and this user may not open it: a Windows service, or the program of another account.</summary>
    public bool IsElsewhere => IsRunning && Since == null && Phase is ServerPhase.Stopped or ServerPhase.NotManaged;

    public Profile RequireProfile() => Active ?? throw new EslException(ExitCode.Usage, "Es gibt noch kein Profil. Richte zuerst den ESL Loader ein.");

    public string NameOf(string mod) => Mods.FirstOrDefault(m => m.Id == mod)?.Manifest?.Name ?? ModStore.NameOf(Install, mod);
}

/// <summary>One of the two targets: its folder and, for the server, the control of the process.</summary>
internal sealed class Target
{
    private bool isTidy;

    public Target(Side side) => Side = side;

    public Side Side { get; }
    public Installation? Install { get; private set; }
    public ServerControl? Server { get; private set; }

    public void Use(Installation? install)
    {
        Install = install;
        isTidy = false;
        Server = install is { Side: Side.Server } ? new ServerControl(install) : null;
    }

    /// <summary>A program of another account runs without a known start.</summary>
    public (ServerPhase Phase, bool IsRunning, DateTime? Since) Look()
    {
        ServerPhase phase = Server?.Phase() ?? ServerPhase.Stopped;
        DateTime? since = Processes.FindByPath(Install!.ExePath).FirstOrDefault()?.CreatedUtc;
        return (phase, since != null || phase != ServerPhase.Stopped || (Server == null && Processes.IsRunning(Install.ExePath)), since);
    }

    public TargetState Read()
    {
        Installation install = Install!;
        CutOffOperation cutOff = Operation.CleanUp(install);
        Message? oldProfiles = WithoutTemplates(install);
        (ServerPhase phase, bool isRunning, DateTime? since) = Look();
        return new TargetState(install, Core.Proxy.StateOf(install), ModeSwitch.Read(install), Profiles.List(install), Profiles.Active(install),
            isRunning, phase, StatusReader.Read(install), ForeignScanner.Scan(install), ModStore.Load(install), cutOff, oldProfiles, Ledger.Read(install).Problem, since)
        {
            Ended = Server?.EndedByItself(),
        };
    }

    // Once for every opened folder. The core does nothing while the program runs, so then it stays to be done.
    private Message? WithoutTemplates(Installation install)
    {
        if (isTidy || Processes.IsRunning(install.ExePath))
            return null;
        isTidy = true;
        try
        {
            // Good to know, but there is nothing to do.
            return Profiles.RemoveTemplates(install, ShellViewModel.ChangedBy) is { Length: > 0 } text ? new Message(text, Tone.Neutral) : null;
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            // They still work, and the next start of this program tries it again.
            return new Message($"Die alten Profile konnten nicht angepasst werden. {FileErrors.TextOf(e)}", Tone.Attention);
        }
    }
}

/// <summary>launcher.json: the folders that the user chose and the target shown last.</summary>
internal sealed class LauncherSettings
{
    private readonly string path;
    private readonly JsonObject root;

    public LauncherSettings(string dataRoot)
    {
        path = Path.Combine(dataRoot, "EnshroudedModloader", "launcher.json");
        try
        {
            root = Documents.Read(path, null).Root ?? new JsonObject { ["schema"] = 1 };
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            // The window opens without it. Saving reads the file again.
            root = new JsonObject { ["schema"] = 1 };
        }
    }

    public Side Side => root.Text("side") == Side.Server.Id() ? Side.Server : Side.Client;

    /// <summary>For the next start only, so a file that cannot be written now is no reason to stop.</summary>
    public void RememberSide(Side side)
    {
        try
        {
            Save("side", side.Id());
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>The chosen folder, or empty for the one that Steam names.</summary>
    public string FolderOf(Side side) => root.Text(side.Id());

    public void SetFolder(Side side, string folder) => Save(side.Id(), folder);

    private void Save(string key, string value)
    {
        if (root.Text(key) == value)
            return;
        root[key] = value;
        // Another window may have chosen the folder of the other target since the start.
        using FileLock fileLock = FileLock.ForFile(path);
        JsonObject present = Documents.Read(path, null).Root ?? new JsonObject { ["schema"] = 1 };
        present[key] = value;
        Files.WriteAtomic(path, Documents.ToBytes(present));
    }
}
