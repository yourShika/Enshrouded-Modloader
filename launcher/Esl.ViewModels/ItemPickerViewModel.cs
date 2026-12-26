using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>
/// Finds items by name, for the list of the game and for the lists of single players. Many items of the game
/// share a name and nobody can tell them apart, so they are one hit until the user wants to see each of them.
/// </summary>
public sealed class ItemPickerViewModel : ObservableObject
{
    private const int FirstHits = 6, MoreHits = 30;
    private const int MinLetters = 2;

    private readonly Func<IReadOnlyList<Exclusion>, Task> add;
    private ItemCatalog? catalog;
    private IReadOnlySet<string> present = new HashSet<string>();
    private string searchText = "";
    private string hint = "";
    private string moreText = "";
    private string splitName = "";
    private int room = FirstHits;

    internal ItemPickerViewModel(Func<IReadOnlyList<Exclusion>, Task> add)
    {
        this.add = add;
        MoreCommand = new Command(() =>
        {
            room += MoreHits;
            Search();
        });
    }

    public string SearchText
    {
        get => searchText;
        set
        {
            if (!Set(ref searchText, value ?? ""))
                return;
            splitName = "";
            room = FirstHits;
            Search();
        }
    }

    public ObservableCollection<ItemHit> Hits { get; } = new();

    public string Hint { get => hint; private set => Set(ref hint, value); }

    /// <summary>Empty if every hit is to be seen.</summary>
    public string MoreText
    {
        get => moreText;
        private set
        {
            if (Set(ref moreText, value))
                Raise(nameof(HasMore));
        }
    }

    public bool HasMore => MoreText.Length > 0;
    public Command MoreCommand { get; }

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
        bool hasNames = catalog?.IsAvailable == true;
        List<ItemHit> found = id != null ? new List<ItemHit> { ToHit(new[] { catalog?.Find(id) ?? new CatalogItem(id, "", "", "", "") }, text) }
            : text.Length < MinLetters || !hasNames ? new List<ItemHit>()
            : catalog!.Search(text).GroupBy(i => i.Title, StringComparer.OrdinalIgnoreCase).OrderBy(g => Rank(g.Key, text))
                .SelectMany(g => g.Key == splitName ? g.Select(i => ToHit(new[] { i }, text, i.Key)) : new[] { ToHit(g.ToList(), text) }).ToList();
        // A button for one or two more would take as much room as they do.
        int shownCount = found.Count <= room + 2 ? found.Count : room;
        Hits.Sync(found.Take(shownCount).ToList(), (shown, hit) => (shown.Title, shown.Detail, shown.IsPresent, shown.Ids) == (hit.Title, hit.Detail, hit.IsPresent, hit.Ids), hit => hit, (_, _) => { });
        MoreText = found.Count > shownCount ? $"Weitere anzeigen ({found.Count - shownCount})" : "";
        Hint = !hasNames && id == null ? "Die Namen kommen aus deinem Spiel. Starte es einmal mit Loot Magnet, danach kannst du hier suchen."
            : text.Length < MinLetters ? "Gib mindestens zwei Buchstaben ein."
            : found.Count == 0 ? $"Kein Gegenstand passt zu „{text}“." : "";
    }

    // What begins with the text first, then what contains it, then what only fits in English or by its internal name.
    private static int Rank(string title, string text) => title.StartsWith(text, StringComparison.OrdinalIgnoreCase) ? 0 : title.Contains(text, StringComparison.OrdinalIgnoreCase) ? 1 : 2;

    private ItemHit ToHit(IReadOnlyList<CatalogItem> items, string text, string detail = "")
    {
        CatalogItem first = items[0];
        int known = items.Count(i => present.Contains(i.Id));
        // Without this nobody understands why it was found.
        if (detail.Length == 0 && !first.Title.Contains(text, StringComparison.OrdinalIgnoreCase) && first.English.Contains(text, StringComparison.OrdinalIgnoreCase))
            detail = $"Englisch: {first.English}";
        if (items.Count > 1)
            detail = $"{items.Count} Gegenstände heißen so{(known > 0 && known < items.Count ? $", {known} davon {(known == 1 ? "steht" : "stehen")} schon auf der Liste" : "")}. {detail}".Trim();
        return new ItemHit(first.Title, detail, known == items.Count, items.Count > 1, string.Join(" ", items.Select(i => i.Id)),
            new Command(() => add(items.Select(ToExclusion).ToList())),
            new Command(() =>
            {
                splitName = first.Title;
                room = Math.Max(room, items.Count + FirstHits);
                Search();
            }));
    }

    private static Exclusion ToExclusion(CatalogItem item) => new(item.Id, item.German.Length + item.English.Length > 0 ? item.Title : "");
}

/// <summary>What was found: one item, or all that share a name.</summary>
public sealed record ItemHit(string Title, string Detail, bool IsPresent, bool IsGroup, string Ids, Command AddCommand, Command SplitCommand)
{
    public bool CanAdd => !IsPresent;

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Title;
}

/// <summary>A name on a list of what is never collected, with all its items that are on the list.</summary>
public sealed record ItemRow(string Name, string Detail, string Ids, Command RemoveCommand)
{
    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;

    /// <summary>Memo: the name that was stored with the item, for one that the catalogue does not know.</summary>
    internal static void Sync(ObservableCollection<ItemRow> rows, IEnumerable<(string Id, string Memo)> items, ItemCatalog catalog, Func<IReadOnlyList<string>, Task> remove) =>
        rows.Sync(items.GroupBy(i => NameOf(catalog, i.Id, i.Memo), i => i.Id, StringComparer.OrdinalIgnoreCase).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(g => (Name: g.Key, Ids: g.ToList())).ToList(),
            (row, item) => row.Name == item.Name && row.Ids == string.Join(" ", item.Ids),
            item => new ItemRow(item.Name, item.Ids.Count > 1 ? $"{item.Ids.Count} Gegenstände heißen so" : "", string.Join(" ", item.Ids), new Command(() => remove(item.Ids))), (_, _) => { });

    private static string NameOf(ItemCatalog catalog, string id, string memo) =>
        catalog.Find(id)?.Title ?? (memo.Length > 0 ? memo : ItemCatalog.UnknownName(id));
}
