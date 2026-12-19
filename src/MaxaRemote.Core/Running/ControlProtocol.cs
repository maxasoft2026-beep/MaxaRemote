using System.IO.Pipes;
using System.Text;
using System.Text.Json;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Remote;

namespace MaxaRemote.Core.Running;

/// <summary>
/// Messages between the window and the service: over the local pipe (settings of this computer) or over
/// TLS from a paired computer ("ping", "pair", "desktop"). One JSON line per request and one per response.
/// </summary>
public sealed class ControlRequest
{
    /// <summary>
    /// "ping", "pair-pake" (remote only, two requests on one connection), "desktop" (remote only, then frames),
    /// "remote-get", "remote-set", "remote-pair-start", "remote-pair-stop", "remote-remove-client",
    /// "connection-log", "update-now" (this computer only).
    /// </summary>
    public string Command { get; set; } = "ping";

    /// <summary>pair-pake, desktop: the name of the connecting computer.</summary>
    public string? ComputerName { get; set; }

    /// <summary>The MaxaRemote version of the computer that asks (from 0.3.0).</summary>
    public string? Version { get; set; }

    /// <summary>pair-pake: the J-PAKE messages of the computer that types the code (first request: 1; second: 2 and 3).</summary>
    public PakeRound1? Pake1 { get; set; }
    public PakeRound2? Pake2 { get; set; }
    public PakeRound3? Pake3 { get; set; }

    /// <summary>remote-set: switch access to this computer on or off and the TCP port.</summary>
    public bool? RemoteEnabled { get; set; }
    public int? RemotePort { get; set; }

    /// <summary>remote-remove-client: the paired computer to remove.</summary>
    public string? ClientThumbprint { get; set; }
}

public sealed class ControlResponse
{
    public bool Ok { get; set; }
    public string Message { get; set; } = "";

    public string Version { get; set; } = "";

    /// <summary>Name of the computer that answered.</summary>
    public string MachineName { get; set; } = "";

    /// <summary>pair-pake: the J-PAKE messages of the managed computer (first answer: 1 and 2; second: 3).</summary>
    public PakeRound1? Pake1 { get; set; }
    public PakeRound2? Pake2 { get; set; }
    public PakeRound3? Pake3 { get; set; }

    /// <summary>ping: the network cards of the computer that answered (MAC addresses), for "Wake up".</summary>
    public List<string>? Macs { get; set; }

    public RemoteInfo? Remote { get; set; }

    /// <summary>connection-log: the last connections to this computer, newest first.</summary>
    public List<ConnectionLogEntry>? Log { get; set; }
}

/// <summary>A way to reach a MaxaRemote service: the local pipe or a TLS connection to another computer.</summary>
public interface IControlChannel
{
    string DisplayName { get; }
    bool IsRemote { get; }
    Task<ControlResponse> SendAsync(ControlRequest request, int timeoutMs = 5000, CancellationToken ct = default);
}

/// <summary>The service on this computer, through the named pipe (administrators only).</summary>
public sealed class PipeChannel : IControlChannel
{
    public string DisplayName { get; init; } = Environment.MachineName;
    public bool IsRemote => false;

    public async Task<ControlResponse> SendAsync(ControlRequest request, int timeoutMs = 5000, CancellationToken ct = default)
    {
        using var pipe = new NamedPipeClientStream(".", AppPaths.PipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        await pipe.ConnectAsync(Math.Min(timeoutMs, 3000), ct);
        await LineIO.WriteJsonAsync(pipe, request, ct);
        return await LineIO.ReadJsonAsync<ControlResponse>(pipe, LineIO.MaxResponseBytes, ct)
               ?? throw new IOException("No answer from the MaxaRemote service.");
    }
}

/// <summary>One JSON object per line, with a size limit so a stranger cannot fill the memory.</summary>
public static class LineIO
{
    public const int MaxRequestBytes = 1024 * 1024;
    public const int MaxUnpairedRequestBytes = 64 * 1024;
    public const int MaxResponseBytes = 16 * 1024 * 1024;

    public static async Task WriteJsonAsync<T>(Stream stream, T value, CancellationToken ct)
    {
        var bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, JsonStore.CompactOptions) + "\n");
        await stream.WriteAsync(bytes, ct);
        await stream.FlushAsync(ct);
    }

    public static async Task<T?> ReadJsonAsync<T>(Stream stream, int maxBytes, CancellationToken ct) where T : class
    {
        var line = await ReadLineAsync(stream, maxBytes, ct);
        return line is null ? null : JsonSerializer.Deserialize<T>(line, JsonStore.Options);
    }

    /// <returns>The line without the newline, or null when the other side closed the connection first.</returns>
    /// <remarks>
    /// Reads byte by byte: after the "desktop" request the same connection carries frames,
    /// and nothing after the newline may be swallowed.
    /// </remarks>
    public static async Task<string?> ReadLineAsync(Stream stream, int maxBytes, CancellationToken ct)
    {
        using var buffer = new MemoryStream();
        var one = new byte[1];
        while (true)
        {
            var read = await stream.ReadAsync(one, ct);
            if (read == 0) return buffer.Length == 0 ? null : throw new IOException("The connection was closed in the middle of a message.");
            if (one[0] == (byte)'\n') return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
            if (buffer.Length + 1 > maxBytes) throw new InvalidDataException("The message is too long.");
            buffer.WriteByte(one[0]);
        }
    }
}
