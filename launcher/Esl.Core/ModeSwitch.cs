using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>What the loader will do at the next start (esl/state/mode.json).</summary>
public sealed record LoadMode(bool On, string Profile);

/// <summary>Switches our loader on and off. mode.json is the only file that tells the loader what to do.</summary>
public static class ModeSwitch
{
    private const string SchemaName = "mode";

    private static string PathOf(Installation install) => install.State("mode.json");

    private static readonly ModVersion FirstWithoutFiles = ModVersion.Parse("0.12.0");

    /// <summary>
    /// A server without mode.json: there the loader starts every mod for the server, with the settings of the profile
    /// "standard", and writes nothing down. The first change here does.
    /// </summary>
    internal static bool IsWithoutFiles(Installation install) => install.Side == Side.Server && !File.Exists(PathOf(install))
        && Proxy.StateOf(install) == ProxyState.Ours && Proxy.VersionOf(install.ProxyPath).CompareTo(FirstWithoutFiles) >= 0;

    /// <summary>Writes that down, so that a change of one thing keeps everything else as it is.</summary>
    internal static void WriteDown(Installation install, string changedBy = "launcher")
    {
        if (IsWithoutFiles(install))
            Change(install, changedBy, root => root!);
    }

    /// <summary>Damaged means off, and so does missing except on a server. "profile" without a name means off, too.</summary>
    public static LoadMode Read(Installation install)
    {
        if (IsWithoutFiles(install))
            return new LoadMode(true, Profiles.DefaultId);
        Document document = ReadFile(install);
        string profile = document.IsValid ? document.Root!.Text("profile") : "";
        return new LoadMode(profile.Length > 0 && document.Root!.Text("mode") == "profile", profile);
    }

    /// <summary>
    /// The same rule as in the core (Core::ReadMode), both are tested with tests/fixtures/mode.json: only
    /// "schema" and "mode" decide if the file is usable. Any other value that is not allowed counts as
    /// missing, and the next change removes it.
    /// </summary>
    private static Document ReadFile(Installation install)
    {
        Document document = Documents.Read(PathOf(install), null, Documents.MaxSharedBytes);
        if (document.Root is not JsonObject root)
            return document;
        JsonObject needed = new() { ["schema"] = root["schema"]?.DeepClone(), ["mode"] = root["mode"]?.DeepClone() };
        document = Documents.Classify(needed, SchemaName);
        if (!document.IsValid)
            return document;
        foreach (string key in new[] { "profile", "changedAt", "changedBy", "logLevel", "clearQuarantine" }.Where(root.ContainsKey))
        {
            JsonObject one = (JsonObject)needed.DeepClone();
            one[key] = root[key]?.DeepClone();
            if (Schemas.Validate(SchemaName, one).Count > 0)
                root.Remove(key);
        }
        return document with { Root = root };
    }

    /// <summary>Next start with this profile. Puts our dinput8.dll back in place if it was switched off.</summary>
    public static void UseProfile(Installation install, string profile, string changedBy)
    {
        Profiles.Require(install, profile);
        ProxyState proxy = Proxy.StateOf(install);
        switch (proxy)
        {
            case ProxyState.Foreign:
                throw new EslException(ExitCode.ForeignFileInTheWay, $"Im {install.Side.FolderTitle()} liegt eine fremde „dinput8.dll“. Sie wird nicht überschrieben, deshalb kann der ESL Loader nicht starten.");
            case ProxyState.Missing:
                throw new EslException(ExitCode.InstallNotFound, "Der ESL Loader ist hier noch nicht eingerichtet.");
        }
        Write(install, on: true, profile, changedBy);
        if (proxy == ProxyState.Off)
            Files.Move(install.ProxyOffPath, install.ProxyPath);
    }

    /// <summary>
    /// After an installation: writes "on" with the active profile if nothing says yet what the loader should
    /// do, because without the file it does nothing. A choice of the user is never changed. True if it was written.
    /// </summary>
    public static bool EnsureOn(Installation install, string changedBy)
    {
        if (File.Exists(PathOf(install)) || Proxy.StateOf(install) == ProxyState.Off || Profiles.Active(install) is not Profile active)
            return false;
        Write(install, on: true, active.Id, changedBy);
        return true;
    }

    /// <summary>Another profile, but on stays on and off stays off.</summary>
    internal static void ChooseProfile(Installation install, string profile, string changedBy) => Write(install, Read(install).On, profile, changedBy);

    /// <summary>
    /// Next start without our mods. Renames our dinput8.dll, so that none of our code runs. If foreign DLLs
    /// hang on it (dinput8-chain.ini) or the rename fails, only mode.json says "off".
    /// </summary>
    public static void SwitchOff(Installation install, string changedBy)
    {
        Write(install, on: false, Read(install).Profile, changedBy);
        if (Proxy.StateOf(install) != ProxyState.Ours || Proxy.ChainedDlls(install).Count > 0 || File.Exists(install.ProxyOffPath))
            return;
        try
        {
            Files.Move(install.ProxyPath, install.ProxyOffPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // mode.json already says "off".
        }
    }

    /// <summary>True until the next start if a quarantine was released.</summary>
    public static bool IsReleaseWaiting(Installation install) => WaitingReleases(install).Count > 0;

    internal static List<string> WaitingReleases(Installation install) => ReadFile(install).Root?.Texts("clearQuarantine") ?? new List<string>();

    /// <summary>
    /// Asks the core to end a quarantine at the next start; it removes the entry after use. Any release also
    /// frees locked sets. Mode and profile stay, so a damaged file is refused: they are unknown then.
    /// </summary>
    public static void ReleaseQuarantine(Installation install, string mod, string changedBy) => Change(install, changedBy, root =>
    {
        if (root == null)
            throw new EslException(ExitCode.InternalError, "„mode.json“ ist beschädigt. Bitte zuerst ein Profil wählen und dann die Sperre noch einmal aufheben.");
        if (!root.Texts("clearQuarantine").Contains(mod))
            root.List("clearQuarantine").Add(mod);
        return root;
    });

    private static void Write(Installation install, bool on, string profile, string changedBy) => Change(install, changedBy, root =>
    {
        // Damaged counts as "off" for the loader as well, so a fresh start loses nothing.
        root ??= NewFile();
        root["mode"] = on ? "profile" : "off";
        if (profile.Length > 0)
            root["profile"] = profile;
        return root;
    });

    private static JsonObject NewFile() => new() { ["schema"] = 1, ["mode"] = "off" };

    private static JsonObject NewFileOfDefault() => new() { ["schema"] = 1, ["mode"] = "profile", ["profile"] = Profiles.DefaultId };

    // The change gets null if the file is damaged.
    private static void Change(Installation install, string changedBy, Func<JsonObject?, JsonObject> change)
    {
        string path = PathOf(install);
        using FileLock fileLock = FileLock.ForFile(path);
        Document current = ReadFile(install);
        if (current.State == DocumentState.Newer)
            throw new EslException(ExitCode.InternalError, "„mode.json“ stammt von einer neueren Version und wird nicht geändert.");
        bool isWithoutFiles = IsWithoutFiles(install);
        if (isWithoutFiles)
            Profiles.SaveDefault(install);
        JsonObject root = change(isWithoutFiles ? NewFileOfDefault() : current.State == DocumentState.Missing ? NewFile() : current.Root);
        if (current.State == DocumentState.Damaged)
            Documents.KeepDamaged(path);
        root["changedAt"] = Documents.Now();
        root["changedBy"] = changedBy;
        Documents.Write(path, SchemaName, root);
    }
}
