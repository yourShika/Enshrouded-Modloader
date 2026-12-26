using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace Esl.Core;

/// <summary>
/// What a server says about itself. SteamVersion is a number for Steam ("0.0.15.0"), not the version of the
/// game: ServerConfig.GameVersion has that one.
/// </summary>
public sealed record ServerAnswer(string Name, int Players, int MaxPlayers, string SteamVersion);

/// <summary>
/// Asks our own server with Steam's A2S_INFO, as the server list of Steam does. Only this PC is ever asked.
/// </summary>
public static class ServerQuery
{
    public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(1);

    private const byte Info = 0x49, Challenge = 0x41;
    private static readonly byte[] Header = { 0xFF, 0xFF, 0xFF, 0xFF };
    private static readonly byte[] Question = Header.Concat(Encoding.ASCII.GetBytes("TSource Engine Query\0")).ToArray();

    /// <summary>Null if the server of this folder does not run or does not answer. Waits up to a second: not for the thread of the window.</summary>
    public static ServerAnswer? Ask(Installation install)
    {
        if (install.Side != Side.Server || !Processes.IsRunning(install.ExePath))
            return null;
        ServerSettings settings = ServerConfig.Read(install);
        return IPAddress.TryParse(settings.Ip, out IPAddress? address) && settings.QueryPort is > 0 and <= 65535
            ? Ask(address, settings.QueryPort, DefaultTimeout) : null;
    }

    internal static ServerAnswer? Ask(IPAddress address, int port, TimeSpan timeout)
    {
        if (address.Equals(IPAddress.Any))
            address = IPAddress.Loopback;
        if (!IsOwn(address))
            return null;
        try
        {
            using Socket socket = new(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            // Connected: answers of anybody else do not arrive here.
            socket.Connect(address, port);
            socket.Send(Question);
            byte[] buffer = new byte[2048];
            Stopwatch watch = Stopwatch.StartNew();
            for (int challenges = 0; watch.Elapsed < timeout;)
            {
                socket.ReceiveTimeout = Math.Max(1, (int)(timeout - watch.Elapsed).TotalMilliseconds);
                ReadOnlySpan<byte> answer = buffer.AsSpan(0, socket.Receive(buffer));
                if (answer.Length < 6 || !answer.StartsWith(Header))
                    continue;
                if (answer[4] == Info)
                    return Parse(answer[5..]);
                if (answer[4] == Challenge && answer.Length >= 9 && ++challenges <= 3)
                    socket.Send(Question.Concat(answer[5..9].ToArray()).ToArray());
            }
        }
        catch (SocketException)
        {
            // No answer in time, or nobody listens there.
        }
        return null;
    }

    private static bool IsOwn(IPAddress address) => address.AddressFamily == AddressFamily.InterNetwork
        && (IPAddress.IsLoopback(address) || NetworkInterface.GetAllNetworkInterfaces().Any(n => n.GetIPProperties().UnicastAddresses.Any(a => a.Address.Equals(address))));

    // Protocol, name, map, folder, game, app id, players, most players, bots, type, system, password, VAC, version.
    private static ServerAnswer? Parse(ReadOnlySpan<byte> data)
    {
        int at = 1;
        if (!Text(data, ref at, out string name) || !Text(data, ref at, out _) || !Text(data, ref at, out _) || !Text(data, ref at, out _) || data.Length < at + 9)
            return null;
        int players = data[at + 2], most = data[at + 3];
        at += 9;
        return new ServerAnswer(name, players, most, Text(data, ref at, out string version) ? version : "");
    }

    private static bool Text(ReadOnlySpan<byte> data, ref int at, out string text)
    {
        text = "";
        int length = at < data.Length ? data[at..].IndexOf((byte)0) : -1;
        if (length < 0)
            return false;
        text = Encoding.UTF8.GetString(data.Slice(at, length));
        at += length + 1;
        return true;
    }
}
