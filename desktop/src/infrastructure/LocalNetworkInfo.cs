using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using PhoneBridge.Application;

namespace PhoneBridge.Infrastructure;


public sealed class LocalNetworkInfo : ILocalAddressProvider
{
    private static readonly string[] VirtualMarkers =
        { "virtual", "vmware", "vbox", "hyper-v", "vethernet", "wsl", "tap-", "tun", "loopback", "docker", "npcap" };

    /// <summary>
    /// Direcciones IPv4 locales utilizables desde el teléfono. Las interfaces con puerta de
    /// enlace y no virtuales (Wi-Fi / Ethernet reales) van primero.
    /// </summary>
    public IReadOnlyList<LocalAddress> GetAddresses()
    {
        var result = new List<LocalAddress>();
        foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (ni.OperationalStatus != OperationalStatus.Up) continue;
            if (ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;

            var props = ni.GetIPProperties();
            bool hasGateway = props.GatewayAddresses.Any(g =>
                g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any));
            string label = $"{ni.Name} {ni.Description}".ToLowerInvariant();
            bool isVirtual = VirtualMarkers.Any(label.Contains);

            foreach (var ua in props.UnicastAddresses)
            {
                if (ua.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                if (IPAddress.IsLoopback(ua.Address)) continue;
                var text = ua.Address.ToString();
                if (text.StartsWith("169.254.")) continue; // APIPA: sin red real
                result.Add(new LocalAddress(text, ni.Name, hasGateway, isVirtual));
            }
        }
        return result
            .OrderByDescending(a => a.HasGateway && !a.IsVirtual)
            .ThenBy(a => a.IsVirtual)
            .ToList();
    }
}
