using System.Collections.ObjectModel;

namespace Esl.ViewModels;

internal static class Lists
{
    /// <summary>
    /// Brings the rows to the new content and keeps the row objects of entries that stay, so that the focus
    /// and a half-typed text survive a refresh.
    /// </summary>
    public static void Sync<TRow, TItem>(this ObservableCollection<TRow> rows, IReadOnlyList<TItem> items, Func<TRow, TItem, bool> isSame,
        Func<TItem, TRow> create, Action<TRow, TItem> update)
    {
        for (int i = 0; i < items.Count; ++i)
        {
            TItem item = items[i];
            int at = i;
            while (at < rows.Count && !isSame(rows[at], item))
                ++at;
            TRow row = at < rows.Count ? rows[at] : create(item);
            update(row, item);
            if (at >= rows.Count)
                rows.Insert(i, row);
            else if (at != i)
                rows.Move(at, i);
        }
        while (rows.Count > items.Count)
            rows.RemoveAt(rows.Count - 1);
    }
}
