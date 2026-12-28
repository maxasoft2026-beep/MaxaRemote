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
    Monitors = 4, // the monitors of the other computer and which one is shown (JSON), from 0.3.0

    // window → managed computer
    Ack = 10,    // the window has drawn a picture: the next one may come
    Mouse = 11,
    Key = 12,
    CtrlAltDel = 13,
    SelectMonitor = 14, // which monitor to show: its number, or -1 for all (from 0.3.0)
    FilePick = 15,      // "Get files": the other computer shows a window to choose files (from 0.3.0)

    // both ways
    Clipboard = 20, // text copied on one computer, to paste on the other (UTF-8)
    FileStart = 21, // a file comes: number, name and size (JSON), from 0.3.0
    FileData = 22,  // a piece of it: 4 bytes number, then the bytes
    FileEnd = 23,   // all of it was sent: 4 bytes number
    FileResult = 24, // the side that received it: saved where, or why not (JSON)
}

/// <summary>A monitor of the other computer, in its pixels (positions as Windows has them, all monitors together).</summary>
public sealed class MonitorInfo
{
    public int X { get; set; }
    public int Y { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public bool Primary { get; set; }
}

/// <summary>The monitors of the other computer and which one is shown (-1: all together).</summary>
public sealed class MonitorList
{
    public List<MonitorInfo> Monitors { get; set; } = new();
    public int Selected { get; set; } = -1;
}

public sealed class FileStartInfo
{
    public uint Id { get; set; }
    public string Name { get; set; } = "";
    public long Size { get; set; }
}

public sealed class FileResultInfo
{
    public uint Id { get; set; }
    public bool Ok { get; set; }
    public string Name { get; set; } = "";

    /// <summary>Where it was saved on the side that received it, or why it was not.</summary>
    public string Text { get; set; } = "";
}

public enum MouseAction : byte { Move = 0, Down = 1, Up = 2, Wheel = 3, HWheel = 4 }

public enum MouseButton : byte { Left = 0, Right = 1, Middle = 2 }

/// <summary>A changed part of the screen.</summary>
public sealed record DesktopTile(int X, int Y, int Width, int Height, byte[] Jpeg);

public sealed record MouseEvent(MouseAction Action, int X, int Y, MouseButton Button = MouseButton.Left, int Delta = 0);

public sealed record KeyEvent(int VirtualKey, int ScanCode, bool Up, bool Extended)
{
    /// <summary>VK_PACKET: not a key but a ready character (UTF-16), which is in <see cref="ScanCode"/>.</summary>
    public const int CharacterKey = 0xE7;

    /// <summary>
    /// A character from an on-screen keyboard, dictation or a password manager: these programs send
    /// letters, not keys, so the character is typed as it is, whatever the language of the other computer.
    /// </summary>
    public static KeyEvent Character(char c, bool up) => new(CharacterKey, c, up, false);

    public bool IsCharacter => VirtualKey == CharacterKey;
}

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

    // ---------- from 0.3.0: monitors and files ----------

    public static byte[] Json<T>(T value) => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(value, Infrastructure.JsonStore.CompactOptions);

    public static T ReadJson<T>(byte[] p) where T : new() =>
        System.Text.Json.JsonSerializer.Deserialize<T>(p, Infrastructure.JsonStore.Options) ?? new T();

    public static byte[] Int(int value)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteInt32LittleEndian(b, value);
        return b;
    }

    public static int ReadInt(byte[] p) => p.Length >= 4 ? BinaryPrimitives.ReadInt32LittleEndian(p) : -1;

    /// <summary>Pieces of a file: small enough that pictures and the mouse still get through in between.</summary>
    public const int FileChunkBytes = 128 * 1024;

    public static byte[] FileData(uint id, ReadOnlySpan<byte> data)
    {
        var b = new byte[4 + data.Length];
        BinaryPrimitives.WriteUInt32LittleEndian(b, id);
        data.CopyTo(b.AsSpan(4));
        return b;
    }

    public static (uint Id, ReadOnlyMemory<byte> Data) ReadFileData(byte[] p) =>
        (BinaryPrimitives.ReadUInt32LittleEndian(p), p.AsMemory(4));

    public static byte[] FileId(uint id)
    {
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, id);
        return b;
    }

    public static uint ReadFileId(byte[] p) => BinaryPrimitives.ReadUInt32LittleEndian(p);
}

/// <summary>
/// Files that come over a remote desktop session, written next to each other in one folder:
/// a name that is already there gets " (2)", " (3)" …; a half-received file is deleted.
/// </summary>
public sealed class FileReceiver : IDisposable
{
    private readonly Func<string> _folder;
    private readonly Dictionary<uint, (FileStream Stream, string Part, string Final, long Size, long Done, string Name)> _open = new();

    /// <param name="folder">Asked when the first file comes (e.g. the Desktop of the user who is signed in).</param>
    public FileReceiver(Func<string> folder) => _folder = folder;

    /// <summary>Only the name, never a path: "..\..\x" from the other side ends up as "x" in the folder.</summary>
    public static string SafeName(string name)
    {
        // Everything up to the last slash goes (not Path.GetFileName: "a:b" would be read as the drive a:).
        var n = name.Replace('/', '\\');
        n = n[(n.LastIndexOf('\\') + 1)..];
        foreach (var c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
        n = n.Trim().TrimEnd('.');
        return n.Length == 0 ? "file" : n.Length > 200 ? n[..200] : n;
    }

    public static string FreeName(string folder, string name)
    {
        var path = Path.Combine(folder, name);
        var stem = Path.GetFileNameWithoutExtension(name);
        var ext = Path.GetExtension(name);
        for (var i = 2; File.Exists(path) || Directory.Exists(path); i++) path = Path.Combine(folder, $"{stem} ({i}){ext}");
        return path;
    }

    /// <returns>Null when the file can be received; otherwise why not.</returns>
    public string? Start(FileStartInfo info)
    {
        try
        {
            var folder = _folder();
            Directory.CreateDirectory(folder);
            var final = FreeName(folder, SafeName(info.Name));
            var part = final + ".maxaremote-part";
            _open[info.Id] = (new FileStream(part, FileMode.Create, FileAccess.Write, FileShare.None), part, final, info.Size, 0, Path.GetFileName(final));
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ex.Message;
        }
    }

    public void Data(uint id, ReadOnlySpan<byte> data)
    {
        if (!_open.TryGetValue(id, out var f)) return;
        f.Stream.Write(data);
        f.Done += data.Length;
        _open[id] = f;
    }

    /// <summary>(done, size) of a file that is coming, for the progress.</summary>
    public (long Done, long Size, string Name)? Progress(uint id) => _open.TryGetValue(id, out var f) ? (f.Done, f.Size, f.Name) : null;

    public FileResultInfo End(uint id)
    {
        if (!_open.Remove(id, out var f)) return new FileResultInfo { Id = id, Text = "unknown file" };
        try
        {
            f.Stream.Dispose();
            if (f.Done != f.Size) { File.Delete(f.Part); return new FileResultInfo { Id = id, Name = f.Name, Text = "incomplete" }; }
            File.Move(f.Part, f.Final);
            return new FileResultInfo { Id = id, Ok = true, Name = f.Name, Text = f.Final };
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return new FileResultInfo { Id = id, Name = f.Name, Text = ex.Message };
        }
    }

    /// <summary>The session ended: files that did not come whole are deleted.</summary>
    public void Dispose()
    {
        foreach (var f in _open.Values)
        {
            try { f.Stream.Dispose(); File.Delete(f.Part); } catch { /* best effort */ }
        }
        _open.Clear();
    }
}

/// <summary>Sends files over the session in pieces, one after another.</summary>
public static class FileSender
{
    private static uint _next;

    public static uint NewId() => Interlocked.Increment(ref _next);

    /// <param name="send">Writes one frame (the caller keeps frames from mixing).</param>
    /// <param name="progress">Bytes sent so far.</param>
    public static async Task SendAsync(string path, Func<DesktopFrame, byte[], Task> send, Action<long>? progress, CancellationToken ct)
    {
        var id = NewId();
        var info = new FileInfo(path);
        await send(DesktopFrame.FileStart, DesktopProtocol.Json(new FileStartInfo { Id = id, Name = info.Name, Size = info.Length }));
        var buffer = new byte[DesktopProtocol.FileChunkBytes];
        long done = 0;
        await using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16, useAsync: true))
        {
            int n;
            while ((n = await f.ReadAsync(buffer, ct)) > 0)
            {
                await send(DesktopFrame.FileData, DesktopProtocol.FileData(id, buffer.AsSpan(0, n)));
                done += n;
                progress?.Invoke(done);
            }
        }
        await send(DesktopFrame.FileEnd, DesktopProtocol.FileId(id));
    }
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
