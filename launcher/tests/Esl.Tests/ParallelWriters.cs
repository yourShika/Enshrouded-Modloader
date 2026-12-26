using System.Diagnostics;
using System.Globalization;
using Esl.Core;

namespace Esl.Tests;

/// <summary>Two processes change one file at the same time, like the mod and the launcher do.</summary>
public static class ParallelWriters
{
    internal const string WorkerArgument = "--write-exclusions";
    private const int ChangesEach = 500;

    [Test(6)]
    public static void ThousandChangesNoneLost()
    {
        TestInstall test = new TestInstall().WithLoader();
        List<Process> workers = new[] { "1", "2" }.Select(number =>
        {
            ProcessStartInfo start = new(Environment.ProcessPath!) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true };
            foreach (string argument in new[] { WorkerArgument, test.Folder, test.DataRoot, number })
                start.ArgumentList.Add(argument);
            return Process.Start(start)!;
        }).ToList();
        foreach (Process worker in workers)
        {
            Console.WriteLine("      " + worker.StandardOutput.ReadToEnd().Trim());
            worker.WaitForExit();
            Check.Equal(0, worker.ExitCode);
        }
        ExclusionList list = new Exclusions(test.Install, "standard").Read();
        Check.Equal(ExclusionState.Valid, list.State);
        HashSet<string> ids = list.Items.Select(i => i.Id).ToHashSet();
        Check.Equal(2 * ChangesEach, list.Items.Count);
        Check.That(new[] { 1, 2 }.All(w => Enumerable.Range(0, ChangesEach).All(i => ids.Contains(IdOf(w, i)))));
        Check.Equal(2L * ChangesEach, Documents.Require(test.PathOf("esl/config/standard/loot_mod/loot_exclusions.json"), "loot_exclusions").Number("revision"));
        Check.Equal("loot_exclusions.json,loot_exclusions.json.bak", string.Join(",", Core.Files.List(test.PathOf("esl/config/standard/loot_mod")).Where(f => !f.EndsWith(".lock", StringComparison.Ordinal))));
    }

    internal static int RunWorker(string[] args)
    {
        Exclusions exclusions = new(Installation.Open(args[1], args[2]), "standard");
        int number = int.Parse(args[3], CultureInfo.InvariantCulture), busy = 0;
        for (int i = 0; i < ChangesEach;)
        {
            try
            {
                exclusions.Add(new[] { new Exclusion(IdOf(number, i), $"Schreiber {number}") });
                ++i;
            }
            catch (EslException e) when (e.Code == ExitCode.OtherOperationRunning)
            {
                // Reported, not lost: the user would press the button again.
                ++busy;
            }
        }
        Console.WriteLine($"writer {number}: {ChangesEach} changes, {busy} times busy");
        return 0;
    }

    private static string IdOf(int worker, int number) => string.Create(CultureInfo.InvariantCulture, $"0x{worker * 0x10000 + number:X8}");
}
