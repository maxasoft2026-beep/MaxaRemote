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
    public RemoteListener(RemoteHost host, DesktopHandler? desktop, Action<string>? log = null, IPAddress? bindAddress = null, Handler? handler = null)
    {
        _host = host;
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
                if (command == "pair")
                {
                    var (ok, message, proof) = _host.TryPair(thumb, request.ComputerName, request.Proof);
                    response = new ControlResponse { Ok = ok, Message = message, Proof = proof };
                    _log?.Invoke($"Remote access: pairing from {remote} ({request.ComputerName}): {message}");
                }
                else if (!paired)
                {
                    response = new ControlResponse { Message = "This computer is not paired. Pair it first with a code from the managed computer." };
                }
                else if (command.StartsWith("remote-", StringComparison.Ordinal))
                {
                    response = new ControlResponse { Message = "Remote access can be changed only on the computer itself." };
                }
                else if (command == DesktopProtocol.Command && _desktop is not null)
                {
                    // The connection stays open for the session: frames instead of one answer.
                    _host.Touch(thumb);
                    _log?.Invoke($"Remote desktop: started by {name} ({remote})");
                    try { await _desktop(ssl, name, stoppingToken); }
                    finally { _log?.Invoke($"Remote desktop: ended ({name})"); }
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
                    response = new ControlResponse { Ok = true, Version = Version };
                }
                else
                {
                    response = new ControlResponse { Message = $"Unknown command: {request.Command}" };
                }
                response.MachineName = Environment.MachineName;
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
}
