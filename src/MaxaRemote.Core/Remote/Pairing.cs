using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace MaxaRemote.Core.Remote;

/// <summary>
/// Pairing with a one-time code. The code is shown on the managed computer and typed on the managing one.
/// It never travels over the network: each side sends an HMAC of both certificates' SHA-256 keyed with the code.
/// So a computer in the middle of the connection (with a certificate of its own) cannot pass the check,
/// and 60 random bits make guessing the code from a recorded proof hopeless in the 3 days it is valid
/// (2^60 tries: years even at ten billion a second).
/// </summary>
public static class Pairing
{
    /// <summary>No 0/O, 1/I – easy to read out and to type.</summary>
    private const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    public const int CodeLength = 12;
    // 3 days (Ogi, 08.12.2026): time to install on the other computer. Still safe: 12 characters,
    // closed after 5 wrong tries, gone after one pairing, can be closed by hand. Kept over a restart.
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromDays(3);
    public const int MaxWrongAttempts = 5;

    public static string NewCode()
    {
        var chars = new char[CodeLength];
        for (var i = 0; i < chars.Length; i++) chars[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        return Format(new string(chars));
    }

    /// <summary>"ABCDEFGHJKLM" → "ABCD-EFGH-JKLM".</summary>
    public static string Format(string code)
    {
        var n = Normalize(code);
        return string.Join('-', Enumerable.Range(0, (n.Length + 3) / 4).Select(i => n.Substring(i * 4, Math.Min(4, n.Length - i * 4))));
    }

    /// <summary>Upper case, without dashes and spaces; "O" typed for zero and "I" for one are not in the alphabet anyway.</summary>
    public static string Normalize(string code) =>
        new string(code.ToUpperInvariant().Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());

    public static bool IsWellFormed(string code)
    {
        var n = Normalize(code);
        return n.Length == CodeLength && n.All(c => Alphabet.Contains(c));
    }

    /// <param name="role">"client" or "server": the two proofs differ, so one cannot be sent back as the other.</param>
    public static string Proof(string code, string role, string serverThumbprint, string clientThumbprint)
    {
        var key = Encoding.UTF8.GetBytes(Normalize(code));
        var message = Encoding.UTF8.GetBytes($"MaxaRemote/pair/v1/{role}/{serverThumbprint.ToUpperInvariant()}/{clientThumbprint.ToUpperInvariant()}");
        return Convert.ToBase64String(HMACSHA256.HashData(key, message));
    }

    public static bool ProofMatches(string expected, string? received)
    {
        if (string.IsNullOrEmpty(received)) return false;
        var a = Encoding.ASCII.GetBytes(expected);
        var b = Encoding.ASCII.GetBytes(received);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }
}

/// <summary>
/// Which addresses may connect: the local network and the usual VPN ranges, never the open internet.
/// </summary>
public static class NetworkRules
{
    /// <summary>For the Windows firewall rule (the service checks the address again itself).</summary>
    public const string FirewallRemoteIps =
        "LocalSubnet,10.0.0.0/8,172.16.0.0/12,192.168.0.0/16,100.64.0.0/10,169.254.0.0/16,fc00::/7,fe80::/10";

    public static bool IsAllowed(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] == 10                                   // 10.0.0.0/8
                   || (b[0] == 172 && b[1] >= 16 && b[1] <= 31) // 172.16.0.0/12
                   || (b[0] == 192 && b[1] == 168)              // 192.168.0.0/16
                   || (b[0] == 100 && b[1] >= 64 && b[1] <= 127) // 100.64.0.0/10 (Tailscale and other VPNs)
                   || (b[0] == 169 && b[1] == 254);             // link-local
        }
        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            var b = address.GetAddressBytes();
            return (b[0] & 0xFE) == 0xFC                     // fc00::/7 unique local
                   || address.IsIPv6LinkLocal;               // fe80::/10
        }
        return false;
    }
}
