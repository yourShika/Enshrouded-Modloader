using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Text;
using System.Text.Json.Nodes;
using Esl.Core;
using Esl.ViewModels;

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
            ProcessStartInfo start = new(Path.Combine(Sources.Repository, "launcher", "Esl.Launcher", "bin", Output.Configuration, "net10.0-windows", "EslLoader.exe"));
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

    /// <summary>A Windows service or a server of another account: it cannot be opened, but its files are in use all the same.</summary>
    [Test(7)]
    public static void ServerThatMayNotBeOpenedCountsAsRunning() => UiThread.Run(async () =>
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(0, 0).WithLoader(), other = new TestInstall(Side.Server).WithRealProgram(0, 0);
        test.Write("savegame/3ad85aea", "world");
        test.Write("savegame/3ad85aea-index", "{}");
        ServerConfig.CreateDefault(test.Install, "Alt");
        string world = WorldBackups.Create(test.Install, WorldBackupKind.Manual).Id;
        string before = test.Read(ServerConfig.FileName);
        ServerControl server = new(test.Install);
        using ClosedProcess elsewhere = new(other);
        Check.Equal(ServerPhase.Stopped, server.Phase(), "the same name in another folder");
        using (ClosedProcess process = new(test))
        {
            Check.That(Processes.Find(process.Id) == null && Processes.FindByPath(test.Install.ExePath).Count == 0, "cannot be opened");
            Check.Equal(ServerPhase.NotManaged, server.Phase());
            Check.That(server.EndedByItself() == null);
            foreach (Action change in new Action[]
            {
                () => ServerConfig.SetText(test.Install, "name", "Neu"), () => ServerConfig.AddRole(test.Install, RoleTemplate.Guest), () => ServerConfig.RemoveRole(test.Install, "Gast"),
                () => ServerConfig.CreateDefault(test.Install, "Neu"), () => WorldBackups.Restore(test.Install, world), () => server.Start(),
                () => new GameStart(test.Install, "cli").WithProfile("standard"), () => new GameStart(test.Install, "cli").WithoutMods(), () => Installer.Uninstall(test.Install, "loader"),
            })
            {
                EslException e = Check.Fails(ExitCode.GameRunning, change);
                Check.That(e.Message.EndsWith("läuft als Windows-Dienst oder unter einem anderen Konto. Beende es bitte dort, wo es gestartet wurde.", StringComparison.Ordinal), e.Message);
            }
            Check.Fails(ExitCode.NotTheManagedProcess, () => server.Stop(Limit));
            Check.Fails(ExitCode.NotTheManagedProcess, server.Kill);
            Check.Equal("notmanaged", Output.Esl(test, "server", "info").Json.Object("data")!.Text("server"));
            Check.Equal(10, Output.Esl(test, "stop").Code);
            Check.Equal(before, test.Read(ServerConfig.FileName));

            TestWindow window = await TestWindow.Open(test);
            await window.Show(window.Shell.ServerOverview);
            Check.That(window.Shell is { StateTitle: "Server läuft, aber nicht von hier gestartet", ShowsStart: false, CanStart: false, CanStop: false, CanKill: false }, window.Shell.StateTitle);
            Check.Equal("Er läuft als Windows-Dienst oder unter einem anderen Konto. Beende ihn bitte dort.", window.Shell.StateDetail);
            Check.That(window.Shell.ServerOverview is { RunText: "Läuft", Trouble: null }, window.Shell.ServerOverview.RunText);
            await window.Show(window.Shell.ServerRoles);
            Check.That(!window.Shell.ServerRoles.CanChange && window.Shell.ServerRoles.Notices[0].Text.EndsWith("Zum Ändern beende ihn bitte zuerst dort.", StringComparison.Ordinal), window.Shell.ServerRoles.Notices[0].Text);
            Check.That(!process.HasExited, "nobody has touched it");
        }
        Check.Equal(ServerPhase.Stopped, server.Phase());
    });

    /// <summary>The same for the game: only the one of this folder counts.</summary>
    [Test(7)]
    public static void GameThatMayNotBeOpened() => UiThread.Run(async () =>
    {
        TestInstall test = new TestInstall().WithRealProgram(0, 0).WithLoader(), other = new TestInstall().WithRealProgram(0, 0);
        TestWindow window = await TestWindow.Open(test);
        using (new ClosedProcess(other))
        {
            await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
            Check.That(window.Shell.CanStart);
            Operation.Begin(test.Install).Dispose();
        }
        using (new ClosedProcess(test))
        {
            await window.Press(window.Shell, nameof(ShellViewModel.RefreshCommand));
            Check.That(window.Shell is { StateTitle: "Enshrouded läuft", StateDetail: "Es läuft unter einem anderen Windows-Konto. Beende es bitte dort.", CanStart: false }, window.Shell.StateDetail);
            Check.Fails(ExitCode.GameRunning, () => Operation.Begin(test.Install).Dispose());
        }
    });

    /// <summary>Some people start a service with short names, because they have no spaces. Windows then names the process so, too.</summary>
    [Test(7)]
    public static void StartedWithAShortName()
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(0, 0), other = new TestInstall(Side.Server).WithRealProgram(0, 0);
        StringBuilder folder = new(32768);
        if (GetShortPathNameW(test.Folder, folder, folder.Capacity) == 0 || !folder.ToString().Contains('~') || folder.ToString() == test.Folder)
            throw new SkipException("this drive has no short names");
        string program = Path.Combine(folder.ToString(), test.Install.ExeName);
        try
        {
            ProcessIdentity process = ConsoleSignal.StartHidden(program, test.Folder);
            Check.That(process.Path.Contains('~'), process.Path);
            Check.That(Processes.IsRunning(test.Install.ExePath) && !Processes.IsRunning(other.Install.ExePath), "can be opened");
        }
        finally
        {
            KillLeftOver(test);
        }
        using (new ClosedProcess(test, program))
            Check.That(Processes.IsRunning(test.Install.ExePath) && !Processes.IsRunning(other.Install.ExePath), "cannot be opened");
        Check.That(!Processes.IsRunning(test.Install.ExePath));

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int GetShortPathNameW(string path, StringBuilder result, int size);
    }

    /// <summary>The program of a folder as a process that only SYSTEM may open.</summary>
    internal sealed class ClosedProcess : IDisposable
    {
        private readonly Process process;

        public ClosedProcess(TestInstall test, string? program = null)
        {
            const int dacl = 4;
            Identity = ConsoleSignal.StartHidden(program ?? test.Install.ExePath, test.Folder);
            process = Process.GetProcessById(Identity.Pid);
            // This handle stays usable, so the test can end it.
            RawSecurityDescriptor onlySystem = new("D:(A;;GA;;;SY)");
            byte[] descriptor = new byte[onlySystem.BinaryLength];
            onlySystem.GetBinaryForm(descriptor, 0);
            if (!SetKernelObjectSecurity(process.SafeHandle, dacl, descriptor))
                throw new System.ComponentModel.Win32Exception();
        }

        public ProcessIdentity Identity { get; }
        public int Id => process.Id;
        public bool HasExited => process.HasExited;

        public void Dispose()
        {
            process.Kill();
            process.WaitForExit();
            process.Dispose();
        }

        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool SetKernelObjectSecurity(SafeHandle handle, int parts, byte[] descriptor);
    }

    [Test(7)]
    public static void CliStartRestartStop()
    {
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(0, 0).WithLoader();
        ServerControl server = new(test.Install);
        try
        {
            Check.Equal(0, Output.Esl(test, "start", "--profile", "standard").Code);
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

    internal static int FreePort()
    {
        using UdpClient free = new(new IPEndPoint(IPAddress.Loopback, 0));
        return ((IPEndPoint)free.Client.LocalEndPoint!).Port;
    }

    /// <summary>Asks a stand-in that answers like the real server, with the challenge step.</summary>
    [Test(7)]
    public static void AsksTheRunningServerForItsPlayers()
    {
        int port = FreePort();
        TestInstall test = new TestInstall(Side.Server).WithRealProgram(0, 0, port);
        test.Write(ServerConfig.FileName, $$"""{"name": "Höhle", "ip": "0.0.0.0", "queryPort": {{port}}, "userGroups": [{"name": "Admin", "password": "geheim-Admin-1"}]}""");
        ServerControl server = new(test.Install);
        try
        {
            Check.That(ServerQuery.Ask(test.Install) == null, "does not run");
            Check.That(server.StartedAt() == null && !server.IsOnline());
            server.Start();
            WaitFor(server, ServerPhase.Running);
            ServerAnswer? answer = null;
            for (int i = 0; answer == null && i < 5; ++i)
                answer = ServerQuery.Ask(test.Install);
            Check.Equal(new ServerAnswer("Höhle der Beispiele", 2, 16, "0.0.15.0"), answer);
            Check.That(server.IsOnline());
            Check.That((DateTime.UtcNow - server.StartedAt()!.Value).TotalSeconds is >= 0 and < 60);

            // Settings and a restore would be overwritten by the running server.
            string before = test.Read(ServerConfig.FileName);
            EslException e = Check.Fails(ExitCode.GameRunning, () => ServerConfig.SetText(test.Install, "name", "Neu"));
            Check.Equal("Bitte stoppe zuerst den Server. Er würde deine Änderung sonst überschreiben.", e.Message);
            Check.Equal(before, test.Read(ServerConfig.FileName));

            (int code, JsonObject json) = Output.Esl(test, "server", "info");
            Check.Equal(0, code);
            JsonObject data = json.Object("data")!;
            Check.Equal(2L, data.Number("players"));
            Check.That(data.Flag("online") && data.Text("startedAt").Length > 0 && data.Number("port") == port);
            Check.That(!json.ToJsonString().Contains("geheim"), "no password in the output");
            server.Stop(Limit);
            Check.That(!server.IsOnline() && server.StartedAt() == null);
        }
        finally
        {
            KillLeftOver(test);
        }
    }

    [Test(7)]
    public static void QueryWaitsNoLongerThanItSays()
    {
        using UdpClient mute = new(new IPEndPoint(IPAddress.Loopback, 0));
        int port = ((IPEndPoint)mute.Client.LocalEndPoint!).Port;
        Stopwatch watch = Stopwatch.StartNew();
        Check.That(ServerQuery.Ask(IPAddress.Loopback, port, TimeSpan.FromMilliseconds(300)) == null);
        Check.That(watch.ElapsedMilliseconds < 3000, $"{watch.ElapsedMilliseconds} ms");
        // Another computer is never asked (this address is reserved for documentation).
        watch.Restart();
        Check.That(ServerQuery.Ask(IPAddress.Parse("192.0.2.1"), port, TimeSpan.FromSeconds(5)) == null);
        Check.That(watch.ElapsedMilliseconds < 3000, $"{watch.ElapsedMilliseconds} ms");

        // Garbage and cut answers are no answer and no crash.
        foreach (byte[] garbage in new[] { new byte[] { 1 }, new byte[] { 255, 255, 255, 255, 0x49 }, new byte[] { 255, 255, 255, 255, 0x49, 17, 65, 0, 0, 0 }, new byte[] { 255, 255, 255, 255, 0x41, 1 } })
        {
            Task answer = Task.Run(() =>
            {
                IPEndPoint sender = new(IPAddress.Any, 0);
                while (sender.Port == 0 || mute.Available > 0)
                {
                    try
                    {
                        mute.Receive(ref sender);
                    }
                    catch (SocketException)
                    {
                        // Windows says here that the one who got the last answer is gone.
                    }
                }
                mute.Send(garbage, sender);
            });
            Check.That(ServerQuery.Ask(IPAddress.Loopback, port, TimeSpan.FromMilliseconds(300)) == null);
            answer.Wait();
        }
    }
}
