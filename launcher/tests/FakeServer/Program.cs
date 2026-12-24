using System.Runtime.InteropServices;

// Settings in "fake-server.txt": milliseconds until the world runs, milliseconds to save, -1 = never.
string[] settings = File.ReadAllText("fake-server.txt").Split(' ');
int startTime = int.Parse(settings[0]);
int saveTime = int.Parse(settings[1]);

int events = 0;
using ManualResetEventSlim stop = new();
using PosixSignalRegistration registration = PosixSignalRegistration.Create(PosixSignal.SIGQUIT, context =>
{
    context.Cancel = true;
    File.WriteAllText("events.txt", Interlocked.Increment(ref events).ToString());
    stop.Set();
});

Directory.CreateDirectory("logs");
using StreamWriter log = new(new FileStream("logs/enshrouded_server.log", FileMode.Create, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
log.WriteLine("[I 00:00:00,000] [game_server] Switching state from Create to Initialize after 322.00 us");
log.WriteLine($"[I 00:00:00,001] process {Environment.ProcessId} {Environment.TickCount64}");

// A forgotten test process ends by itself.
const int longest = 60_000;
if (startTime < 0 || stop.Wait(startTime))
    return stop.Wait(longest) ? 3 : 4;
log.WriteLine("[I 00:00:13,822] [game_server] Switching state from LoadEcsScene to Run after 492.03 ms");
if (!stop.Wait(longest))
    return 4;
Thread.Sleep(saveTime < 0 ? longest : saveTime);
File.WriteAllText("saved.txt", "saved");
return 0;
