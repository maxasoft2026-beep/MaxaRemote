using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Agreement.JPake;
using BigInteger = Org.BouncyCastle.Math.BigInteger;

namespace MaxaRemote.Core.Remote;

/// <summary>
/// Pairing with a one-time code of 6 digits (Ogi, 19.12.2026). The code is shown on the managed computer and
/// typed on the managing one. It never travels over the network: the two computers run J-PAKE (RFC 8236),
/// a password-authenticated key exchange made for short codes. Someone who listens, or who sits in the middle
/// of the connection, learns nothing that lets them try codes on their own computer: each run of the exchange
/// tests one code only, and the managed computer closes the code after 5 runs that did not end in a pairing
/// (1 chance in 200 000). The names in the exchange carry the SHA-256 of both TLS certificates, so a computer in
/// the middle (with a certificate of its own) fails the final check even with the right code.
/// </summary>
public static class Pairing
{
    public const int CodeLength = 6;
    // 3 days (Ogi, 08.12.2026): time to install on the other computer. Safe with 6 digits because of J-PAKE:
    // closed after 5 tries, gone after one pairing, can be closed by hand. Kept over a restart.
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromDays(3);
    public const int MaxWrongAttempts = 5;

    public static string NewCode() =>
        Format(RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6", CultureInfo.InvariantCulture));

    /// <summary>"482913" → "482 913" (easier to read out).</summary>
    public static string Format(string code)
    {
        var n = Normalize(code);
        return n.Length == CodeLength ? n[..3] + " " + n[3..] : n;
    }

    /// <summary>Only the digits: spaces and dashes typed in between do not count.</summary>
    public static string Normalize(string code) =>
        new string(code.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());

    public static bool IsWellFormed(string code)
    {
        var n = Normalize(code);
        return n.Length == CodeLength && n.All(char.IsAsciiDigit);
    }

    /// <summary>The name of a side in the exchange: its role and the SHA-256 of its TLS certificate.</summary>
    public static string ParticipantId(string role, string thumbprint) => $"MaxaRemote/{role}/{thumbprint.ToUpperInvariant()}";

    /// <summary>One side of the exchange; "server" is the managed computer, "client" the one that types the code.</summary>
    public static JPakeParticipant NewParticipant(string role, string ownThumbprint, string code) =>
        new(ParticipantId(role, ownThumbprint), Normalize(code).ToCharArray());
}

/// <summary>The messages of J-PAKE as text (numbers in hexadecimal), for the JSON lines of the connection.</summary>
public sealed class PakeRound1
{
    public string Id { get; set; } = "";
    public string Gx1 { get; set; } = "";
    public string Gx2 { get; set; } = "";
    public string[] Proof1 { get; set; } = Array.Empty<string>();
    public string[] Proof2 { get; set; } = Array.Empty<string>();

    public static PakeRound1 From(JPakeRound1Payload p) => new()
    {
        Id = p.ParticipantId, Gx1 = Hex(p.Gx1), Gx2 = Hex(p.Gx2),
        Proof1 = p.KnowledgeProofForX1.Select(Hex).ToArray(), Proof2 = p.KnowledgeProofForX2.Select(Hex).ToArray(),
    };

    public JPakeRound1Payload ToPayload() =>
        new(Id, Big(Gx1), Big(Gx2), Proof1.Select(Big).ToArray(), Proof2.Select(Big).ToArray());

    internal static string Hex(BigInteger b) => b.ToString(16);

    /// <summary>A number from the other side; anything else than hexadecimal digits is refused.</summary>
    internal static BigInteger Big(string s)
    {
        // A proof number may be negative ("-" in front); anything else than hexadecimal digits is refused.
        var digits = s?.StartsWith('-') == true ? s[1..] : s;
        if (string.IsNullOrEmpty(digits) || digits.Length > 4096 || !digits.All(char.IsAsciiHexDigit)) throw new CryptoException("Pairing: a damaged message.");
        return new BigInteger(s, 16);
    }
}

public sealed class PakeRound2
{
    public string Id { get; set; } = "";
    public string A { get; set; } = "";
    public string[] Proof { get; set; } = Array.Empty<string>();

    public static PakeRound2 From(JPakeRound2Payload p) => new() { Id = p.ParticipantId, A = PakeRound1.Hex(p.A), Proof = p.KnowledgeProofForX2s.Select(PakeRound1.Hex).ToArray() };

    public JPakeRound2Payload ToPayload() => new(Id, PakeRound1.Big(A), Proof.Select(PakeRound1.Big).ToArray());
}

/// <summary>The last message: proof that both sides got the same key (they used the same code).</summary>
public sealed class PakeRound3
{
    public string Id { get; set; } = "";
    public string Mac { get; set; } = "";

    public static PakeRound3 From(JPakeRound3Payload p) => new() { Id = p.ParticipantId, Mac = PakeRound1.Hex(p.MacTag) };

    public JPakeRound3Payload ToPayload() => new(Id, PakeRound1.Big(Mac));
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
