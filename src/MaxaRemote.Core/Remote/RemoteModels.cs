namespace MaxaRemote.Core.Remote;

/// <summary>
/// Access to this computer (C:\ProgramData\MaxaRemote\remote.json).
/// Only the service writes it, and only on a request from this computer: a remote window cannot
/// switch remote access on, change the port or pair another computer.
/// </summary>
public sealed class RemoteConfig
{
    public const int DefaultPort = 47812; // MaxaBackup uses 47811: both can run on one computer

    /// <summary>Off until it is switched on at this computer.</summary>
    public bool Enabled { get; set; }

    public int Port { get; set; } = DefaultPort;

    public List<PairedClient> Clients { get; set; } = new();

    /// <summary>The open pairing code, kept so it survives a restart. Null when pairing is closed.</summary>
    public OpenPairing? OpenPairing { get; set; }
}

/// <summary>An open pairing code: encrypted with DPAPI, until when it is valid, wrong tries so far.</summary>
public sealed class OpenPairing
{
    public string ProtectedCode { get; set; } = "";
    public DateTime ExpiresUtc { get; set; }
    public int WrongAttempts { get; set; }
}

/// <summary>A computer that may manage this one: its name and the SHA-256 of its certificate.</summary>
public sealed class PairedClient
{
    public string Name { get; set; } = "";
    public string Thumbprint { get; set; } = "";
    public DateTime PairedUtc { get; set; }
    public DateTime? LastSeenUtc { get; set; }
}

/// <summary>What the window shows in "Remote access" on the managed computer.</summary>
public sealed class RemoteInfo
{
    public bool Enabled { get; set; }
    public int Port { get; set; }
    public bool Listening { get; set; }
    public string? Error { get; set; }
    public string MachineName { get; set; } = "";
    public List<string> Addresses { get; set; } = new();
    public List<PairedClient> Clients { get; set; } = new();

    /// <summary>The pairing code while pairing is open ("482 913"), else null.</summary>
    public string? PairingCode { get; set; }
    public DateTime? PairingExpiresUtc { get; set; }

    /// <summary>SHA-256 of this computer's certificate, shown shortened for a manual check.</summary>
    public string? Thumbprint { get; set; }
}

/// <summary>A computer this window manages (stored for the user in %LOCALAPPDATA%\MaxaRemote\computers.json).</summary>
public sealed class KnownComputer
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public string Host { get; set; } = "";
    public int Port { get; set; } = RemoteConfig.DefaultPort;

    /// <summary>The certificate the computer showed at pairing; any other one is refused.</summary>
    public string ServerThumbprint { get; set; } = "";

    public DateTime PairedUtc { get; set; }

    /// <summary>MAC addresses of its network cards, learned at each check of the connection (for "Wake up").</summary>
    public List<string> Macs { get; set; } = new();
}

public sealed class KnownComputerList
{
    public List<KnownComputer> Computers { get; set; } = new();

    /// <summary>The computer chosen last in the window (null: this computer); the window opens on it.</summary>
    public Guid? LastSelected { get; set; }
}
