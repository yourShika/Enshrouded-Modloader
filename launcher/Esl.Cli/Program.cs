using Esl.Cli;
using Esl.Core;

if (ConsoleSignal.RunAsHelper(args) is int helperCode)
    return helperCode;
if (args is ["--version"])
{
    Console.WriteLine($"ESL Loader {typeof(Output).Assembly.GetName().Version!.ToString(3)}");
    return 0;
}

Output output = new();
string? error = null;
// "--json" also has to work for a command line that is wrong in another place.
bool json = args.Contains("--json");
try
{
    Arguments arguments = new(args);
    arguments.Flag("--json");
    new Commands(arguments, output).Run();
}
catch (EslException e)
{
    output.Code = e.Code;
    error = e.Message;
}
catch (Exception e) when (e is IOException or UnauthorizedAccessException)
{
    output.Code = ExitCode.InternalError;
    error = $"Dateizugriff fehlgeschlagen: {FileErrors.TextOf(e)}";
}
catch (Exception e)
{
    output.Code = ExitCode.InternalError;
    error = $"Interner Fehler: {e.GetType().Name}: {e.Message}";
}
output.Print(json, error);
return (int)output.Code;
