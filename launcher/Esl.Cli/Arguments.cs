using System.Globalization;
using Esl.Core;

namespace Esl.Cli;

/// <summary>Command line: words and "--name value" options. Every option must be used by the command.</summary>
internal sealed class Arguments
{
    private static readonly HashSet<string> Flags = new()
    {
        "--json", "--dry-run", "--allow-foreign-edit", "--confirmed-by-player", "--no-mods", "--confirm", "--all-with-name", "--help",
        "--show-passwords", "--password-stdin", "--new-password", "--forget", "--older",
    };

    private readonly Queue<string> words = new();
    private readonly Dictionary<string, string> options = new();

    public Arguments(IEnumerable<string> args)
    {
        using IEnumerator<string> next = args.GetEnumerator();
        while (next.MoveNext())
        {
            string word = next.Current;
            if (!word.StartsWith("--", StringComparison.Ordinal))
                words.Enqueue(word);
            else if (Flags.Contains(word))
                options[word] = "";
            else if (next.MoveNext())
                options[word] = next.Current;
            else
                throw new EslException(ExitCode.Usage, $"Nach „{word}“ fehlt eine Angabe.");
        }
    }

    public string Word(string what) => words.TryDequeue(out string? word) ? word
        : throw new EslException(ExitCode.Usage, $"Es fehlt: {what}. „esl --help“ zeigt alle Befehle.");

    /// <summary>True if this is the next word. It is not taken.</summary>
    public bool IsNext(string word) => words.TryPeek(out string? next) && next == word;

    public string? OptionalWord() => words.TryDequeue(out string? word) ? word : null;

    public bool Flag(string name) => options.Remove(name);

    public string? Option(string name) => options.Remove(name, out string? value) ? value : null;

    public string[]? List(string name) => Option(name)?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public double? Number(string name) => Option(name) is string text ? ParseNumber(text) : null;

    public bool? OnOff(string name) => Option(name) switch
    {
        null => null,
        "on" or "an" => true,
        "off" or "aus" => false,
        _ => throw new EslException(ExitCode.Usage, $"„{name}“ erwartet on oder off."),
    };

    public static double ParseNumber(string text) =>
        double.TryParse(text.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out double number) ? number
            : throw new EslException(ExitCode.Usage, $"„{text}“ ist keine Zahl.");

    /// <summary>Called when a command has taken what it knows, before it changes anything.</summary>
    public void End()
    {
        string? rest = words.Concat(options.Keys).FirstOrDefault();
        if (rest != null)
            throw new EslException(ExitCode.Usage, $"„{rest}“ gehört nicht zu diesem Befehl. „esl --help“ zeigt alle Befehle.");
    }
}
