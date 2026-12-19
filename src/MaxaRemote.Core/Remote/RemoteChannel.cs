using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography.X509Certificates;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Running;

namespace MaxaRemote.Core.Remote;

/// <summary>
/// The window's side of remote access: a TLS connection to the service on another computer.
/// Both sides show a certificate; this side accepts only the certificate remembered at pairing.
/// </summary>
public sealed class RemoteChannel : IControlChannel
{
    private readonly KnownComputer _computer;
    private readonly X509Certificate2 _clientCert;

    public RemoteChannel(KnownComputer computer, X509Certificate2 clientCert)
    {
        _computer = computer;
        _clientCert = clientCert;
    }

    public KnownComputer Computer => _computer;
    public string DisplayName => _computer.Name;
    public bool IsRemote => true;

    public async Task<ControlResponse> SendAsync(ControlRequest request, int timeoutMs = 5000, CancellationToken ct = default)
    {
        var (response, _) = await ExchangeAsync(_computer.Host, _computer.Port, _clientCert, _computer.ServerThumbprint, request, timeoutMs, ct);
        return response;
    }

    /// <summary>
    /// Pairs with a computer that shows a pairing code (J-PAKE, see <see cref="Pairing"/>). Returns the computer to
    /// remember, with the certificate it showed, after both sides have proved they used the same code.
    /// </summary>
    public static async Task<KnownComputer> PairAsync(string host, int port, string code, string displayName,
        X509Certificate2 clientCert, CancellationToken ct = default)
    {
        if (!Pairing.IsWellFormed(code)) throw new ArgumentException("The pairing code has 6 digits, e.g. 482 913.");
        var clientThumb = Identity.Thumbprint(clientCert);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(45000);
        try
        {
            var (tcp, ssl, serverThumb) = await ConnectAsync(host, port, clientCert, expectedThumbprint: null, 15000, timeout.Token);
            using (tcp)
            await using (ssl)
            {
                var me = Pairing.NewParticipant("client", clientThumb, code);
                await LineIO.WriteJsonAsync(ssl, new ControlRequest
                {
                    Command = "pair-pake", ComputerName = Environment.MachineName, Version = RemoteListener.Version,
                    Pake1 = PakeRound1.From(me.CreateRound1PayloadToSend()),
                }, timeout.Token);
                var first = await LineIO.ReadJsonAsync<ControlResponse>(ssl, LineIO.MaxResponseBytes, timeout.Token)
                            ?? throw new IOException("The other computer closed the connection without an answer.");
                if (!first.Ok)
                {
                    // MaxaRemote 0.2 and older answer "pair-pake" without a version: say so plainly.
                    if (string.IsNullOrEmpty(first.Version)) throw new InvalidOperationException(Versions.MismatchMessage(null, RemoteListener.Version));
                    throw new InvalidOperationException(first.Message.Length > 0 ? first.Message : "Pairing was refused.");
                }

                PakeRound3 round3;
                Org.BouncyCastle.Math.BigInteger key;
                try
                {
                    if (first.Pake1 is null || first.Pake2 is null || first.Pake1.Id != Pairing.ParticipantId("server", serverThumb))
                        throw new Org.BouncyCastle.Crypto.CryptoException("not the computer of this connection");
                    me.ValidateRound1PayloadReceived(first.Pake1.ToPayload());
                    var round2 = PakeRound2.From(me.CreateRound2PayloadToSend());
                    me.ValidateRound2PayloadReceived(first.Pake2.ToPayload());
                    key = me.CalculateKeyingMaterial();
                    round3 = PakeRound3.From(me.CreateRound3PayloadToSend(key));
                    await LineIO.WriteJsonAsync(ssl, new ControlRequest { Command = "pair-pake", Pake2 = round2, Pake3 = round3 }, timeout.Token);
                }
                catch (Org.BouncyCastle.Crypto.CryptoException)
                {
                    throw new InvalidOperationException("The other computer could not prove that it knows the code. Nothing was saved – check the address and try again.");
                }

                var last = await LineIO.ReadJsonAsync<ControlResponse>(ssl, LineIO.MaxResponseBytes, timeout.Token)
                           ?? throw new IOException("The other computer closed the connection without an answer.");
                if (!last.Ok) throw new InvalidOperationException(last.Message.Length > 0 ? last.Message : "Pairing was refused.");
                try
                {
                    if (last.Pake3 is null) throw new Org.BouncyCastle.Crypto.CryptoException("no proof");
                    me.ValidateRound3PayloadReceived(last.Pake3.ToPayload(), key);
                }
                catch (Org.BouncyCastle.Crypto.CryptoException)
                {
                    throw new InvalidOperationException("The other computer could not prove that it knows the code. Nothing was saved – check the address and try again.");
                }

                return new KnownComputer
                {
                    Name = string.IsNullOrWhiteSpace(displayName) ? (last.MachineName.Length > 0 ? last.MachineName : host) : displayName.Trim(),
                    Host = host.Trim(),
                    Port = port,
                    ServerThumbprint = serverThumb,
                    PairedUtc = DateTime.UtcNow,
                };
            }
        }
        catch (AuthenticationException ex)
        {
            throw new IOException("The secure connection could not be set up: " + ex.Message, ex);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"No answer from {host}:{port}. Is the computer on, is access switched on there (MaxaRemote → \"Access to this computer…\"), and are you in the same network or VPN?");
        }
    }

    private static async Task<(ControlResponse Response, string ServerThumbprint)> ExchangeAsync(
        string host, int port, X509Certificate2 clientCert, string? expectedThumbprint, ControlRequest? request,
        int timeoutMs, CancellationToken ct, Func<string, ControlRequest>? buildRequest = null)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutMs);
        try
        {
            var (tcp, ssl, seen) = await ConnectAsync(host, port, clientCert, expectedThumbprint, timeoutMs, timeout.Token);
            using (tcp)
            await using (ssl)
            {
                var toSend = buildRequest is not null ? buildRequest(seen) : request!;
                toSend.Version ??= RemoteListener.Version;
                await LineIO.WriteJsonAsync(ssl, toSend, timeout.Token);
                var response = await LineIO.ReadJsonAsync<ControlResponse>(ssl, LineIO.MaxResponseBytes, timeout.Token)
                               ?? throw new IOException("The other computer closed the connection without an answer.");
                return (response, seen);
            }
        }
        catch (AuthenticationException ex)
        {
            throw new IOException(expectedThumbprint is null
                ? "The secure connection could not be set up: " + ex.Message
                : "The other computer showed a different certificate than at pairing. If MaxaRemote was reinstalled there, remove the computer and pair it again.", ex);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"No answer from {host}:{port}. Is the computer on, is access switched on there (MaxaRemote → \"Access to this computer…\"), and are you in the same network or VPN?");
        }
    }

    /// <summary>
    /// A TLS connection to the paired computer that stays open (remote desktop).
    /// The caller owns the returned objects.
    /// </summary>
    public async Task<(TcpClient Tcp, SslStream Ssl)> OpenAsync(int timeoutMs, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(timeoutMs);
        try
        {
            var (tcp, ssl, _) = await ConnectAsync(_computer.Host, _computer.Port, _clientCert, _computer.ServerThumbprint, timeoutMs, timeout.Token);
            return (tcp, ssl);
        }
        catch (AuthenticationException ex)
        {
            throw new IOException("The other computer showed a different certificate than at pairing. If MaxaRemote was reinstalled there, remove the computer and pair it again.", ex);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"No answer from {_computer.Host}:{_computer.Port}. Is the computer on, is access switched on there (MaxaRemote → \"Access to this computer…\"), and are you in the same network or VPN?");
        }
    }

    private static async Task<(TcpClient Tcp, SslStream Ssl, string ServerThumbprint)> ConnectAsync(
        string host, int port, X509Certificate2 clientCert, string? expectedThumbprint, int timeoutMs, CancellationToken ct)
    {
        var tcp = new TcpClient(System.Net.Sockets.AddressFamily.InterNetworkV6) { Client = { DualMode = true }, NoDelay = true };
        try
        {
            using (var connect = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                connect.CancelAfter(Math.Min(timeoutMs, 8000));
                await tcp.ConnectAsync(host, port, connect.Token);
            }

            string? seen = null;
            var ssl = new SslStream(tcp.GetStream(), leaveInnerStreamOpen: false);
            try
            {
                await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                {
                    TargetHost = "MaxaRemote",
                    ClientCertificates = new X509CertificateCollection { clientCert },
                    LocalCertificateSelectionCallback = (_, _, _, _, _) => clientCert,
                    EnabledSslProtocols = SslProtocols.Tls12 | SslProtocols.Tls13,
                    CertificateRevocationCheckMode = X509RevocationMode.NoCheck,
                    RemoteCertificateValidationCallback = (_, cert, _, _) =>
                    {
                        if (cert is null) return false;
                        seen = Identity.Thumbprint(cert);
                        // Pairing: any certificate for now – the code proofs decide. Afterwards only the remembered one.
                        return expectedThumbprint is null || string.Equals(seen, expectedThumbprint, StringComparison.OrdinalIgnoreCase);
                    },
                }, ct);
            }
            catch
            {
                await ssl.DisposeAsync();
                throw;
            }
            return (tcp, ssl, seen!);
        }
        catch
        {
            tcp.Dispose();
            throw;
        }
    }
}

/// <summary>The window's own certificate and list of managed computers, for the logged-in user.</summary>
public static class ClientStore
{
    /// <summary>Overridable for tests.</summary>
    public static string Directory { get; set; } =
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MaxaRemote");

    public static string ComputersFile => System.IO.Path.Combine(Directory, "computers.json");
    public static string CertificateFile => System.IO.Path.Combine(Directory, "client-identity.bin");

    private static X509Certificate2? _cert;

    public static X509Certificate2 Certificate =>
        _cert ??= Identity.LoadOrCreate(CertificateFile, $"MaxaRemote viewer {Environment.MachineName}", machineScope: false);

    public static KnownComputerList Load() => JsonStore.LoadOrNew<KnownComputerList>(ComputersFile);

    public static void Save(KnownComputerList list) => JsonStore.Save(ComputersFile, list);
}
