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

    /// <summary>
    /// Checks a pairing request. On success the computer is added and the service's own proof is returned.
    /// Five wrong proofs close the code, so it cannot be guessed by trying.
    /// </summary>
    public (bool Ok, string Message, string? ServerProof) TryPair(string clientThumbprint, string? computerName, string? proof)
    {
        lock (_lock)
        {
            ExpirePairing();
            if (_pairingCode is null)
                return (false, "Pairing is not open on this computer. Open MaxaRemote there → \"Access to this computer…\" and press \"Show pairing code\".", null);
            var serverThumb = Identity.Thumbprint(Certificate);
            if (!Pairing.ProofMatches(Pairing.Proof(_pairingCode, "client", serverThumb, clientThumbprint), proof))
            {
                if (++_wrongAttempts >= Pairing.MaxWrongAttempts) _pairingCode = null;
                KeepPairing();
                JsonStore.Save(_configFile, _config);
                return (false, _pairingCode is null
                    ? "Wrong code too many times – pairing was closed. Show a new code on that computer."
                    : "Wrong code.", null);
            }
            var code = _pairingCode;
            _pairingCode = null; // one code, one computer
            KeepPairing();
            var name = string.IsNullOrWhiteSpace(computerName) ? "?" : computerName.Trim();
            if (name.Length > 64) name = name[..64];
            _config.Clients.RemoveAll(c => string.Equals(c.Thumbprint, clientThumbprint, StringComparison.OrdinalIgnoreCase));
            _config.Clients.Add(new PairedClient { Name = name, Thumbprint = clientThumbprint.ToUpperInvariant(), PairedUtc = DateTime.UtcNow });
            JsonStore.Save(_configFile, _config);
            return (true, "Paired.", Pairing.Proof(code, "server", serverThumb, clientThumbprint));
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
