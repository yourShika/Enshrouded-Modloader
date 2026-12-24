using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Esl.Core;

namespace Esl.Tests;

/// <summary>Start and stop with a dummy server (tests/FakeServer) that counts the events it gets.</summary>
public static class ServerTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);

    private static void WaitFor(ServerControl server, ServerPhase phase)
    {
        Stopwatch watch = Stopwatch.StartNew();
        while (server.Phase() != phase)
        {
            Check.That(watch.Elapsed < Limit, $"phase is {server.Phase()}, expected {phase}");
            Thread.Sleep(50);
        }
    }

    internal static void KillLeftOver(TestInstall test)
    {
        foreach (ProcessIdentity process in Processes.FindByPath(test.Install.ExePath))
        {
            using Process left = Process.GetProcessById(process.Pid);
            left.Kill();
            left.WaitForExit();
        }
    }

    [Test(7)]
    public static void DoubleClickSendsOneEvent()
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(300, 1500);
        ServerControl server = new(test.Install);
        try
        {
            server.Start();
            Check.Fails(ExitCode.GameRunning, () => server.Start());
            WaitFor(server, ServerPhase.Running);
            Task[] clicks = Enumerable.Range(0, 2).Select(_ => Task.Run(() => new ServerControl(test.Install).Stop(Limit))).ToArray();
            // And a third one from another program.
            Check.Equal(0, Output.Esl(test, "stop", "--timeout", "20").Code);
            Task.WaitAll(clicks);
            Check.Equal("1", test.Read("events.txt"));
            Check.Equal("saved", test.Read("saved.txt"));
            Check.Equal(ServerPhase.Stopped, server.Phase());
            server.Stop(Limit);
            Check.Equal("1", test.Read("events.txt"));
        }
        finally
        {
            KillLeftOver(test);
        }
    }

    /// <summary>The program with the window sends the signal, too, and shows no window for it.</summary>
    [Test(7)]
    public static void LauncherSendsTheSignalWithoutAWindow()
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(0, 100);
        ServerControl server = new(test.Install);
        try
        {
            server.Start();
            WaitFor(server, ServerPhase.Running);
            ProcessIdentity target = Processes.FindByPath(test.Install.ExePath).Single();
            ProcessStartInfo start = new(Path.Combine(Sources.Repository, "launcher", "Esl.Launcher", "bin", Output.Configuration, "net8.0-windows", "EslLauncher.exe"));
            foreach (string argument in new[] { "--send-ctrl-break", target.Pid.ToString(CultureInfo.InvariantCulture), target.CreatedText })
                start.ArgumentList.Add(argument);
            using Process helper = Process.Start(start)!;
            IntPtr window = IntPtr.Zero;
            while (!helper.WaitForExit(20))
            {
                helper.Refresh();
                window = helper.MainWindowHandle != IntPtr.Zero ? helper.MainWindowHandle : window;
            }
            Check.Equal(IntPtr.Zero, window);
            WaitFor(server, ServerPhase.Stopped);
            Check.Equal("1", test.Read("events.txt"));
        }
        finally
        {
            KillLeftOver(test);
        }
    }

    [Test(7)]
    public static void NothingIsSentWhileStarting()
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(-1, 0);
        // The line of an older run must not count.
        test.Write("logs/enshrouded_server.log", "[I 00:00:13,822] [game_server] Switching state from LoadEcsScene to Run after 492.03 ms\r\n");
        ServerControl server = new(test.Install);
        try
        {
            server.Start();
            Check.Equal(ServerPhase.Starting, server.Phase());
            Stopwatch watch = Stopwatch.StartNew();
            while (!test.Read("logs/enshrouded_server.log", shared: true).Contains("process "))
                Check.That(watch.Elapsed < Limit);
            for (int i = 0; i < 3; ++i)
            {
                EslException e = Check.Fails(ExitCode.StopTimedOut, () => server.Stop(Limit));
                Check.That(e.Message.Contains("Server startet noch"));
            }
            (int code, JsonObject json) = Output.Esl(test, "stop");
            Check.Equal(9, code);
            Check.That(json.Text("error").Contains("startet noch"), json.Text("error"));
            Thread.Sleep(300);
            Check.That(!File.Exists(test.PathOf("events.txt")), "no event");
            Check.Equal(ServerPhase.Starting, server.Phase());
            Check.Equal(2, Output.Esl(test, "kill").Code, "kill needs --confirm");
            Check.Equal(0, Output.Esl(test, "kill", "--confirm").Code);
            Check.Equal(ServerPhase.Stopped, server.Phase());
        }
        finally
        {
            KillLeftOver(test);
        }
    }

    [Test(7)]
    public static void NoSecondEventAfterATimeout()
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(0, 3000);
        ServerControl server = new(test.Install);
        try
        {
            server.Start();
            WaitFor(server, ServerPhase.Running);
            Check.Fails(ExitCode.StopTimedOut, () => server.Stop(TimeSpan.FromMilliseconds(200)));
            Check.Equal(ServerPhase.Stopping, server.Phase());
            server.Stop(Limit);
            Check.Equal("1", test.Read("events.txt"));
            Check.Equal("saved", test.Read("saved.txt"));
        }
        finally
        {
            KillLeftOver(test);
        }
    }

    [Test(7)]
    public static void ForeignProcessWithTheSameNameIsRefused()
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(0, 0);
        TestInstall other = new TestInstall(Side.Server).WithRealProgram(0, 0);
        ServerControl server = new(test.Install);
        try
        {
            // Another folder: not our business at all.
            ConsoleSignal.StartHidden(other.Install.ExePath, other.Folder);
            Check.Equal(ServerPhase.Stopped, server.Phase());
            server.Stop(Limit);

            // Same folder, but not started by us.
            ProcessIdentity foreign = ConsoleSignal.StartHidden(test.Install.ExePath, test.Folder);
            Check.Equal(ServerPhase.NotManaged, server.Phase());
            Check.Fails(ExitCode.NotTheManagedProcess, () => server.Stop(Limit));
            Check.Fails(ExitCode.NotTheManagedProcess, server.Kill);
            Check.Equal(10, Output.Esl(test, "stop").Code);

            // A record with its number but another creation time is a reused number.
            string record = Path.Combine(test.Install.PrivateDirectory, "server.json");
            JsonObject json = new()
            {
                ["schema"] = 1, ["pid"] = foreign.Pid, ["created"] = (foreign.Created - 1).ToString(), ["path"] = foreign.Path, ["log"] = "x", ["logSize"] = 0, ["logTail"] = "", ["stopSentAt"] = "",
            };
            Core.Files.WriteAtomic(record, Documents.ToBytes(json));
            Check.Equal(10, Output.Esl(test, "stop").Code);
            Check.Equal(10, Output.Esl(test, "kill", "--confirm").Code);
            Check.That(Processes.Find(foreign.Pid) == foreign, "still runs");
            Check.That(!File.Exists(test.PathOf("events.txt")) && !File.Exists(other.PathOf("events.txt")));
        }
        finally
        {
            KillLeftOver(test);
            KillLeftOver(other);
        }
    }

    [Test(7)]
    public static void CliStartRestartStop()
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(0, 0).WithLoader();
        ServerControl server = new(test.Install);
        try
        {
            Check.Equal(0, Output.Esl(test, "start", "--profile", "dedicated-server").Code);
            WaitFor(server, ServerPhase.Running);
            Check.Equal("running", Output.Esl(test, "status").Json.Object("data")!.Text("server"));
            Check.Equal(7, Output.Esl(test, "start").Code);
            Check.Equal(0, Output.Esl(test, "restart").Code);
            WaitFor(server, ServerPhase.Running);
            Check.Equal(0, Output.Esl(test, "stop").Code);
            Check.Equal("1", test.Read("events.txt"), "one per process");
        }
        finally
        {
            KillLeftOver(test);
        }
    }
}
