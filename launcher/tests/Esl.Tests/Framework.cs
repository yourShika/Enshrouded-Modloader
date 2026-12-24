using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using Esl.Core;

namespace Esl.Tests;

/// <summary>Marks a test. Criterion: number in contracts section 16, package launcher.</summary>
[AttributeUsage(AttributeTargets.Method)]
internal sealed class TestAttribute : Attribute
{
    public TestAttribute(int criterion) => Criterion = criterion;

    public int Criterion { get; }
}

/// <summary>The input for a test is not on this PC (for example the user's own files).</summary>
internal sealed class SkipException : Exception
{
    public SkipException(string reason) : base(reason) { }
}

internal static class Check
{
    public static void That(bool condition, string? message = null, [CallerArgumentExpression(nameof(condition))] string expression = "")
    {
        if (!condition)
            throw new InvalidOperationException(message ?? expression);
    }

    public static void Equal<T>(T expected, T actual, [CallerArgumentExpression(nameof(actual))] string expression = "")
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"{expression}: expected <{expected}>, got <{actual}>");
    }

    public static EslException Fails(ExitCode code, Action action, [CallerArgumentExpression(nameof(action))] string expression = "")
    {
        try
        {
            action();
        }
        catch (EslException e)
        {
            Equal(code, e.Code, expression + ": " + e.Message);
            That(e.Message.Length > 0, "message is empty");
            return e;
        }
        throw new InvalidOperationException($"{expression}: expected {code}, but nothing was thrown");
    }
}

internal static class Program
{
    /// <summary>Arguments: parts of test names, or "criterion=4".</summary>
    private static int Main(string[] args)
    {
        if (ConsoleSignal.RunAsHelper(args) is int code)
            return code;
        if (args.Length > 0 && args[0] == ParallelWriters.WorkerArgument)
            return ParallelWriters.RunWorker(args);

        int passed = 0, skipped = 0, failed = 0;
        foreach (MethodInfo test in typeof(Program).Assembly.GetTypes().SelectMany(t => t.GetMethods(BindingFlags.Static | BindingFlags.Public))
            .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
            .OrderBy(m => m.GetCustomAttribute<TestAttribute>()!.Criterion).ThenBy(m => m.DeclaringType!.Name).ThenBy(m => m.MetadataToken))
        {
            int criterion = test.GetCustomAttribute<TestAttribute>()!.Criterion;
            string name = $"[{criterion}] {test.DeclaringType!.Name}.{test.Name}";
            if (args.Length > 0 && !args.Any(a => a == $"criterion={criterion}" || name.Contains(a, StringComparison.OrdinalIgnoreCase)))
                continue;
            Stopwatch watch = Stopwatch.StartNew();
            try
            {
                test.CreateDelegate<Action>()();
                ++passed;
                Console.WriteLine($"ok    {name} ({watch.ElapsedMilliseconds} ms)");
            }
            catch (SkipException e)
            {
                ++skipped;
                Console.WriteLine($"SKIP  {name}: {e.Message}");
            }
            catch (Exception e)
            {
                ++failed;
                Console.WriteLine($"FAIL  {name}: {e}");
            }
        }
        TestFolder.DeleteAll();
        Console.WriteLine($"{passed} passed, {failed} failed, {skipped} skipped");
        return failed == 0 && passed > 0 ? 0 : 1;
    }
}

/// <summary>Temporary folders, deleted at the end of the run.</summary>
internal static class TestFolder
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), $"esl-tests-{Environment.ProcessId}");
    private static int count;

    public static string New(string name)
    {
        string path = Path.Combine(Root, $"{++count:000}-{name}");
        Directory.CreateDirectory(path);
        return Core.Files.FinalPath(path);
    }

    public static void DeleteAll()
    {
        if (Directory.Exists(Root))
            Directory.Delete(Root, recursive: true);
    }

    /// <summary>Every file below a folder with its hash; the order is fixed.</summary>
    public static string Snapshot(string folder, Func<string, bool>? include = null) => string.Join("\n", Core.Files.List(folder)
        .Where(f => include == null || include(f)).Select(f => $"{f} {Core.Files.Sha256(Core.Files.Join(folder, f))}"));
}

/// <summary>Folders of the repository and of the user's saved original files.</summary>
internal static class Sources
{
    public static readonly string Repository = FindRepository();
    public static readonly string Contracts = Path.Combine(Repository, "tests", "fixtures", "contracts");

    /// <summary>ESL_BASELINE: copy of the user's game folder without the game data. Only read.</summary>
    public static string Baseline(string relative)
    {
        string? root = Environment.GetEnvironmentVariable("ESL_BASELINE");
        string path = Path.Combine(root ?? "", relative);
        if (string.IsNullOrEmpty(root) || !Core.Files.Exists(path))
            throw new SkipException("ESL_BASELINE does not have " + relative);
        return path;
    }

    private static string FindRepository()
    {
        for (string? folder = AppContext.BaseDirectory; folder != null; folder = Path.GetDirectoryName(folder))
        {
            if (Directory.Exists(Path.Combine(folder, "launcher", "Esl.Core")))
                return folder;
        }
        throw new InvalidOperationException("repository not found");
    }
}
