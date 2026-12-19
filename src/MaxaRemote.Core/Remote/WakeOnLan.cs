using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace MaxaRemote.Core.Remote;

/// <summary>
/// "Wake up": the magic packet of Wake-on-LAN (6 × FF, then the MAC address 16 times) to UDP ports 9 and 7,
/// as a broadcast on every network card of this computer and to the address of the computer itself.
/// Works when the other computer and its network card allow it (BIOS/UEFI and Windows settings),
/// usually only in the same local network, not over a VPN.
/// </summary>
public static class WakeOnLan
{
    public static byte[] MagicPacket(string mac)
    {
        var bytes = Convert.FromHexString(new string(mac.Where(Uri.IsHexDigit).ToArray()));
        if (bytes.Length != 6) throw new ArgumentException("A MAC address has 6 bytes.", nameof(mac));
        var packet = new byte[6 + 16 * 6];
        for (var i = 0; i < 6; i++) packet[i] = 0xFF;
        for (var i = 0; i < 16; i++) bytes.CopyTo(packet, 6 + i * 6);
        return packet;
    }

    /// <returns>How many packets were sent.</returns>
    public static async Task<int> SendAsync(IEnumerable<string> macs, string? host)
    {
        var targets = new HashSet<IPAddress> { IPAddress.Broadcast };
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces().Where(n => n.OperationalStatus == OperationalStatus.Up))
        foreach (var a in n.GetIPProperties().UnicastAddresses.Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && a.IPv4Mask is not null))
        {
            var ip = a.Address.GetAddressBytes();
            var mask = a.IPv4Mask.GetAddressBytes();
            var broadcast = new byte[4];
            for (var i = 0; i < 4; i++) broadcast[i] = (byte)(ip[i] | ~mask[i]);
            targets.Add(new IPAddress(broadcast));
        }
        if (host is not null && IPAddress.TryParse(host, out var direct) && direct.AddressFamily == AddressFamily.InterNetwork) targets.Add(direct);

        var sent = 0;
        using var udp = new UdpClient(AddressFamily.InterNetwork) { EnableBroadcast = true };
        foreach (var mac in macs)
        {
            byte[] packet;
            try { packet = MagicPacket(mac); } catch (ArgumentException) { continue; }
            foreach (var target in targets)
            foreach (var port in new[] { 9, 7 })
            {
                try { await udp.SendAsync(packet, packet.Length, new IPEndPoint(target, port)); sent++; }
                catch (SocketException) { /* this network refuses it: the others may not */ }
            }
        }
        return sent;
    }
}
