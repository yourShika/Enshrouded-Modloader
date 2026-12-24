using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Cli;

/// <summary>Collects lines for people and data for programs; only one of the two is printed.</summary>
internal sealed class Output
{
    private static readonly JsonSerializerOptions Format = new() { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private readonly List<string> lines = new();

    /// <summary>Machine-readable result ("data" in the JSON output).</summary>
    public JsonObject Data { get; } = new();

    /// <summary>For success with a remark, for example "restart needed".</summary>
    public ExitCode Code { get; set; } = ExitCode.Ok;

    public void Line(string text) => lines.Add(text);

    public void Lines(IEnumerable<string> texts) => lines.AddRange(texts);

    public void Print(bool json, string? error)
    {
        // Pipes and files get UTF-8, a console window keeps its own code page.
        if (Console.IsOutputRedirected)
            Console.SetOut(new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false)) { AutoFlush = true });
        if (Console.IsErrorRedirected)
            Console.SetError(new StreamWriter(Console.OpenStandardError(), new UTF8Encoding(false)) { AutoFlush = true });
        if (json)
        {
            JsonObject root = new()
            {
                ["exitCode"] = (int)Code,
                ["messages"] = new JsonArray(lines.Select(l => (JsonNode?)JsonValue.Create(l)).ToArray()),
                ["data"] = Data,
            };
            if (error != null)
                root["error"] = error;
            Console.Out.WriteLine(root.ToJsonString(Format));
            return;
        }
        foreach (string line in lines)
            Console.Out.WriteLine(line);
        if (error != null)
            Console.Error.WriteLine(error);
    }
}
