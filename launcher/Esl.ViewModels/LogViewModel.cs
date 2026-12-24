using System.Text;
using Esl.Core;

namespace Esl.ViewModels;

/// <summary>The log files of the loader, newest first. Text in them is only shown.</summary>
public sealed class LogViewModel : PageViewModel
{
    private const int MaxBytes = 1024 * 1024;
    private const int MaxLines = 2000;

    private IReadOnlyList<Choice> files = Array.Empty<Choice>();
    private string selectedFile = "";
    private string filter = "";
    private bool onlyProblems;
    private string[] lines = Array.Empty<string>();
    private string text = "";
    private string summary = "";

    internal LogViewModel(ShellViewModel shell) : base(shell, "Protokoll")
    {
        ProblemsCommand = new Command(() =>
        {
            OnlyProblems = !OnlyProblems;
            Apply();
        });
        FolderCommand = new Command(() => Shell.Desktop.ShowFolder(Shell.State!.Install.LogsDirectory));
    }

    public IReadOnlyList<Choice> Files { get => files; private set => Set(ref files, value); }

    public Choice? SelectedFile
    {
        get => Files.FirstOrDefault(f => f.Id == selectedFile);
        set
        {
            if (value == null || value.Id == selectedFile)
                return;
            selectedFile = value.Id;
            _ = Shell.RefreshAsync();
        }
    }

    /// <summary>Only lines that contain this text.</summary>
    public string Filter
    {
        get => filter;
        set
        {
            if (Set(ref filter, value ?? ""))
                Apply();
        }
    }

    public bool OnlyProblems { get => onlyProblems; private set => Set(ref onlyProblems, value); }

    public string Text { get => text; private set => Set(ref text, value); }

    public string Summary { get => summary; private set => Set(ref summary, value); }

    public Command ProblemsCommand { get; }
    public Command FolderCommand { get; }

    internal override Action Read(TargetState state)
    {
        string folder = state.Install.LogsDirectory;
        List<Choice> found = !Directory.Exists(folder) ? new List<Choice>() : new DirectoryInfo(folder).EnumerateFiles("esl-*.log*")
            .OrderByDescending(f => f.LastWriteTimeUtc).ThenBy(f => f.Name, StringComparer.Ordinal)
            .Select((f, i) => new Choice(f.Name, $"{(i == 0 ? "Letzter Start" : Texts.Time(f.LastWriteTimeUtc.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")))} ({f.Name})")).ToList();
        string shown = found.Any(f => f.Id == selectedFile) ? selectedFile : found.FirstOrDefault()?.Id ?? "";
        string[] content = shown.Length > 0 ? ReadEnd(Path.Combine(folder, shown)) : Array.Empty<string>();
        return () =>
        {
            NotReady = found.Count == 0 ? "Noch kein Protokoll. Der Modloader schreibt es beim ersten Start mit Mods." : "";
            if (!Files.SequenceEqual(found))
                Files = found;
            selectedFile = shown;
            Raise(nameof(SelectedFile));
            lines = content;
            Apply();
        };
    }

    internal override IEnumerable<string> WatchedFiles(TargetState state) => selectedFile.Length > 0
        ? new[] { Path.Combine(state.Install.LogsDirectory, selectedFile) } : new[] { state.Install.LogsDirectory };

    private static string[] ReadEnd(string path)
    {
        using FileStream stream = Core.Files.OpenShared(path);
        stream.Seek(Math.Max(0, stream.Length - MaxBytes), SeekOrigin.Begin);
        using StreamReader reader = new(stream, Encoding.UTF8);
        return reader.ReadToEnd().TrimEnd().Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
    }

    private void Apply()
    {
        List<string> fitting = lines.Where(l => (!OnlyProblems || IsProblem(l)) && l.Contains(Filter.Trim(), StringComparison.OrdinalIgnoreCase)).ToList();
        Text = string.Join("\n", fitting.TakeLast(MaxLines));
        Summary = fitting.Count > MaxLines ? $"{fitting.Count} Zeilen, die letzten {MaxLines} sind zu sehen." : fitting.Count == 1 ? "1 Zeile." : $"{fitting.Count} Zeilen.";
    }

    // "2026-12-24T10:41:21.123Z WARN  [loot_mod] text"
    private static bool IsProblem(string line) => line.Split(' ', 3) is [_, "WARN" or "ERROR", ..];
}
