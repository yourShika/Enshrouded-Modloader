using System.Text.Json;
using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

/// <summary>
/// Runs the shared cases of loader and launcher (tests/fixtures/resolve, format in its README.md) and the
/// launcher's own ones in the same format (launcher/tests/resolve).
/// </summary>
public static class ResolveTests
{
    [Test(2)]
    public static void SharedCases()
    {
        string folder = Environment.GetEnvironmentVariable("ESL_RESOLVE_CASES") is { Length: > 0 } other ? other
            : Path.Combine(Sources.Repository, "tests", "fixtures", "resolve");
        if (!Directory.Exists(folder))
            throw new SkipException("tests/fixtures/resolve comes with the loader");
        HashSet<string> seen = Run(folder);
        foreach (ModState state in Enum.GetValues<ModState>())
            Check.That(seen.Contains(NameOf(state)), "no case for " + state);
    }

    [Test(2)]
    public static void OwnCases() => Run(Path.Combine(Sources.Repository, "launcher", "tests", "resolve"));

    private static string NameOf(ModState state) => state == ModState.Load ? "loaded" : JsonNamingPolicy.SnakeCaseLower.ConvertName(state.ToString());

    private static HashSet<string> Run(string folder)
    {
        string[] files = Directory.GetFiles(folder, "*.json");
        Check.That(files.Length > 0, "no cases");
        HashSet<string> seen = new();
        List<string> failures = new();
        foreach (string file in files)
        {
            JsonObject test = Documents.ParseObject(File.ReadAllBytes(file));
            JsonObject expect = test.Object("expect")!;
            Resolution result = Resolver.Resolve(ReadInput(test.Object("input")!));
            string name = Path.GetFileNameWithoutExtension(file);
            string wantedOrder = string.Join(" ", expect.Texts("order")), order = string.Join(" ", result.Order);
            if (order != wantedOrder)
                failures.Add($"{name}: order <{order}>, expected <{wantedOrder}>");
            string wanted = string.Join(" ", expect.Object("states")!.OrderBy(s => s.Key, StringComparer.Ordinal).Select(s => $"{s.Key}={s.Value}"));
            string states = string.Join(" ", result.Decisions.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => $"{d.Key}={NameOf(d.Value.State)}"));
            if (states != wanted)
                failures.Add($"{name}: states <{states}>, expected <{wanted}>");
            foreach (ModDecision decision in result.Decisions.Values)
            {
                seen.Add(NameOf(decision.State));
                if ((decision.State == ModState.Load) != (decision.Reason.Length == 0))
                    failures.Add($"{name}: {decision.Folder} needs a reason exactly if it is left out");
            }
        }
        Check.That(failures.Count == 0, string.Join("\n", failures));
        Console.WriteLine($"      {files.Length} cases");
        return seen;
    }

    private static ResolveInput ReadInput(JsonObject input)
    {
        string root = TestFolder.New("resolve");
        foreach ((string path, JsonNode? content) in input.Object("foreignFiles")!)
        {
            string target = Core.Files.Join(root, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.WriteAllText(target, content!.GetValue<string>());
        }
        HashSet<string> enabled = input.Object("profile")!.Object("mods")!.Where(m => ((JsonObject)m.Value!).Flag("enabled")).Select(m => m.Key).ToHashSet();
        return new ResolveInput(input.Text("side") == "server" ? Side.Server : Side.Client, ModVersion.Parse(input.Text("loaderVersion", "0.9.0")),
            input.Text("gameBuild", Installation.UnknownBuild), enabled, input.Objects("manifests").Select(ReadCandidate).ToList(),
            ForeignScanner.Scan(root, ForeignScanner.BuiltInRules(), ownProxy: false),
            input.Object("quarantine")!.Objects("mods").Select(m => (m.Text("id"), m.Text("sha256"))).ToHashSet());
    }

    private static ModCandidate ReadCandidate(JsonObject item)
    {
        string problem = "Das Paket hat keine lesbare Beschreibung.";
        Manifest? manifest = item.Object("manifest") is JsonObject root ? Manifest.TryCreate(root, out problem) : null;
        string fault = item.Object("disk")?.Count > 0 ? "Eine Datei ist nicht in Ordnung." : "";
        return manifest == null ? new ModCandidate(item.Text("folder"), null, problem, "", "")
            : new ModCandidate(item.Text("folder"), manifest, "", fault, manifest.ModFiles[manifest.EntryFile]);
    }
}
