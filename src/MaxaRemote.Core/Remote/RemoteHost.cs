using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using MaxaRemote.Core.Infrastructure;

namespace MaxaRemote.Core.Remote;

/// <summary>
/// The service's remote-management state: settings, certificate, the open pairing code and the paired computers.
/// Changed only by requests from this computer (the pipe), never by a remote window.
/// </summary>
public sealed class RemoteHost
{
    private readonly object _lock = new();
    private readonly string _configFile;
    private readonly string _identityFile;
    private readonly bool _machineScope;
    private RemoteConfig _config;
    private X509Certificate2? _certificate;
    private CancellationTokenSource _changed = new();

    private string? _pairingCode;
    private DateTime _pairingExpiresUtc;
    private int _wrongAttempts;

    public RemoteHost(string configFile, string identityFile, bool machineScope = true)
    {
        _configFile = configFile;
        _identityFile = identityFile;
        _machineScope = machineScope;
        try { _config = JsonStore.LoadOrNew<RemoteConfig>(configFile); }
        catch (Exception) { _config = new RemoteConfig(); }
        RestorePairing();
    }

    public static RemoteHost ForThisComputer() => new(AppPaths.RemoteFile, AppPaths.RemoteIdentityFile);

    /// <summary>Set by the listener.</summary>
    public bool Listening { get; set; }
    public string? Error { get; set; }

    /// <summary>Cancelled whenever the settings change, so the listener can restart on the new port.</summary>
    public CancellationToken ChangedToken { get { lock (_lock) return _changed.Token; } }

    /// <summary>Called after a change; e.g. the service updates the firewall rule.</summary>
    public event Action<RemoteConfig>? ConfigChanged;

    public RemoteConfig Snapshot()
    {
        lock (_lock) return Copy(_config);
    }

    public X509Certificate2 Certificate
    {
        get
        {
            lock (_lock)
                return _certificate ??= Identity.LoadOrCreate(_identityFile, $"MaxaRemote {Environment.MachineName}", _machineScope);
        }
    }

    public RemoteInfo GetInfo()
    {
        lock (_lock)
        {
            ExpirePairing();
            return new RemoteInfo
            {
                Enabled = _config.Enabled,
                Port = _config.Port,
                Listening = Listening,
                Error = Error,
                MachineName = Environment.MachineName,
                Addresses = LocalAddresses(),
                Clients = _config.Clients.Select(Copy).ToList(),
                PairingCode = _pairingCode,
                PairingExpiresUtc = _pairingCode is null ? null : _pairingExpiresUtc,
                Thumbprint = _config.Enabled ? Identity.Thumbprint(Certificate) : null,
            };
        }
    }

    public void Set(bool enabled, int port)
    {
        if (port is < 1024 or > 65535) throw new ArgumentOutOfRangeException(nameof(port), "Port: a number from 1024 to 65535.");
        lock (_lock)
        {
            _config.Enabled = enabled;
            _config.Port = port;
            if (!enabled) _pairingCode = null;
            if (enabled) _ = Certificate;
            KeepPairing();
            SaveAndSignal();
        }
    }

    public string StartPairing()
    {
        lock (_lock)
        {
            if (!_config.Enabled) throw new InvalidOperationException("Switch access to this computer on first.");
            _pairingCode = Pairing.NewCode();
            _pairingExpiresUtc = DateTime.UtcNow + Pairing.CodeLifetime;
            _wrongAttempts = 0;
            KeepPairing();
            JsonStore.Save(_configFile, _config);
            return _pairingCode;
        }
    }

    public void StopPairing()
    {
        lock (_lock)
        {
            _pairingCode = null;
            KeepPairing();
            JsonStore.Save(_configFile, _config);
        }
    }

    public bool RemoveClient(string thumbprint)
    {
        lock (_lock)
        {
            var removed = _config.Clients.RemoveAll(c => string.Equals(c.Thumbprint, thumbprint, StringComparison.OrdinalIgnoreCase)) > 0;
            // The list is checked on every connection: no restart of the listener needed.
            if (removed) JsonStore.Save(_configFile, _config);
            return removed;
        }
    }

    public bool IsPaired(string clientThumbprint, out string name)
    {
        lock (_lock)
        {
            var client = _config.Clients.FirstOrDefault(c => string.Equals(c.Thumbprint, clientThumbprint, StringComparison.OrdinalIgnoreCase));
            name = client?.Name ?? "";
            return client is not null;
        }
    }

    /// <summary>Remembers when a paired computer was last connected (written at most every 10 minutes).</summary>
    public void Touch(string clientThumbprint)
    {
        lock (_lock)
        {
            var client = _config.Clients.FirstOrDefault(c => string.Equals(c.Thumbprint, clientThumbprint, StringComparison.OrdinalIgnoreCase));
            if (client is null) return;
            var now = DateTime.UtcNow;
            if (client.LastSeenUtc is { } last && now - last < TimeSpan.FromMinutes(10)) return;
            client.LastSeenUtc = now;
            JsonStore.Save(_configFile, _config);
        }
    }

    public const string PairingClosedMessage = "Pairing is not open on this computer. Open MaxaRemote there → \"Access to this computer…\" and press \"Show pairing code\".";
    public const string WrongCodeMessage = "Wrong code.";
    public const string TooManyMessage = "Wrong code too many times – pairing was closed. Show a new code on that computer.";

    /// <summary>A pairing in progress on one connection (J-PAKE, server side).</summary>
    public sealed class PairingRun
    {
        internal PairingRun(string code, string clientThumbprint, string? computerName, Org.BouncyCastle.Crypto.Agreement.JPake.JPakeParticipant me)
        {
            Code = code; ClientThumbprint = clientThumbprint; ComputerName = computerName; Me = me;
        }
        internal string Code { get; }
        internal string ClientThumbprint { get; }
        internal string? ComputerName { get; }
        internal Org.BouncyCastle.Crypto.Agreement.JPake.JPakeParticipant Me { get; }
        public PakeRound1 Round1 { get; internal set; } = new();
        public PakeRound2 Round2 { get; internal set; } = new();
    }

    /// <summary>
    /// First half of a pairing: checks the other side's first message and answers with this side's first two.
    /// Every run counts as a try at once (a run tests one code); after five the code is closed.
    /// </summary>
    public (PairingRun? Run, string Message) BeginPair(string clientThumbprint, string? computerName, PakeRound1? theirs)
    {
        string code;
        lock (_lock)
        {
            ExpirePairing();
            if (_pairingCode is null) return (null, PairingClosedMessage);
            if (_wrongAttempts >= Pairing.MaxWrongAttempts) { _pairingCode = null; KeepPairing(); JsonStore.Save(_configFile, _config); return (null, TooManyMessage); }
            _wrongAttempts++;
            KeepPairing();
            JsonStore.Save(_configFile, _config);
            code = _pairingCode;
        }
        if (theirs is null || theirs.Id != Pairing.ParticipantId("client", clientThumbprint)) return (null, WrongCodeMessage);
        try
        {
            var me = Pairing.NewParticipant("server", Identity.Thumbprint(Certificate), code);
            var run = new PairingRun(code, clientThumbprint, computerName, me) { Round1 = PakeRound1.From(me.CreateRound1PayloadToSend()) };
            me.ValidateRound1PayloadReceived(theirs.ToPayload());
            run.Round2 = PakeRound2.From(me.CreateRound2PayloadToSend());
            return (run, "");
        }
        catch (Exception ex) when (ex is Org.BouncyCastle.Crypto.CryptoException or ArgumentException or FormatException)
        {
            return (null, WrongCodeMessage);
        }
    }

    /// <summary>
    /// Second half: checks the other side's last two messages. Same code on both sides → the computer is added,
    /// the code is closed and this side's last message is returned.
    /// </summary>
    public (bool Ok, string Message, PakeRound3? Round3) FinishPair(PairingRun run, PakeRound2? theirs2, PakeRound3? theirs3)
    {
        PakeRound3 mine;
        try
        {
            if (theirs2 is null || theirs3 is null) throw new Org.BouncyCastle.Crypto.CryptoException("missing");
            run.Me.ValidateRound2PayloadReceived(theirs2.ToPayload());
            var key = run.Me.CalculateKeyingMaterial();
            mine = PakeRound3.From(run.Me.CreateRound3PayloadToSend(key));
            run.Me.ValidateRound3PayloadReceived(theirs3.ToPayload(), key); // throws when the codes differ
        }
        catch (Exception ex) when (ex is Org.BouncyCastle.Crypto.CryptoException or ArgumentException or FormatException or InvalidOperationException)
        {
            lock (_lock)
            {
                if (_pairingCode == run.Code && _wrongAttempts >= Pairing.MaxWrongAttempts)
                {
                    _pairingCode = null;
                    KeepPairing();
                    JsonStore.Save(_configFile, _config);
                }
                return (false, _pairingCode is null ? TooManyMessage : WrongCodeMessage, null);
            }
        }
        lock (_lock)
        {
            ExpirePairing();
            // The code may have been closed (or a new one shown) while this run was going on.
            if (_pairingCode != run.Code) return (false, PairingClosedMessage, null);
            _pairingCode = null; // one code, one computer
            KeepPairing();
            var name = string.IsNullOrWhiteSpace(run.ComputerName) ? "?" : run.ComputerName.Trim();
            if (name.Length > 64) name = name[..64];
            _config.Clients.RemoveAll(c => string.Equals(c.Thumbprint, run.ClientThumbprint, StringComparison.OrdinalIgnoreCase));
            _config.Clients.Add(new PairedClient { Name = name, Thumbprint = run.ClientThumbprint.ToUpperInvariant(), PairedUtc = DateTime.UtcNow });
            JsonStore.Save(_configFile, _config);
            return (true, "Paired.", mine);
        }
    }

    private void ExpirePairing()
    {
        if (_pairingCode is null || DateTime.UtcNow <= _pairingExpiresUtc) return;
        _pairingCode = null;
        KeepPairing();
        try { JsonStore.Save(_configFile, _config); } catch (IOException) { /* saved with the next change */ }
    }

    /// <summary>The open code goes into the settings file (encrypted), so it survives a restart.</summary>
    private void KeepPairing()
    {
        _config.OpenPairing = _pairingCode is null ? null : new OpenPairing
        {
            ProtectedCode = Identity.ProtectCode(_pairingCode, _machineScope),
            ExpiresUtc = _pairingExpiresUtc,
            WrongAttempts = _wrongAttempts,
        };
    }

    private void RestorePairing()
    {
        var open = _config.OpenPairing;
        if (open is null || !_config.Enabled || DateTime.UtcNow > open.ExpiresUtc || open.WrongAttempts >= Pairing.MaxWrongAttempts) return;
        try
        {
            var code = Identity.UnprotectCode(open.ProtectedCode, _machineScope);
            if (!Pairing.IsWellFormed(code)) return;
            _pairingCode = code;
            _pairingExpiresUtc = open.ExpiresUtc;
            _wrongAttempts = open.WrongAttempts;
        }
        catch (Exception) { /* unreadable (copied from another computer): pairing stays closed */ }
    }

    /// <summary>On/off or port changed: save, restart the listener and update the firewall rule.</summary>
    private void SaveAndSignal()
    {
        JsonStore.Save(_configFile, _config);
        var old = _changed;
        _changed = new CancellationTokenSource();
        old.Cancel();
        old.Dispose();
        var copy = Copy(_config);
        ThreadPool.QueueUserWorkItem(_ => ConfigChanged?.Invoke(copy));
    }

    private static RemoteConfig Copy(RemoteConfig c) => new() { Enabled = c.Enabled, Port = c.Port, Clients = c.Clients.Select(Copy).ToList() };

    private static PairedClient Copy(PairedClient c) => new() { Name = c.Name, Thumbprint = c.Thumbprint, PairedUtc = c.PairedUtc, LastSeenUtc = c.LastSeenUtc };

    /// <summary>The addresses to type on the managing computer: IPv4 of the active network cards (VPN included).</summary>
    public static List<string> LocalAddresses()
    {
        try
        {
            return NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && NetworkRules.IsAllowed(a.Address))
                .Select(a => a.Address.ToString())
                .Distinct()
                .ToList();
        }
        catch (NetworkInformationException)
        {
            return new List<string>();
        }
    }
}
