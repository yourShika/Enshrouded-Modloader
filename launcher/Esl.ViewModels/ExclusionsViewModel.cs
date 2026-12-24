using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>What Loot Magnet never collects by itself, per profile. Holding E still works for everything.</summary>
public sealed class ExclusionsViewModel : PageViewModel
{
    private string summary = "";
    private string problem = "";
    private bool canChange;
    private bool canReset;

    internal ExclusionsViewModel(ShellViewModel shell) : base(shell, "Ausschlüsse")
    {
        Picker = new ItemPickerViewModel(items => Change(list => list.Add(items)));
        ResetCommand = new Command(AskReset);
    }

    public ItemPickerViewModel Picker { get; }

    public ObservableCollection<ItemRow> Rows { get; } = new();

    public string Summary { get => summary; private set => Set(ref summary, value); }

    /// <summary>What is wrong with the file, in plain words.</summary>
    public string Problem { get => problem; private set => Set(ref problem, value); }

    /// <summary>False for a damaged list and for one of a newer version.</summary>
    public bool CanChange { get => canChange; private set => Set(ref canChange, value); }

    /// <summary>Only for a damaged list: starting again deletes nothing that is still readable.</summary>
    public bool CanReset { get => canReset; private set => Set(ref canReset, value); }

    public Command ResetCommand { get; }

    public override bool IsFor(Side side) => side == Side.Client;

    internal override Action Read(TargetState state)
    {
        if (state.Active is not Profile profile || state.Mods.All(m => m.Id != "loot_mod"))
            return () => NotReady = "Die Ausschlussliste gehört zu Loot Magnet. Die Mod ist hier nicht installiert.";
        ExclusionList list = new Exclusions(state.Install, profile.Id).Read();
        ItemCatalog catalog = ItemCatalog.Read(state.Install);
        return () =>
        {
            NotReady = "";
            Problem = list.State switch
            {
                ExclusionState.Paused => "Ausschlussliste beschädigt - Sammeln pausiert. Mit „Liste leeren“ beginnst du neu.",
                ExclusionState.FromBackup => "Die Liste war beschädigt oder fehlte. Es gilt die letzte gute Fassung.",
                ExclusionState.ReadOnly => "Die Liste stammt von einer neueren Version. Sie wird nur angezeigt.",
                _ => "",
            };
            CanChange = list.State is not (ExclusionState.Paused or ExclusionState.ReadOnly);
            CanReset = list.State == ExclusionState.Paused;
            Summary = CanReset ? "" : $"{list.Items.Count switch { 0 => "Nichts ist ausgeschlossen", 1 => "1 Gegenstand ausgeschlossen", _ => $"{list.Items.Count} Gegenstände ausgeschlossen" }} im Profil „{profile.Name}“.";
            Rows.Sync(list.Items.Select(i => (i.Id, Name: ItemRow.NameOf(catalog, i.Id, i.Memo))).OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase).ToList(),
                (row, item) => row.Id == item.Id && row.Name == item.Name,
                item => new ItemRow(item.Id, item.Name, new Command(() => Change(l => l.Remove(item.Id)))), (_, _) => { });
            Picker.Show(catalog, list.Items.Select(i => i.Id).ToHashSet());
        };
    }

    // The menu in the game changes the same files.
    internal override IEnumerable<string> WatchedFiles(TargetState state) => state.Active is Profile profile
        ? new[] { "loot_exclusions.json", "loot_exclusions.json.bak" }.Select(f => Path.Combine(state.Install.ConfigOf(profile.Id, "loot_mod"), f))
            .Append(Path.Combine(state.Install.DataOf("loot_mod"), "item_catalog.json"))
        : Array.Empty<string>();

    private Task Change(Action<Exclusions> change)
    {
        TargetState state = Shell.State!;
        return Shell.RunAsync("Wird gespeichert …", () =>
        {
            change(new Exclusions(state.Install, state.RequireProfile().Id));
            return null;
        });
    }

    private void AskReset() => Shell.Ask("Liste leeren?", "Danach sammelt Loot Magnet wieder alles, was eingeschaltet ist. Das gilt nur für dieses Profil.",
        "Liste leeren", () => Change(list => list.Reset()), isDangerous: true);
}
