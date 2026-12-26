using Esl.Core;

namespace Esl.ViewModels;

/// <summary>What is said over the whole window while files are dragged over it.</summary>
public sealed record DropHint(string Title, string Text, bool IsPossible);

/// <summary>Installing by dialog or by drag and drop, and removing.</summary>
public sealed partial class ShellViewModel
{
    internal const string WrongFiles = "ESL Loader braucht die Zip-Datei der Mod, nicht den entpackten Ordner.";

    private DropHint? drop;

    /// <summary>Asks for zip files and shows what they would do.</summary>
    public Command AddModCommand { get; }

    /// <summary>Installs the loader itself on the present side: the one that came with this program, else a file that the user chooses.</summary>
    public Command SetUpCommand { get; }

    /// <summary>The package of the loader for a side that lies next to this program; null if there is none.</summary>
    internal Func<Side, string?> FindLoader { get; set; } = BundledLoader.Find;

    public DropHint? Drop
    {
        get => drop;
        private set
        {
            Set(ref drop, value);
            Raise(nameof(HasDrop));
        }
    }

    public bool HasDrop => Drop != null;

    /// <summary>
    /// Files are over the window; an empty list stands for something that is no file at all. Returns false if
    /// they cannot be dropped here.
    /// </summary>
    public bool DragEnter(IReadOnlyList<string> files)
    {
        if (!IsFree || IsLoading)
            return false;
        bool isPossible = files.Count > 0 && files.All(IsZip);
        Drop = isPossible ? new DropHint("Loslassen zum Installieren", files.Count == 1 ? Path.GetFileName(files[0]) : $"{files.Count} Zip-Dateien", true)
            : new DropHint("Das ist kein Mod-Paket", WrongFiles, false);
        return isPossible;
    }

    public void DragLeave() => Drop = null;

    /// <summary>Files were dropped: the dialog says what they are. Nothing is installed before the user agrees.</summary>
    public Task DropAsync(IReadOnlyList<string> files)
    {
        Drop = null;
        return IsFree && files.Count > 0 && files.All(IsZip) ? ShowInstall(files) : Task.CompletedTask;
    }

    /// <summary>Looks into the packages and opens the dialog about them.</summary>
    internal Task ShowInstall(IReadOnlyList<string> zips)
    {
        Side shown = side;
        Dictionary<Side, Installation?> installs = targets.ToDictionary(t => t.Key, t => t.Value.Install);
        return RunAsync("Die Datei wird geprüft …", () =>
        {
            List<InstallRow> rows = InstallViewModel.Look(zips, shown, installs, FindLoader);
            return () => Open(new InstallViewModel(this, rows, shown));
        });
    }

    /// <summary>Asks and then removes a mod or the loader ("loader").</summary>
    internal async Task AskRemove(string owner)
    {
        if (state == null)
            return;
        Installation install = state.Install;
        string name = state.NameOf(owner);
        OperationReport? preview = null;
        await RunAsync("Der Ordner wird geprüft …", () =>
        {
            preview = Installer.PreviewUninstall(install, owner);
            return null;
        });
        if (preview == null)
            return;
        string effect = owner == Installation.LoaderOwner ? "Danach startet keine deiner Mods mehr. Mods und Einstellungen bleiben im Ordner liegen."
            : "Die Dateien der Mod werden entfernt. Deine Einstellungen bleiben erhalten.";
        Ask($"{name} entfernen?", string.Join("\n\n", preview.Warnings.Prepend(effect)), "Entfernen", () => RunAsync("Wird entfernt …", () =>
        {
            Installer.Uninstall(install, owner);
            return () => Show($"{name} ist entfernt. Unter „Hilfe“ kannst du das zurücknehmen.", Tone.Good);
        }), isDangerous: true);
    }

    private static bool IsZip(string path) => Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase) && !Directory.Exists(path);

    private async Task AddMod()
    {
        if (Desktop.AskPackages() is { Count: > 0 } zips)
            await ShowInstall(zips);
    }

    private Task SetUp() => Current.Install != null && FindLoader(side) is string own ? ShowInstall(new[] { own }) : AddMod();
}
