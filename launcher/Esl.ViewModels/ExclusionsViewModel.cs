using System.Collections.ObjectModel;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>What Loot Magnet never collects by itself, per profile. Holding E still works for everything.</summary>
public sealed class ExclusionsViewModel : PageViewModel
{
    private IReadOnlyList<Notice> notices = Array.Empty<Notice>();
    private string profileText = "";
    private bool canChange;

    internal ExclusionsViewModel(ShellViewModel shell) : base(shell, "Nie einsammeln") =>
        Picker = new ItemPickerViewModel(items => Change(list => list.Add(items)));

    public ItemPickerViewModel Picker { get; }

    public ObservableCollection<ItemRow> Rows { get; } = new();

    /// <summary>Readable, but there is nothing on it.</summary>
    public bool IsEmpty => CanChange && Rows.Count == 0;

    public string ProfileText { get => profileText; private set => Set(ref profileText, value); }

    /// <summary>What is wrong with the file.</summary>
    public IReadOnlyList<Notice> Notices { get => notices; private set => Set(ref notices, value); }

    /// <summary>False for a damaged list and for one of a newer version.</summary>
    public bool CanChange { get => canChange; private set => Set(ref canChange, value); }

    internal override Action Read(TargetState state)
    {
        if (state.Active is not Profile profile || state.Mods.All(m => m.Id != "loot_mod"))
            return () => NotReady = "Diese Liste gehört zu Loot Magnet. Die Mod ist hier nicht installiert.";
        ExclusionList list = new Exclusions(state.Install, profile.Id).Read();
        ItemCatalog catalog = ItemCatalog.Read(state.Install);
        List<Notice> found = list.State switch
        {
            ExclusionState.Paused => new() { new Notice("Die Liste ist beschädigt. Damit Loot Magnet nichts Falsches nimmt, sammelt er gerade gar nichts ein.", Tone.Problem, "Neu anfangen …", new Command(AskReset)) },
            ExclusionState.FromBackup => new() { new Notice("Die Liste war beschädigt oder fehlte. Du siehst die letzte gute Fassung. Sie gilt.", Tone.Attention) },
            ExclusionState.ReadOnly => new() { new Notice("Die Liste stammt von einer neueren Version von Loot Magnet. Hier kannst du sie nur ansehen.", Tone.Attention) },
            _ => new(),
        };
        return () =>
        {
            NotReady = "";
            if (!Notices.Select(n => n.Text).SequenceEqual(found.Select(n => n.Text)))
                Notices = found;
            CanChange = list.State is not (ExclusionState.Paused or ExclusionState.ReadOnly);
            ProfileText = SettingsViewModel.ProfileHint(state, "Listen");
            ItemRow.Sync(Rows, list.Items.Select(i => (i.Id, i.Memo)), catalog, ids => Change(l =>
            {
                foreach (string id in ids)
                    l.Remove(id);
            }));
            Raise(nameof(IsEmpty));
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

    private void AskReset() => Shell.Ask("Mit einer leeren Liste neu anfangen?", "Danach sammelt Loot Magnet wieder alles ein, was du eingeschaltet hast. Die beschädigte Datei bleibt als Kopie liegen.",
        "Neu anfangen", () => Change(list => list.Reset()), isDangerous: true);
}
