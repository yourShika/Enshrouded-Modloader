namespace Esl.Core;

/// <summary>One finding about the files that we placed. Foreign: another program owns the name now.</summary>
public sealed record VerifyFinding(string Path, string Problem, bool Foreign);

/// <summary>Compares every recorded file with the disk. Changes nothing.</summary>
public static class Verifier
{
    public static List<VerifyFinding> Run(Installation install)
    {
        List<VerifyFinding> findings = new();
        Ledger ledger = Ledger.Read(install);
        if (ledger.Problem.Length > 0)
            findings.Add(new VerifyFinding("esl/state/ledger.json", ledger.Problem, false));
        foreach (System.Text.Json.Nodes.JsonObject entry in ledger.Entries())
        {
            string path = entry.Text("path");
            string full;
            try
            {
                full = SafeNames.Resolve(install.Root, path);
            }
            catch (EslException e)
            {
                findings.Add(new VerifyFinding(path, e.Message, false));
                continue;
            }
            if (path == Installation.ProxyName && !File.Exists(full) && File.Exists(install.ProxyOffPath))
                full = install.ProxyOffPath;
            if (!File.Exists(full))
                findings.Add(new VerifyFinding(path, "fehlt", false));
            else if (Files.Sha256(full) != entry.Text("sha256"))
                findings.Add(new VerifyFinding(path, path == Installation.ProxyName ? "gehört jetzt einem anderen Programm oder wurde verändert" : "wurde verändert", path == Installation.ProxyName));
        }
        foreach (ModCandidate mod in ModStore.Load(install).Where(m => m.ManifestProblem.Length > 0))
            findings.Add(new VerifyFinding($"esl/mods/{mod.Folder}/{Manifest.FileName}", mod.ManifestProblem, false));
        const string core = "esl/loader/esl_core.dll";
        // Copied by hand there is no entry for it, and dinput8.dll alone does nothing.
        if (Proxy.StateOf(install) is ProxyState.Ours or ProxyState.Off && install.IsCoreMissing && findings.All(f => f.Path != core))
            findings.Add(new VerifyFinding(core, "fehlt", false));
        return findings;
    }
}
