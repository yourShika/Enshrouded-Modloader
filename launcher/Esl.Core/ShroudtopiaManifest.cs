using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Esl.Core;

/// <summary>Writes the esl.mod.json for a package that was made for Shroudtopia (contracts 4.4).</summary>
internal static class ShroudtopiaManifest
{
    /// <summary>From here on they need no adapter and have their own package.</summary>
    private static readonly ModVersion FirstOwnVersion = new(2, 0, 0);

    /// <summary>What we know about the builds of the two own mods that need the adapter.</summary>
    private static readonly Dictionary<string, (string Group, string UserFile)> OwnMods = new()
    {
        ["loot_mod"] = ("autoloot", "loot_settings.json"),
        ["minimap_mod"] = ("hud-minimap", "cave_trails"),
    };

    /// <summary>
    /// True for a build of an own mod that also starts without the adapter. Through the adapter it would keep
    /// its settings and lists in its package folder, where the launcher does not look.
    /// </summary>
    public static bool HasOwnPackage(string id, ModVersion version) => OwnMods.ContainsKey(id) && version.CompareTo(FirstOwnVersion) >= 0;

    /// <summary>The hash list "files" is still empty.</summary>
    public static JsonObject Create(JsonObject mod, string entryFile)
    {
        string original = mod.Text("id"), id = OwnId(original);
        JsonObject root = new()
        {
            ["schema"] = 1,
            ["id"] = id,
            ["name"] = mod.Text("name", original),
            ["version"] = FullVersion(mod.Text("version")),
            ["authors"] = JsonAccess.ToArray(mod.Texts("authors") is { Count: > 0 } authors ? authors : new[] { mod.Text("author") }.Where(a => a.Length > 0)),
            ["description"] = new JsonObject { ["de"] = "Herkunft nicht geprüft. " + mod.Text("description") },
            ["stability"] = "experimental",
            ["sides"] = JsonAccess.ToArray(OwnMods.ContainsKey(id) ? new[] { "client" } : new[] { "client", "server" }),
            ["entry"] = new JsonObject { ["type"] = Manifest.TypeShroudtopia, ["file"] = entryFile },
            ["loader"] = ">=0.9.0 <2.0.0",
            ["game"] = new JsonObject { ["tested"] = new JsonArray(), ["policy"] = "warn" },
            ["requires"] = new JsonArray(),
            ["conflicts"] = new JsonArray(),
            ["replaces"] = new JsonArray(new JsonObject { ["loader"] = "shroudtopia", ["id"] = original }),
            ["counterpart"] = new JsonObject { ["required"] = false, ["note"] = new JsonObject { ["de"] = "Dazu macht das Paket keine Angabe." } },
            ["imports"] = new JsonArray(new JsonObject
            {
                ["kind"] = "json-block", ["from"] = "shroudtopia.json", ["pointer"] = "/mods/" + original.Replace("~", "~0", StringComparison.Ordinal).Replace("/", "~1", StringComparison.Ordinal), ["to"] = "config/settings.json",
            }),
            ["files"] = new JsonObject(),
            ["userFiles"] = new JsonArray(),
        };
        if (OwnMods.TryGetValue(id, out (string Group, string UserFile) own))
        {
            root["groups"] = JsonAccess.ToArray(new[] { own.Group });
            root["userFiles"] = JsonAccess.ToArray(new[] { own.UserFile });
        }
        return root;
    }

    // Shroudtopia takes any text, for example "Flight Mod". Here the id is also the name of a folder.
    private static string OwnId(string text) =>
        SafeNames.IsId(text) ? text : Regex.Replace(text.ToLowerInvariant(), "[^a-z0-9-]+", "_", RegexOptions.CultureInvariant).Trim('_', '-');

    // Shroudtopia allows "1.2". A text that is no number stays as it is and is refused by the check.
    private static string FullVersion(string text)
    {
        int parts = text.Split('.').Length;
        return parts < 3 ? text + string.Concat(Enumerable.Repeat(".0", 3 - parts)) : text;
    }
}
