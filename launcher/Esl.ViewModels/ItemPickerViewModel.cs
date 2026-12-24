using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Finds items by name or number, for the exclusion list and for the lists of single players.</summary>
public sealed class ItemPickerViewModel : ObservableObject
{
    private const int MaxHits = 50;
    private const int MinLetters = 2;

    private readonly Func<IReadOnlyList<Exclusion>, Task> add;
    private ItemCatalog? catalog;
    private IReadOnlySet<string> present = new HashSet<string>();
    private string searchText = "";
    private string hint = "";

    internal ItemPickerViewModel(Func<IReadOnlyList<Exclusion>, Task> add) => this.add = add;

    public string SearchText
    {
        get => searchText;
        set
        {
            if (Set(ref searchText, value ?? ""))
                Search();
        }
    }

    public ObservableCollection<ItemHit> Hits { get; } = new();

    public string Hint { get => hint; private set => Set(ref hint, value); }

    internal void Show(ItemCatalog nextCatalog, IReadOnlySet<string> nextPresent)
    {
        catalog = nextCatalog;
        present = nextPresent;
        Search();
    }

    private void Search()
    {
        string text = searchText.Trim();
        string? id = ItemCatalog.NormaliseId(text);
        List<CatalogItem> found = id != null ? new List<CatalogItem> { catalog?.Find(id) ?? new CatalogItem(id, "", "", "", "") }
            : text.Length < MinLetters ? new List<CatalogItem>() : catalog?.Search(text) ?? new List<CatalogItem>();
        Hits.Sync(found.Take(MaxHits).Select(ToHit).ToList(), (shown, hit) => (shown.Title, shown.Detail, shown.IsPresent, shown.AllText) == (hit.Title, hit.Detail, hit.IsPresent, hit.AllText),
            hit => hit, (_, _) => { });
        Hint = catalog?.IsAvailable != true && id == null ? $"{ItemCatalog.MissingHint} Bis dahin geht es mit der Nummer, zum Beispiel 0xACB994B8."
            : text.Length < MinLetters ? "Gib einen Namen oder eine Nummer ein."
            : found.Count == 0 ? $"Kein Gegenstand passt zu „{text}“."
            : found.Count > MaxHits ? $"{found.Count} Treffer, die ersten {MaxHits} sind zu sehen. Gib mehr vom Namen ein." : "";
    }

    // Names are not unique in the game: doubles can be added together.
    private ItemHit ToHit(CatalogItem item)
    {
        List<CatalogItem> same = item.German.Length > 0 ? catalog!.WithName(item.German) : new List<CatalogItem>();
        return new ItemHit(item.Title, string.Join(" · ", new[] { item.Category, item.Key, item.Id }.Where(t => t.Length > 0)), present.Contains(item.Id),
            same.Count > 1 ? $"Alle {same.Count} mit diesem Namen" : "",
            new Command(() => add(new[] { ToExclusion(item) })), new Command(() => add(same.Select(ToExclusion).ToList())));
    }

    private static Exclusion ToExclusion(CatalogItem item) => new(item.Id, item.German.Length + item.English.Length > 0 ? item.Title : "");
}

/// <summary>One item that was found. AllText is empty if its name is unique.</summary>
public sealed record ItemHit(string Title, string Detail, bool IsPresent, string AllText, Command AddCommand, Command AddAllCommand)
{
    public bool CanAdd => !IsPresent;
    public bool HasDoubles => AllText.Length > 0;

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Title;
}

/// <summary>One item in a list of exclusions.</summary>
public sealed record ItemRow(string Id, string Name, Command RemoveCommand)
{
    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;

    internal static string NameOf(ItemCatalog catalog, string id, string memo = "") =>
        catalog.Find(id)?.Title ?? (memo.Length > 0 ? memo : ItemCatalog.UnknownName(id));
}
