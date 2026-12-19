using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using MaxaRemote.Core.Running;

namespace MaxaRemote.Core.Remote;

/// <summary>
/// The service's side of remote access: accepts TLS connections from the local network and VPN,
/// lets an unknown computer do nothing but pair, and gives paired computers the remote desktop
/// ("desktop") and a check that the connection works ("ping").
/// </summary>
public sealed class RemoteListener
{
    /// <summary>Handles another request of a paired computer; the string is that computer's name.</summary>
    public delegate Task<ControlResponse> Handler(ControlRequest request, string clientName, CancellationToken ct);

    private readonly RemoteHost _host;
    private readonly ConnectionLog? _connectionLog;
    private readonly Handler? _handler;
    private readonly Action<string>? _log;
    private readonly SemaphoreSlim _connections = new(16);

    /// <summary>The version of MaxaRemote, sent with "ping".</summary>
    public static readonly string Version = typeof(RemoteListener).Assembly.GetName().Version?.ToString(3) ?? "";
    private readonly IPAddress? _bindAddress;
    private readonly DesktopHandler? _desktop;

    /// <summary>
    /// Runs a remote desktop session of a paired computer on the open connection;
    /// returns when the session ends. The string is that computer's name.
    /// </summary>
    public delegate Task DesktopHandler(Stream connection, string clientName, CancellationToken ct);

    /// <param name="bindAddress">Null: all addresses (IPv4 and IPv6). Test mode: 127.0.0.1.</param>
    /// <param name="desktop">Null: this computer offers no remote desktop.</param>
    /// <param name="handler">Null: only "ping" is answered besides pairing and the remote desktop.</param>
    public RemoteListener(RemoteHost host, DesktopHandler? desktop, Action<string>? log = null, IPAddress? bindAddress = null, Handler? handler = null,
        ConnectionLog? connectionLog = null)
    {
        _host = host;
        _connectionLog = connectionLog;
        _handler = handler;
        _log = log;
        _bindAddress = bindAddress;
        _desktop = desktop;
    }

    /// <summary>Runs until stopped; follows the on/off switch and the port in RemoteHost.</summary>
    public async Task RunAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            var config = _host.Snapshot();
            using var round = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, _host.ChangedToken);
            if (!config.Enabled)
            {
                _host.Listening = false;
                _host.Error = null;
                await WaitAsync(Timeout.InfiniteTimeSpan, round.Token);
                continue;
            }

            TcpListener? listener = null;
            try
            {
                listener = new TcpListener(_bindAddress ?? IPAddress.IPv6Any, config.Port);
                if (_bindAddress is null) listener.Server.DualMode = true;
                listener.Start();
                _host.Listening = true;
                _host.Error = null;
                _log?.Invoke($"Remote access listening on port {config.Port}");
                while (!round.IsCancellationRequested)
                {
                    var client = await listener.AcceptTcpClientAsync(round.Token);
                    _ = Task.Run(() => ServeAsync(client, stoppingToken), stoppingToken);
                }
            }
            catch (OperationCanceledException)
            {
                // settings changed or the service stops
            }
            catch (SocketException ex)
            {
                _host.Listening = false;
                _host.Error = $"Port {config.Port}: {ex.Message}";
                _log?.Invoke("Remote access: " + _host.Error);
                await WaitAsync(TimeSpan.FromSeconds(15), round.Token);
            }
            finally
            {
                listener?.Stop();
                _host.Listening = false;
            }
        }
    }

    private static async Task WaitAsync(TimeSpan delay, CancellationToken ct)
    {
        try { await Task.Delay(delay, ct); }
        catch (OperationCanceledException) { }
    }

    private async Task ServeAsync(TcpClient client, CancellationToken stoppingToken)
    {
        using (client)
        {
            var remote = (client.Client.RemoteEndPoint as IPEndPoint)?.Address;
            if (remote is null || !NetworkRules.IsAllowed(remote))
            {
                _log?.Invoke($"Remote access: refused {remote} (not a local network or VPN address)");
                return;
            }
            if (!await _connections.WaitAsync(0, stoppingToken)) return;
            try
            {
                client.NoDelay = true;
                await using var ssl = new SslStream(client.GetStream(), leaveInnerStreamOpen: false);
                using (var handshake = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
                {
                    handshake.CancelAfter(TimeSpan.FromSeconds(10));
                    await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                    {
                        ServerCertificate = _host.Certificate,
                        ClientCertificateRequired = true,
                        EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                        CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                        // Any certificate gets through the handshake; who may do what is decided by its SHA-256 below.
                        RemoteCertificateValidationCallback = (_, cert, _, _) => cert is not null,
                    }, handshake.Token);
                }
                if (ssl.RemoteCertificate is not { } cert) return;
                var thumb = Identity.Thumbprint(cert);
                var paired = _host.IsPaired(thumb, out var name);

                ControlRequest? request;
                using (var read = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
                {
                    read.CancelAfter(TimeSpan.FromSeconds(paired ? 120 : 15));
                    request = await LineIO.ReadJsonAsync<ControlRequest>(ssl,
                        paired ? LineIO.MaxRequestBytes : LineIO.MaxUnpairedRequestBytes, read.Token);
                }
                if (request is null) return;

                ControlResponse response;
                var command = request.Command.ToLowerInvariant();
                if (command == "pair-pake")
                {
                    await PairAsync(ssl, thumb, request, remote, stoppingToken);
                    return;
                }
                else if (command == "pair")
                {
                    // MaxaRemote 0.2 and older: a 12-character code and another way of pairing.
                    response = new ControlResponse { Message = Versions.TooOldMessage(request.Version, Version) };
                }
                else if (!paired)
                {
                    response = new ControlResponse { Message = "This computer is not paired. Pair it first with a code from the managed computer." };
                }
                else if (command.StartsWith("remote-", StringComparison.Ordinal))
                {
                    response = new ControlResponse { Message = "Remote access can be changed only on the computer itself." };
                }
                else if (command == DesktopProtocol.Command && _desktop is not null && !Versions.Compatible(request.Version, Version))
                {
                    // Different versions do not work together: said plainly instead of a session that half works.
                    await DesktopProtocol.WriteAsync(ssl, DesktopFrame.Error,
                        DesktopProtocol.Error(Versions.MismatchMessage(request.Version, Version)), stoppingToken);
                    return;
                }
                else if (command == DesktopProtocol.Command && _desktop is not null)
                {
                    // The connection stays open for the session: frames instead of one answer.
                    _host.Touch(thumb);
                    _log?.Invoke($"Remote desktop: started by {name} ({remote})");
                    var entry = new ConnectionLogEntry { StartUtc = DateTime.UtcNow, Kind = "desktop", Computer = name, Address = remote.ToString() };
                    _connectionLog?.Add(entry);
                    try { await _desktop(ssl, name, stoppingToken); }
                    finally
                    {
                        _connectionLog?.SessionEnded(entry);
                        _log?.Invoke($"Remote desktop: ended ({name})");
                    }
                    return;
                }
                else if (command == DesktopProtocol.Command)
                {
                    response = new ControlResponse { Message = "This computer offers no remote desktop." };
                }
                else if (_handler is not null)
                {
                    _host.Touch(thumb);
                    response = await _handler(request, name, stoppingToken);
                }
                else if (command == "ping")
                {
                    _host.Touch(thumb);
                    response = new ControlResponse { Ok = true, Version = Version, Macs = MacAddresses() };
                }
                else
                {
                    response = new ControlResponse { Message = $"Unknown command: {request.Command}" };
                }
                response.MachineName = Environment.MachineName;
                if (response.Version.Length == 0) response.Version = Version;
                await LineIO.WriteJsonAsync(ssl, response, stoppingToken);
            }
            catch (Exception ex) when (ex is IOException or AuthenticationException or OperationCanceledException
                                           or InvalidDataException or System.Text.Json.JsonException or SocketException)
            {
                _log?.Invoke($"Remote access: connection from {remote} ended: {ex.Message}");
            }
            finally
            {
                _connections.Release();
            }
        }
    }

    /// <summary>
    /// Pairing with J-PAKE on one connection: the first request carries the other side's first message and is
    /// answered with this side's first two; the second carries its last two and is answered with this side's last.
    /// </summary>
    private async Task PairAsync(Stream ssl, string thumb, ControlRequest first, IPAddress remote, CancellationToken stoppingToken)
    {
        var (run, message) = _host.BeginPair(thumb, first.ComputerName, first.Pake1);
        if (run is null)
        {
            Log("wrong-code");
            await LineIO.WriteJsonAsync(ssl, Answer(new ControlResponse { Message = message }), stoppingToken);
            return;
        }
        await LineIO.WriteJsonAsync(ssl, Answer(new ControlResponse { Ok = true, Pake1 = run.Round1, Pake2 = run.Round2 }), stoppingToken);

        ControlRequest? second;
        using (var read = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken))
        {
            read.CancelAfter(TimeSpan.FromSeconds(30));
            second = await LineIO.ReadJsonAsync<ControlRequest>(ssl, LineIO.MaxUnpairedRequestBytes, read.Token);
        }
        var (ok, text, round3) = _host.FinishPair(run, second?.Pake2, second?.Pake3);
        _log?.Invoke($"Remote access: pairing from {remote} ({first.ComputerName}): {text}");
        Log(ok ? "paired" : "wrong-code");
        await LineIO.WriteJsonAsync(ssl, Answer(new ControlResponse { Ok = ok, Message = text, Pake3 = round3 }), stoppingToken);

        void Log(string kind) => _connectionLog?.Add(new ConnectionLogEntry
        {
            StartUtc = DateTime.UtcNow, Kind = kind, Computer = Clean(first.ComputerName), Address = remote.ToString(),
        });
    }

    private static ControlResponse Answer(ControlResponse r)
    {
        r.MachineName = Environment.MachineName;
        r.Version = Version;
        return r;
    }

    private static string Clean(string? name) =>
        string.IsNullOrWhiteSpace(name) ? "?" : new string(name.Trim().Where(c => !char.IsControl(c)).Take(64).ToArray());

    private static bool IsVirtual(string description) =>
        new[] { "Virtual", "Hyper-V", "VMware", "VirtualBox", "TAP-", "Wintun", "WireGuard", "Bluetooth", "Loopback", "Npcap" }
            .Any(w => description.Contains(w, StringComparison.OrdinalIgnoreCase));

    /// <summary>The real network cards (cable and Wi-Fi) of this computer, for Wake-on-LAN from the others.</summary>
    public static List<string> MacAddresses()
    {
        try
        {
            return System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.NetworkInterfaceType is System.Net.NetworkInformation.NetworkInterfaceType.Ethernet
                            or System.Net.NetworkInformation.NetworkInterfaceType.Wireless80211
                            or System.Net.NetworkInformation.NetworkInterfaceType.GigabitEthernet)
                .Where(n => !IsVirtual(n.Description))
                // Cards with an address first: they are the ones the computer really uses.
                .OrderByDescending(n => n.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up)
                .Select(n => n.GetPhysicalAddress().ToString())
                // 00155D = Hyper-V, 005056/000C29 = VMware, 080027 = VirtualBox; the second digit 2/6/A/E = a made-up address.
                .Where(m => m.Length == 12 && m != "000000000000" && !m.StartsWith("00155D") && !m.StartsWith("005056")
                            && !m.StartsWith("000C29") && !m.StartsWith("080027") && "26AE".IndexOf(m[1]) < 0)
                .Distinct()
                .Take(8)
                .ToList();
        }
        catch (System.Net.NetworkInformation.NetworkInformationException)
        {
            return new List<string>();
        }
    }
}
