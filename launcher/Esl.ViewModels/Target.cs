using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Everything that the window shows about one installation, read at one moment.</summary>
internal sealed record TargetState(Installation Install, ProxyState Proxy, LoadMode Mode, IReadOnlyList<Profile> Profiles, Profile? Active,
    bool IsRunning, ServerPhase Phase, InstallStatus Status, ForeignReport Foreign, IReadOnlyList<ModCandidate> Mods)
{
    public Profile RequireProfile() => Active ?? throw new EslException(ExitCode.Usage, "Es gibt noch kein Profil. Installiere zuerst den Modloader.");

    public string NameOf(string mod) => mod == Installation.LoaderOwner ? Core.Proxy.ProductName : Mods.FirstOrDefault(m => m.Id == mod)?.Manifest?.Name ?? mod;
}

/// <summary>One of the two targets: its folder and, for the server, the control of the process.</summary>
internal sealed class Target
{
    public Target(Side side) => Side = side;

    public Side Side { get; }
    public Installation? Install { get; private set; }
    public ServerControl? Server { get; private set; }

    public void Use(Installation? install)
    {
        Install = install;
        Server = install is { Side: Side.Server } ? new ServerControl(install) : null;
    }

    public (bool Running, ServerPhase Phase) Look() => Server != null
        ? (Server.Phase() is var phase && phase != ServerPhase.Stopped, phase)
        : (Processes.IsRunning(Install!.ExePath), ServerPhase.Stopped);

    public TargetState Read()
    {
        Installation install = Install!;
        (bool running, ServerPhase phase) = Look();
        return new TargetState(install, Core.Proxy.StateOf(install), ModeSwitch.Read(install), Profiles.List(install), Profiles.Active(install),
            running, phase, StatusReader.Read(install), ForeignScanner.Scan(install), ModStore.Load(install));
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
        root = Documents.Read(path, null).Root ?? new JsonObject { ["schema"] = 1 };
    }

    public Side Side
    {
        get => root.Text("side") == Side.Server.Id() ? Side.Server : Side.Client;
        set => Save("side", value.Id());
    }

    /// <summary>The chosen folder, or empty for the one that Steam names.</summary>
    public string FolderOf(Side side) => root.Text(side.Id());

    public void SetFolder(Side side, string folder) => Save(side.Id(), folder);

    private void Save(string key, string value)
    {
        if (root.Text(key) == value)
            return;
        root[key] = value;
        Files.WriteAtomic(path, Documents.ToBytes(root));
    }
}
