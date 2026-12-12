using System.Buffers.Binary;
using System.Text;

namespace MaxaRemote.Core.Remote;

/// <summary>The kinds of messages of a remote desktop session.</summary>
public enum DesktopFrame : byte
{
    // managed computer → window
    Hello = 1,   // size of the screen; sent again when it changes
    Tiles = 2,   // changed parts of the screen as JPEG pictures
    Error = 3,   // why the session cannot go on (text)

    // window → managed computer
    Ack = 10,    // the window has drawn a picture: the next one may come
    Mouse = 11,
    Key = 12,
    CtrlAltDel = 13,

    // both ways
    Clipboard = 20, // text copied on one computer, to paste on the other (UTF-8)
}

public enum MouseAction : byte { Move = 0, Down = 1, Up = 2, Wheel = 3, HWheel = 4 }

public enum MouseButton : byte { Left = 0, Right = 1, Middle = 2 }

/// <summary>A changed part of the screen.</summary>
public sealed record DesktopTile(int X, int Y, int Width, int Height, byte[] Jpeg);

public sealed record MouseEvent(MouseAction Action, int X, int Y, MouseButton Button = MouseButton.Left, int Delta = 0);

public sealed record KeyEvent(int VirtualKey, int ScanCode, bool Up, bool Extended);

/// <summary>
/// The remote desktop runs over the TLS connection of remote access: after the request
/// {"Command":"desktop"} both sides send frames: 1 byte kind, 4 bytes length (little endian), the content.
/// </summary>
public static class DesktopProtocol
{
    public const string Command = "desktop";
    public const int MaxFrameBytes = 64 * 1024 * 1024;

    // ---------- frames ----------

    public static void Write(Stream stream, DesktopFrame kind, ReadOnlySpan<byte> payload)
    {
        Span<byte> head = stackalloc byte[5];
        head[0] = (byte)kind;
        BinaryPrimitives.WriteInt32LittleEndian(head[1..], payload.Length);
        stream.Write(head);
        stream.Write(payload);
        stream.Flush();
    }

    public static async Task WriteAsync(Stream stream, DesktopFrame kind, ReadOnlyMemory<byte> payload, CancellationToken ct)
    {
        var head = new byte[5];
        head[0] = (byte)kind;
        BinaryPrimitives.WriteInt32LittleEndian(head.AsSpan(1), payload.Length);
        await stream.WriteAsync(head, ct);
        await stream.WriteAsync(payload, ct);
        await stream.FlushAsync(ct);
    }

    /// <returns>Null when the other side closed the connection between frames.</returns>
    public static (DesktopFrame Kind, byte[] Payload)? Read(Stream stream)
    {
        var head = new byte[5];
        if (!ReadExactly(stream, head, allowEnd: true)) return null;
        var length = CheckLength(head);
        var payload = new byte[length];
        ReadExactly(stream, payload, allowEnd: false);
        return ((DesktopFrame)head[0], payload);
    }

    public static async Task<(DesktopFrame Kind, byte[] Payload)?> ReadAsync(Stream stream, CancellationToken ct)
    {
        var head = new byte[5];
        if (!await ReadExactlyAsync(stream, head, allowEnd: true, ct)) return null;
        var length = CheckLength(head);
        var payload = new byte[length];
        await ReadExactlyAsync(stream, payload, allowEnd: false, ct);
        return ((DesktopFrame)head[0], payload);
    }

    private static int CheckLength(byte[] head)
    {
        var length = BinaryPrimitives.ReadInt32LittleEndian(head.AsSpan(1));
        if (length < 0 || length > MaxFrameBytes) throw new InvalidDataException("Remote desktop: a message is too long.");
        return length;
    }

    private static bool ReadExactly(Stream stream, byte[] buffer, bool allowEnd)
    {
        var done = 0;
        while (done < buffer.Length)
        {
            var n = stream.Read(buffer, done, buffer.Length - done);
            if (n == 0)
            {
                if (done == 0 && allowEnd) return false;
                throw new IOException("The remote desktop connection was closed in the middle of a message.");
            }
            done += n;
        }
        return true;
    }

    private static async Task<bool> ReadExactlyAsync(Stream stream, byte[] buffer, bool allowEnd, CancellationToken ct)
    {
        var done = 0;
        while (done < buffer.Length)
        {
            var n = await stream.ReadAsync(buffer.AsMemory(done), ct);
            if (n == 0)
            {
                if (done == 0 && allowEnd) return false;
                throw new IOException("The remote desktop connection was closed in the middle of a message.");
            }
            done += n;
        }
        return true;
    }

    // ---------- contents ----------

    public static byte[] Hello(int width, int height)
    {
        var b = new byte[8];
        BinaryPrimitives.WriteInt32LittleEndian(b, width);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), height);
        return b;
    }

    public static (int Width, int Height) ReadHello(byte[] p) =>
        (BinaryPrimitives.ReadInt32LittleEndian(p), BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(4)));

    public static byte[] Tiles(uint frame, IReadOnlyList<DesktopTile> tiles)
    {
        var size = 6 + tiles.Sum(t => 12 + t.Jpeg.Length);
        var b = new byte[size];
        var s = b.AsSpan();
        BinaryPrimitives.WriteUInt32LittleEndian(s, frame);
        BinaryPrimitives.WriteUInt16LittleEndian(s[4..], (ushort)tiles.Count);
        var at = 6;
        foreach (var t in tiles)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(s[at..], (ushort)t.X);
            BinaryPrimitives.WriteUInt16LittleEndian(s[(at + 2)..], (ushort)t.Y);
            BinaryPrimitives.WriteUInt16LittleEndian(s[(at + 4)..], (ushort)t.Width);
            BinaryPrimitives.WriteUInt16LittleEndian(s[(at + 6)..], (ushort)t.Height);
            BinaryPrimitives.WriteInt32LittleEndian(s[(at + 8)..], t.Jpeg.Length);
            t.Jpeg.CopyTo(s[(at + 12)..]);
            at += 12 + t.Jpeg.Length;
        }
        return b;
    }

    public static (uint Frame, List<DesktopTile> Tiles) ReadTiles(byte[] p)
    {
        var s = p.AsSpan();
        var frame = BinaryPrimitives.ReadUInt32LittleEndian(s);
        var count = BinaryPrimitives.ReadUInt16LittleEndian(s[4..]);
        var list = new List<DesktopTile>(count);
        var at = 6;
        for (var i = 0; i < count; i++)
        {
            var len = BinaryPrimitives.ReadInt32LittleEndian(s[(at + 8)..]);
            if (len < 0 || at + 12 + len > p.Length) throw new InvalidDataException("Remote desktop: a damaged picture.");
            list.Add(new DesktopTile(
                BinaryPrimitives.ReadUInt16LittleEndian(s[at..]),
                BinaryPrimitives.ReadUInt16LittleEndian(s[(at + 2)..]),
                BinaryPrimitives.ReadUInt16LittleEndian(s[(at + 4)..]),
                BinaryPrimitives.ReadUInt16LittleEndian(s[(at + 6)..]),
                s.Slice(at + 12, len).ToArray()));
            at += 12 + len;
        }
        return (frame, list);
    }

    public static byte[] Ack(uint frame)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, frame);
        return b;
    }

    public static uint ReadAck(byte[] p) => BinaryPrimitives.ReadUInt32LittleEndian(p);

    public static byte[] Mouse(MouseEvent m)
    {
        var b = new byte[12];
        b[0] = (byte)m.Action;
        b[1] = (byte)m.Button;
        BinaryPrimitives.WriteInt16LittleEndian(b.AsSpan(2), (short)Math.Clamp(m.Delta, short.MinValue, short.MaxValue));
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(4), m.X);
        BinaryPrimitives.WriteInt32LittleEndian(b.AsSpan(8), m.Y);
        return b;
    }

    public static MouseEvent ReadMouse(byte[] p) => new(
        (MouseAction)p[0],
        BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(4)),
        BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(8)),
        (MouseButton)p[1],
        BinaryPrimitives.ReadInt16LittleEndian(p.AsSpan(2)));

    public static byte[] Key(KeyEvent k)
    {
        var b = new byte[6];
        BinaryPrimitives.WriteUInt16LittleEndian(b, (ushort)k.VirtualKey);
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), (ushort)k.ScanCode);
        b[4] = (byte)((k.Up ? 1 : 0) | (k.Extended ? 2 : 0));
        return b;
    }

    public static KeyEvent ReadKey(byte[] p) => new(
        BinaryPrimitives.ReadUInt16LittleEndian(p),
        BinaryPrimitives.ReadUInt16LittleEndian(p.AsSpan(2)),
        (p[4] & 1) != 0,
        (p[4] & 2) != 0);

    public static byte[] Error(string message) => Encoding.UTF8.GetBytes(message);

    public static string ReadError(byte[] p) => Encoding.UTF8.GetString(p);

    /// <summary>Longer copied text is not passed on (a whole book is not pasted through a remote desktop).</summary>
    public const int MaxClipboardChars = 4 * 1024 * 1024;

    /// <summary>Null when the text is empty or too long to pass on.</summary>
    public static byte[]? Clipboard(string? text) =>
        string.IsNullOrEmpty(text) || text.Length > MaxClipboardChars ? null : Encoding.UTF8.GetBytes(text);

    public static string ReadClipboard(byte[] p) => Encoding.UTF8.GetString(p);
}

/// <summary>
/// Shared clipboard of a remote desktop session: remembers the last text that went either
/// way, so text that came from the other side is not sent back to it.
/// </summary>
public sealed class ClipboardSync
{
    private readonly object _lock = new();
    private string? _last;

    /// <summary>Text copied on this side: true when it is new and should go to the other side.</summary>
    public bool ShouldSend(string? text)
    {
        if (string.IsNullOrEmpty(text) || text.Length > DesktopProtocol.MaxClipboardChars) return false;
        lock (_lock)
        {
            if (text == _last) return false;
            _last = text;
            return true;
        }
    }

    /// <summary>Text that came from the other side and is put on this side's clipboard.</summary>
    public void Received(string text)
    {
        lock (_lock) _last = text;
    }
}

/// <summary>A rectangle of the screen, in pixels.</summary>
public readonly record struct TileRect(int X, int Y, int Width, int Height);

/// <summary>Finds the parts of the screen that changed since the last picture.</summary>
public static class TileDiff
{
    /// <summary>
    /// Compares two 32-bit pictures (4 bytes per pixel, rows one after the other) in squares of
    /// <paramref name="tile"/> pixels; changed squares next to each other in a row are joined.
    /// No previous picture: the whole screen.
    /// </summary>
    public static List<TileRect> Changed(ReadOnlySpan<byte> previous, ReadOnlySpan<byte> current, int width, int height, int tile = 128)
    {
        var result = new List<TileRect>();
        var stride = width * 4;
        var full = previous.Length != current.Length;
        for (var ty = 0; ty < height; ty += tile)
        {
            var th = Math.Min(tile, height - ty);
            var runStart = -1;
            for (var tx = 0; tx < width; tx += tile)
            {
                var tw = Math.Min(tile, width - tx);
                var changed = full || TileDiffers(previous, current, stride, tx, ty, tw, th);
                if (changed && runStart < 0) runStart = tx;
                if (!changed && runStart >= 0)
                {
                    result.Add(new TileRect(runStart, ty, tx - runStart, th));
                    runStart = -1;
                }
            }
            if (runStart >= 0) result.Add(new TileRect(runStart, ty, width - runStart, th));
        }
        return result;
    }

    private static bool TileDiffers(ReadOnlySpan<byte> a, ReadOnlySpan<byte> b, int stride, int x, int y, int w, int h)
    {
        for (var row = y; row < y + h; row++)
        {
            var start = row * stride + x * 4;
            if (!a.Slice(start, w * 4).SequenceEqual(b.Slice(start, w * 4))) return true;
        }
        return false;
    }
}
