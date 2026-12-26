using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;

// Settings in "fake-server.txt": milliseconds until the world runs, milliseconds to save, -1 = never. A third
// number is the port on which it answers Steam's question about the server.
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

if (settings.Length > 2)
{
    UdpClient steam = new(new IPEndPoint(IPAddress.Loopback, int.Parse(settings[2])));
    new Thread(() => Answer(steam)) { IsBackground = true }.Start();
}
log.WriteLine("[I 00:00:01,952] [Session] 'HostOnline' (up)!");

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

// First a challenge, then the answer in the form of server 1.0.2.0.
static void Answer(UdpClient steam)
{
    byte[] challenge = { 1, 2, 3, 4 };
    for (;;)
    {
        IPEndPoint sender = new(IPAddress.Any, 0);
        byte[] question;
        try
        {
            question = steam.Receive(ref sender);
        }
        catch (SocketException)
        {
            // Windows says here that the one who got the last answer is gone.
            continue;
        }
        byte[] answer = !question.AsSpan().EndsWith(challenge) ? new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x41 }.Concat(challenge).ToArray()
            : new byte[] { 0xFF, 0xFF, 0xFF, 0xFF, 0x49, 17 }.Concat(Encoding.UTF8.GetBytes("Höhle der Beispiele\0\0Enshrouded\0Enshrouded\0"))
                .Concat(new byte[] { 0, 0, 2, 16, 0, 100, 119, 1, 0 }).Concat(Encoding.UTF8.GetBytes("0.0.15.0\0")).ToArray();
        steam.Send(answer, sender);
    }
}
