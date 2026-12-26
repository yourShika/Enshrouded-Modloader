using Esl.Core;

namespace Esl.ViewModels;

/// <summary>Checks the installed files and writes the report without personal data.</summary>
public sealed class DiagnosisViewModel : PageViewModel
{
    private IReadOnlyList<string> reportFiles = Array.Empty<string>();
    private string reportPath = "";
    private IReadOnlyList<string> findings = Array.Empty<string>();
    private string verifyText = "";
    private string shownFor = "";

    internal DiagnosisViewModel(ShellViewModel shell) : base(shell, "Bericht")
    {
        ExportCommand = new Command(Export);
        ShowReportCommand = new Command(() => Shell.Desktop.ShowFolder(Path.GetDirectoryName(ReportPath)!));
        VerifyCommand = new Command(Verify);
    }

    /// <summary>What is in the report that was just written.</summary>
    public IReadOnlyList<string> ReportFiles { get => reportFiles; private set => Set(ref reportFiles, value); }

    public string ReportPath
    {
        get => reportPath;
        private set
        {
            Set(ref reportPath, value);
            Raise(nameof(HasReport));
        }
    }

    public bool HasReport => ReportPath.Length > 0;

    public IReadOnlyList<string> Findings { get => findings; private set => Set(ref findings, value); }

    public string VerifyText { get => verifyText; private set => Set(ref verifyText, value); }

    public Command ExportCommand { get; }
    public Command ShowReportCommand { get; }
    public Command VerifyCommand { get; }

    internal override Action Read(TargetState state) => () =>
    {
        NotReady = "";
        // Results belong to one installation.
        if (shownFor == state.Install.Root)
            return;
        shownFor = state.Install.Root;
        ReportFiles = Array.Empty<string>();
        ReportPath = "";
        Findings = Array.Empty<string>();
        VerifyText = "";
    };

    private async Task Export()
    {
        Installation install = Shell.State!.Install;
        if (Shell.Desktop.AskReportFile("enshrouded-diagnose.zip") is not string target)
            return;
        await Shell.RunAsync("Der Bericht wird geschrieben …", () =>
        {
            List<string> files = Diagnosis.Export(install, target, Shell.SteamPath);
            return () =>
            {
                ReportFiles = files;
                ReportPath = target;
                Shell.Show("Der Bericht ist fertig. Namen, Adressen, Kennungen und Passwörter wurden ersetzt.", Tone.Good);
            };
        });
    }

    private Task Verify()
    {
        Installation install = Shell.State!.Install;
        return Shell.RunAsync("Dateien werden geprüft …", () =>
        {
            List<VerifyFinding> found = Verifier.Run(install);
            return () =>
            {
                Findings = found.Select(f => $"{f.Path}: {f.Problem}").ToList();
                VerifyText = found.Count == 0 ? "Alle installierten Dateien sind unverändert." : "Diese Dateien sind nicht in Ordnung. Installiere das Paket noch einmal.";
            };
        });
    }
}
