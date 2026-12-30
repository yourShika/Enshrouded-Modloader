using System.IO.Compression;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>What will be installed, in plain words, before anything is changed. The loader comes first.</summary>
public sealed class InstallViewModel : DialogViewModel
{
    private const string Expected = "Gebraucht wird die Zip-Datei der Mod so, wie du sie heruntergeladen hast, zum Beispiel „Enshrouded-Loot-Magnet-v2.1.0-esl.zip“.";
    private const int ShownNames = 3;

    private readonly Side shown;

    internal InstallViewModel(ShellViewModel shell, IReadOnlyList<InstallRow> rows, Side shown) : base(shell, TitleFor(rows))
    {
        this.shown = shown;
        Rows = rows;
        Side? target = TargetOf(rows, shown);
        SideNote = target == null || target == shown ? ""
            : target == Side.Server ? "Das gehört zum Server. ESL Loader wechselt danach dorthin." : "Das gehört zum Spiel. ESL Loader wechselt danach dorthin.";
        Advice = rows.Any(r => r.Reason.Length > 0) ? Expected : "";
    }

    public IReadOnlyList<InstallRow> Rows { get; }

    /// <summary>Said if the packages belong to the side that is not shown; empty if not.</summary>
    public string SideNote { get; }
    /// <summary>What kind of file works, if one of these is none.</summary>
    public string Advice { get; }

    public override string AcceptText => Rows.All(r => r.HasProblem) ? "" : Rows.Any(r => r.IsOlder) ? "Trotzdem installieren" : "Installieren";

    protected override Task AcceptAsync()
    {
        List<InstallRow> wanted = Rows.Where(r => !r.HasProblem).ToList();
        return RunAsync("Wird installiert …", () =>
        {
            List<(string Text, bool IsGood)> done = new();
            foreach (InstallRow row in wanted)
            {
                try
                {
                    done.Add(Install(row));
                }
                catch (PackageChangedException)
                {
                    // Nothing that the user has not seen: the new content is shown first.
                    List<InstallRow> next = Look(wanted.Select(r => r.Zip).ToList(), shown, wanted.GroupBy(r => r.Side).ToDictionary(g => g.Key, g => g.First().Install), Shell.FindLoader);
                    return () => Shell.Open(new InstallViewModel(Shell, next, shown) { Problem = "Eine Datei wurde inzwischen geändert. Hier steht der neue Inhalt." }, replaced: this);
                }
                catch (Exception e) when (done.Count > 0)
                {
                    return () => Problem = $"{string.Join(" ", done.Select(d => d.Text))} {row.Name} nicht: {ShellViewModel.Failure(e)}";
                }
            }
            return () =>
            {
                Close();
                _ = Finish(done, wanted);
            };
        });
    }

    private async Task Finish(List<(string Text, bool IsGood)> done, List<InstallRow> rows)
    {
        await Shell.GoTo(Shell.Mods, TargetOf(rows, shown));
        Shell.Show(string.Join(" ", done.Select(d => d.Text)), done.All(d => d.IsGood) ? Tone.Good : Tone.Attention);
    }

    /// <summary>Reads the packages. For a mod on a side without the loader the one of this program is put in front.</summary>
    internal static List<InstallRow> Look(IReadOnlyList<string> zips, Side shown, IReadOnlyDictionary<Side, Installation?> installs, Func<Side, string?> findLoader)
    {
        List<InstallRow> rows = zips.Select(z => LookAt(z, shown, installs)).ToList();
        foreach (InstallRow row in rows.Where((r, i) => r.Owner.Length > 0 && rows.Take(i).Any(o => o.Owner == r.Owner && o.Side == r.Side)))
            row.Refuse("Diese Mod ist schon in der Liste.");
        foreach (Side side in rows.Where(r => r is { HasProblem: false, IsLoader: false }).Select(r => r.Side).Distinct().ToList())
        {
            if (!rows.Any(r => r is { HasProblem: false, IsLoader: true } && r.Side == side) && !IsLoaderReady(installs[side]!) && findLoader(side) is string own)
                rows.Add(LookAt(own, side, installs));
            if (rows.Any(r => r is { HasProblem: false, IsLoader: true } && r.Side == side))
                rows.ForEach(r => r.ForgetLoaderWarning(side));
        }
        return rows.OrderBy(r => r.HasProblem).ThenByDescending(r => r.IsLoader).ToList();
    }

    private static InstallRow LookAt(string zip, Side shown, IReadOnlyDictionary<Side, Installation?> installs)
    {
        try
        {
            Side side;
            string description;
            using (Package package = Package.Open(zip))
            {
                side = SideOf(package, zip, shown);
                description = package.Manifest?.Description ?? $"Lädt deine Mods beim Start. {side.Subject()} selbst bleibt unverändert.";
            }
            return installs.GetValueOrDefault(side) is Installation install
                ? new InstallRow(zip, side, install, Installer.PreviewInstall(install, zip), description)
                : new InstallRow(zip, side == Side.Server ? "Das gehört zum Server, aber dessen Ordner ist nicht bekannt. Wähle ihn unter „Server“ und versuche es noch einmal."
                    : "Das gehört zum Spiel, aber dessen Ordner ist nicht bekannt. Wähle ihn unter „Spiel“ und versuche es noch einmal.", "");
        }
        // A good package that does not fit here, or one for another loader: the sentence says it all.
        catch (EslException e) when (e is OtherLoaderPackageException || e.Code != ExitCode.InvalidPackage)
        {
            return new InstallRow(zip, e.Message, "");
        }
        catch (Exception e) when (e is EslException or IOException or UnauthorizedAccessException)
        {
            return new InstallRow(zip, $"Damit kann ESL Loader nichts anfangen. {NamesIn(zip)}".TrimEnd(), "Grund: " + ShellViewModel.Failure(e).Replace("Paket abgelehnt: ", "", StringComparison.Ordinal));
        }
    }

    // The packages of the loader before 0.11.0 differ only in their instructions, so the name of the file says for which side it is meant.
    // A browser may have put " (1)" behind it.
    private static Side SideOf(Package package, string zip, Side shown)
    {
        if (package.Manifest is Manifest manifest)
            return manifest.Sides.Contains(shown) ? shown : manifest.Sides.First();
        if (Installer.LoaderSideOf(package) is Side side)
            return side;
        string name = Path.GetFileNameWithoutExtension(zip);
        return name.Contains("-server", StringComparison.OrdinalIgnoreCase) ? Side.Server : name.Contains("-client", StringComparison.OrdinalIgnoreCase) ? Side.Client : shown;
    }

    /// <summary>What lies in a file that is no package, so that the user recognises it.</summary>
    private static string NamesIn(string zip)
    {
        try
        {
            using ZipArchive archive = ZipFile.OpenRead(zip);
            List<string> names = archive.Entries.Select(e => e.FullName.Split('/', '\\')[0]).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return names.Count == 0 ? "" : $"In der Datei liegt: {string.Join(", ", names.Take(ShownNames))}{(names.Count > ShownNames ? " und mehr" : "")}.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return "";
        }
    }

    private static bool IsLoaderReady(Installation install) => Proxy.StateOf(install) is ProxyState.Ours or ProxyState.Off && !install.IsCoreMissing;

    /// <summary>Installs one package. Returns the sentence about it. The core also switches on what is new.</summary>
    private static (string Text, bool IsGood) Install(InstallRow row)
    {
        Installation install = row.Install!;
        OperationReport report = Installer.Install(install, row.Zip, row.Sha256, allowOlder: row.IsOlder);
        if (row.IsLoader)
            return ($"{row.Name} {report.NewVersion} ist eingerichtet.", true);
        string imports = string.Concat(report.Imports.Where(i => i.Result is "copied" or "unreadable").Select(i => " " + i.Text));
        // A mod that was on before stays on, also if it is locked or in conflict.
        if (StatusReader.Read(install).Mods.FirstOrDefault(m => m.Id == report.Mod)?.Kind is ModStatusKind.Conflict or ModStatusKind.Error or ModStatusKind.Paused)
            return ($"{row.Name} {report.NewVersion} ist installiert, startet so aber noch nicht. Warum, steht auf dieser Seite.{imports}", false);
        if (Profiles.Active(install)?.IsEnabled(report.Mod) == true)
            return ($"{row.Name} {report.NewVersion} ist installiert und eingeschaltet.{imports}", true);
        // The other warnings stood in the dialog already.
        string? reason = report.Warnings.FirstOrDefault(w => w.Contains("nicht eingeschaltet", StringComparison.Ordinal));
        return reason == null ? ($"{row.Name} {report.NewVersion} ist installiert, aber ausgeschaltet.{imports}", true) : ($"{row.Name} {report.NewVersion} ist installiert.{imports} {reason}", false);
    }

    private static string TitleFor(IReadOnlyList<InstallRow> rows)
    {
        List<InstallRow> good = rows.Where(r => !r.HasProblem).ToList();
        return good.Count switch
        {
            0 => "Das lässt sich nicht installieren",
            1 when good[0].IsOlder => $"{good[0].Name}: ältere Version installieren?",
            1 => $"{good[0].Name} installieren?",
            _ => $"{good.Count} Pakete installieren?",
        };
    }

    /// <summary>The side to show afterwards: the present one if something belongs there.</summary>
    private static Side? TargetOf(IReadOnlyList<InstallRow> rows, Side shown)
    {
        List<Side> sides = rows.Where(r => !r.HasProblem).Select(r => r.Side).Distinct().ToList();
        return sides.Count == 0 ? null : sides.Contains(shown) ? shown : sides[0];
    }
}

/// <summary>One file in the dialog: either what it will do or why it does not work.</summary>
public sealed class InstallRow
{
    internal InstallRow(string zip, Side side, Installation install, OperationReport report, string description)
    {
        Zip = zip;
        Side = side;
        Install = install;
        Owner = report.Mod;
        Sha256 = report.PackageSha256;
        Name = IsLoader ? Proxy.DisplayName : report.Name;
        Version = report.NewVersion;
        IsOlder = report.IsOlder;
        Description = description;
        Effect = $"{EffectOf(report)} {(side == Side.Server ? "Für den Server." : "Für das Spiel.")}";
        Warnings = report.Warnings.ToList();
        Changes = report.Changes;
        Notes = report.Notes;
    }

    internal InstallRow(string zip, string problem, string reason)
    {
        Zip = zip;
        Name = Path.GetFileName(zip);
        Problem = problem;
        Reason = reason;
    }

    internal string Zip { get; }
    internal Side Side { get; }
    internal Installation? Install { get; }
    internal string Owner { get; } = "";
    internal string Sha256 { get; } = "";
    internal bool IsOlder { get; }
    internal bool IsLoader => Owner == Installation.LoaderOwner;

    public string Name { get; }
    public string Version { get; } = "";
    public string Description { get; } = "";
    /// <summary>What happens and where.</summary>
    public string Effect { get; } = "";
    public IReadOnlyList<string> Warnings { get; private set; } = Array.Empty<string>();
    /// <summary>For those who want to know it exactly.</summary>
    public IReadOnlyList<PlannedChange> Changes { get; } = Array.Empty<PlannedChange>();
    public IReadOnlyList<string> Notes { get; } = Array.Empty<string>();
    public bool HasDetails => !HasProblem;

    public string Problem { get; private set; } = "";
    /// <summary>The exact reason, for those who make packages.</summary>
    public string Reason { get; } = "";
    public bool HasProblem => Problem.Length > 0;

    /// <summary>What a screen reader reads out for the row.</summary>
    public override string ToString() => Name;

    internal void Refuse(string problem) => Problem = problem;

    /// <summary>The preview does not know that the loader is installed in the same go.</summary>
    internal void ForgetLoaderWarning(Side side)
    {
        if (Side == side)
            Warnings = Warnings.Where(w => w != Installer.LoaderIsMissing).ToList();
    }

    private static string EffectOf(OperationReport report)
    {
        if (report.OldVersion.Length == 0)
            return "Wird neu installiert.";
        if (report.OldVersion == report.NewVersion)
            return report.Changes.All(c => c.Action is "unverändert" or "bleibt") ? "Ist schon installiert, alle Dateien stimmen." : $"Wird erneuert, installiert ist {report.OldVersion}.";
        return report.IsOlder ? "Geht auf eine ältere Version zurück." : $"Aktualisiert die Version {report.OldVersion}.";
    }
}
