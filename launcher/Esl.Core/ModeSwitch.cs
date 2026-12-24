using System.Text.Json.Nodes;

namespace Esl.Core;

/// <summary>What the loader will do at the next start (esl/state/mode.json).</summary>
public sealed record LoadMode(bool On, string Profile);

/// <summary>Switches our loader on and off. mode.json is the only file that tells the loader what to do.</summary>
public static class ModeSwitch
{
    private const string SchemaName = "mode";

    private static string PathOf(Installation install) => install.State("mode.json");

    /// <summary>Missing or damaged means off. "profile" without a name means off, too.</summary>
    public static LoadMode Read(Installation install)
    {
        Document document = Documents.Read(PathOf(install), SchemaName);
        string profile = document.IsValid ? document.Root!.Text("profile") : "";
        return new LoadMode(profile.Length > 0 && document.Root!.Text("mode") == "profile", profile);
    }

    /// <summary>Time of the last change, for "wartet auf Neustart".</summary>
    public static string ChangedAt(Installation install) => Documents.Read(PathOf(install), SchemaName).Root?.Text("changedAt") ?? "";

    /// <summary>Next start with this profile. Puts our dinput8.dll back in place if it was switched off.</summary>
    public static void UseProfile(Installation install, string profile, string changedBy)
    {
        Profiles.Require(install, profile);
        ProxyState proxy = Proxy.StateOf(install);
        switch (proxy)
        {
            case ProxyState.Foreign:
                throw new EslException(ExitCode.ForeignFileInTheWay, "Im Spielordner liegt eine fremde „dinput8.dll“. Sie wird nicht überschrieben, deshalb kann der Modloader nicht starten.");
            case ProxyState.Missing:
                throw new EslException(ExitCode.InstallNotFound, "Der Modloader ist in diesem Ordner nicht installiert.");
        }
        Write(install, on: true, profile, changedBy);
        if (proxy == ProxyState.Off)
            Files.Move(install.ProxyOffPath, install.ProxyPath);
    }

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
    public static bool IsReleaseWaiting(Installation install) => Documents.Read(PathOf(install), SchemaName).Root?.Texts("clearQuarantine").Any() ?? false;

    /// <summary>Asks the core to end a quarantine at the next start; it removes the entry after use. Any release also frees locked sets.</summary>
    public static void ReleaseQuarantine(Installation install, string mod, string changedBy) => Change(install, changedBy, root =>
    {
        if (!root.Texts("clearQuarantine").Contains(mod))
            root.List("clearQuarantine").Add(mod);
    });

    private static void Write(Installation install, bool on, string profile, string changedBy) => Change(install, changedBy, root =>
    {
        root["mode"] = on ? "profile" : "off";
        if (profile.Length > 0)
            root["profile"] = profile;
    });

    private static void Change(Installation install, string changedBy, Action<JsonObject> change)
    {
        string path = PathOf(install);
        using FileLock fileLock = FileLock.ForFile(path);
        Document current = Documents.Read(path, SchemaName);
        if (current.State == DocumentState.Newer)
            throw new EslException(ExitCode.InternalError, "„mode.json“ stammt von einer neueren Version und wird nicht geändert.");
        if (current.State == DocumentState.Damaged)
            Documents.KeepDamaged(path);
        // Damaged counts as "off" for the loader as well, so a fresh start loses nothing.
        JsonObject root = current.Root ?? new JsonObject { ["schema"] = 1, ["mode"] = "off" };
        change(root);
        root["changedAt"] = Documents.Now();
        root["changedBy"] = changedBy;
        Documents.Write(path, SchemaName, root);
    }
}
