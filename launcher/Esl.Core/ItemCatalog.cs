using System.Globalization;
using System.Text.Json.Nodes;

namespace Esl.Core;

public sealed record CatalogItem(string Id, string German, string English, string Key, string Category)
{
    public string Title => German.Length > 0 ? German : English.Length > 0 ? English : Key.Length > 0 ? Key : ItemCatalog.UnknownName(Id);
}

/// <summary>Item names that Loot Magnet wrote from the user's own game files (contracts 9 rules 8 and 9).</summary>
public sealed class ItemCatalog
{
    public const string MissingHint = "Namen erscheinen nach dem ersten Spielstart mit Loot Magnet.";

    private readonly Dictionary<string, CatalogItem> byId;

    private ItemCatalog(Dictionary<string, CatalogItem> byId) => this.byId = byId;

    public bool IsAvailable => byId.Count > 0;

    public static ItemCatalog Read(Installation install)
    {
        JsonObject? root = Documents.Read(Path.Combine(install.DataOf("loot_mod"), "item_catalog.json"), "item_catalog").Root;
        Dictionary<string, CatalogItem> items = new();
        foreach (JsonObject item in root?.Objects("items") ?? Enumerable.Empty<JsonObject>())
            items[item.Text("id")] = new CatalogItem(item.Text("id"), item.Text("de"), item.Text("en"), item.Text("key"), item.Text("category"));
        return new ItemCatalog(items);
    }

    public static string UnknownName(string id) => $"Unbekannter Gegenstand {id}";

    public CatalogItem? Find(string id) => byId.GetValueOrDefault(id);

    /// <summary>Items whose names, internal key or id contain the text, sorted by name.</summary>
    public List<CatalogItem> Search(string text) => byId.Values
        .Where(i => new[] { i.German, i.English, i.Key, i.Id }.Any(t => t.Contains(text, StringComparison.OrdinalIgnoreCase)))
        .OrderBy(i => i.Title, StringComparer.OrdinalIgnoreCase).ThenBy(i => i.Id, StringComparer.Ordinal).ToList();

    /// <summary>All items with exactly this name. Names are not unique in the game.</summary>
    public List<CatalogItem> WithName(string name) => byId.Values
        .Where(i => i.German.Equals(name, StringComparison.OrdinalIgnoreCase) || i.English.Equals(name, StringComparison.OrdinalIgnoreCase))
        .OrderBy(i => i.Id, StringComparer.Ordinal).ToList();

    /// <summary>"0xacb994b8" becomes "0xACB994B8"; anything else is null.</summary>
    public static string? NormaliseId(string text)
    {
        string trimmed = text.Trim();
        return trimmed.Length == 10 && trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
            && uint.TryParse(trimmed.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out uint id) && id != 0
            ? string.Create(CultureInfo.InvariantCulture, $"0x{id:X8}") : null;
    }

    public static string RequireId(string text) => NormaliseId(text)
        ?? throw new EslException(ExitCode.Usage, $"„{text}“ ist keine Gegenstandsnummer. Beispiel: 0xACB994B8.");
}
