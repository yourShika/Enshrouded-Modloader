using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Esl.Core;

/// <summary>
/// How friends come onto the server. LanAddresses are shown to the user only and are in no report. Nothing here
/// says that the server can be reached from outside: this program cannot know that.
/// </summary>
/// <param name="Steps">Plain sentences in their order.</param>
/// <param name="Outside">What the router and Windows have to allow.</param>
/// <param name="Problem">Why nobody else can join at all; empty if nothing is known against it.</param>
public sealed record JoinInfo(string Name, int Port, IReadOnlyList<string> LanAddresses, IReadOnlyList<string> Steps, string Outside, string Problem)
{
    public static JoinInfo Of(Installation install)
    {
        ServerSettings settings = ServerConfig.Read(install);
        bool isOnlyHere = IPAddress.TryParse(settings.Ip, out IPAddress? address) && IPAddress.IsLoopback(address);
        return new JoinInfo(settings.Name, settings.QueryPort, OwnAddresses(settings.Ip),
            new[]
            {
                "Starte Enshrouded und öffne beim Beitreten die Liste der Server.",
                $"Suche nach „{settings.Name}“ und wähle den Server aus.",
                "Gib das Passwort deiner Rolle ein. Es bestimmt, was du auf dem Server darfst.",
            },
            $"Damit Freunde von außerhalb deines Heimnetzes beitreten können, muss dein Router UDP-Port {settings.QueryPort} an diesen PC weiterleiten. "
                + "Beim ersten Start fragt Windows, ob der Server ins Netz darf: bitte erlauben.",
            isOnlyHere ? $"In den Einstellungen steht die IP-Adresse {settings.Ip}. Damit ist der Server nur auf diesem PC zu sehen. Üblich ist {ServerConfig.AnyAddress}." : "");
    }

    // Only adapters with a way out: those of virtual machines have private addresses, too, that lead nowhere.
    private static List<string> OwnAddresses(string configured) => NetworkInterface.GetAllNetworkInterfaces()
        .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType is not (NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel))
        .Select(n => n.GetIPProperties()).Where(p => p.GatewayAddresses.Any(g => !g.Address.Equals(IPAddress.Any)))
        .SelectMany(p => p.UnicastAddresses).Select(a => a.Address)
        .Where(a => IsPrivate(a) && (configured == ServerConfig.AnyAddress || a.ToString() == configured))
        .Select(a => a.ToString()).Distinct().ToList();

    internal static bool IsPrivate(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
            return false;
        byte[] parts = address.GetAddressBytes();
        return parts[0] == 10 || (parts[0] == 172 && parts[1] is >= 16 and <= 31) || (parts[0] == 192 && parts[1] == 168);
    }
}
