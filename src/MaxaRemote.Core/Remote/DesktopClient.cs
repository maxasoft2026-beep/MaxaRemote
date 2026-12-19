using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Running;

namespace MaxaRemote.Core.Remote;

/// <summary>
/// The window's side of a remote desktop session: one TLS connection to a paired computer
/// that stays open. Pictures come in, mouse and keyboard go out.
/// </summary>
public sealed class DesktopClient : IAsyncDisposable
{
    private readonly TcpClient _tcp;
    private readonly SslStream _ssl;
    private readonly SemaphoreSlim _write = new(1, 1);

    private DesktopClient(TcpClient tcp, SslStream ssl, int width, int height)
    {
        _tcp = tcp;
        _ssl = ssl;
        Width = width;
        Height = height;
    }

    /// <summary>The size of the remote screen from the first message.</summary>
    public int Width { get; }
    public int Height { get; }

    /// <summary>Opens the session. Throws with a message for the user when the other computer refuses.</summary>
    public static async Task<DesktopClient> ConnectAsync(KnownComputer computer, X509Certificate2 clientCert, CancellationToken ct = default)
    {
        var (tcp, ssl) = await new RemoteChannel(computer, clientCert).OpenAsync(15000, ct);
        try
        {
            using var first = CancellationTokenSource.CreateLinkedTokenSource(ct);
            first.CancelAfter(TimeSpan.FromSeconds(30)); // the other side starts its screen helper first
            await LineIO.WriteJsonAsync(ssl, new ControlRequest { Command = DesktopProtocol.Command, ComputerName = Environment.MachineName, Version = RemoteListener.Version }, first.Token);

            // A refusal before the session (e.g. not paired) comes as one line of JSON instead of frames.
            var b = new byte[1];
            if (await ssl.ReadAsync(b, first.Token) == 0) throw new IOException("The other computer closed the connection.");
            if (b[0] == (byte)'{')
            {
                var rest = await ReadLineAfterAsync(ssl, first.Token);
                var answer = JsonSerializer.Deserialize<ControlResponse>("{" + rest, JsonStore.Options);
                throw new DesktopRefusedException(answer?.Message is { Length: > 0 } m ? m : "The other computer refused the connection.", tooOld: false);
            }

            var head = new byte[4];
            await ReadExactlyAsync(ssl, head, first.Token);
            var length = BitConverter.ToInt32(head);
            if (length < 0 || length > DesktopProtocol.MaxFrameBytes) throw new InvalidDataException("Remote desktop: a damaged message.");
            var payload = new byte[length];
            await ReadExactlyAsync(ssl, payload, first.Token);
            switch ((DesktopFrame)b[0])
            {
                case DesktopFrame.Hello:
                    var (w, h) = DesktopProtocol.ReadHello(payload);
                    return new DesktopClient(tcp, ssl, w, h);
                case DesktopFrame.Error:
                    throw new DesktopRefusedException(DesktopProtocol.ReadError(payload), tooOld: false);
                default:
                    throw new InvalidDataException("Remote desktop: an unexpected first message.");
            }
        }
        catch
        {
            await ssl.DisposeAsync();
            tcp.Dispose();
            throw;
        }
    }

    private static async Task<string> ReadLineAfterAsync(Stream s, CancellationToken ct)
    {
        // Byte by byte: it is one short line, and nothing after it may be swallowed.
        var bytes = new List<byte>();
        var one = new byte[1];
        while (bytes.Count < 64 * 1024)
        {
            if (await s.ReadAsync(one, ct) == 0) break;
            if (one[0] == (byte)'\n') break;
            bytes.Add(one[0]);
        }
        return Encoding.UTF8.GetString(bytes.ToArray());
    }

    private static async Task ReadExactlyAsync(Stream s, byte[] buffer, CancellationToken ct)
    {
        var done = 0;
        while (done < buffer.Length)
        {
            var n = await s.ReadAsync(buffer.AsMemory(done), ct);
            if (n == 0) throw new IOException("The other computer closed the connection.");
            done += n;
        }
    }

    /// <summary>The next message from the other computer; null when it ended the session.</summary>
    public Task<(DesktopFrame Kind, byte[] Payload)?> ReadAsync(CancellationToken ct) => DesktopProtocol.ReadAsync(_ssl, ct);

    public Task SendAckAsync(uint frame) => SendAsync(DesktopFrame.Ack, DesktopProtocol.Ack(frame));

    public Task SendMouseAsync(MouseEvent m) => SendAsync(DesktopFrame.Mouse, DesktopProtocol.Mouse(m));

    public Task SendKeyAsync(KeyEvent k) => SendAsync(DesktopFrame.Key, DesktopProtocol.Key(k));

    public Task SendCtrlAltDelAsync() => SendAsync(DesktopFrame.CtrlAltDel, Array.Empty<byte>());

    /// <summary>Text copied on this computer, to paste on the other one. Empty or too long: nothing sent.</summary>
    public Task SendClipboardAsync(string text) =>
        DesktopProtocol.Clipboard(text) is { } payload ? SendAsync(DesktopFrame.Clipboard, payload) : Task.CompletedTask;

    /// <summary>Show one monitor of the other computer (its number), or all of them (-1).</summary>
    public Task SendSelectMonitorAsync(int monitor) => SendAsync(DesktopFrame.SelectMonitor, DesktopProtocol.Int(monitor));

    /// <summary>"Get files": the other computer shows a window to choose files and sends them.</summary>
    public Task SendFilePickAsync() => SendAsync(DesktopFrame.FilePick, Array.Empty<byte>());

    public Task SendResultAsync(FileResultInfo result) => SendAsync(DesktopFrame.FileResult, DesktopProtocol.Json(result));

    /// <summary>Sends a file in pieces; <paramref name="progress"/> gets the bytes sent so far.</summary>
    public Task SendFileAsync(string path, Action<long>? progress, CancellationToken ct) =>
        FileSender.SendAsync(path, SendAsync, progress, ct);

    private async Task SendAsync(DesktopFrame kind, byte[] payload)
    {
        await _write.WaitAsync();
        try { await DesktopProtocol.WriteAsync(_ssl, kind, payload, CancellationToken.None); }
        finally { _write.Release(); }
    }

    public async ValueTask DisposeAsync()
    {
        try { await _ssl.DisposeAsync(); } catch { /* already closed */ }
        _tcp.Dispose();
    }
}

/// <summary>The other computer did not start the session; the message says why.</summary>
public sealed class DesktopRefusedException : Exception
{
    public DesktopRefusedException(string message, bool tooOld) : base(message) => TooOld = tooOld;

    /// <summary>The other computer has a MaxaRemote without remote desktop.</summary>
    public bool TooOld { get; }
}
