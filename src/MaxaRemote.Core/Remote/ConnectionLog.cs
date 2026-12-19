using System.Text;
using System.Text.Json;
using MaxaRemote.Core.Infrastructure;

namespace MaxaRemote.Core.Remote;

/// <summary>One line of the connection log of this computer.</summary>
public sealed class ConnectionLogEntry
{
    /// <summary>When it started (UTC).</summary>
    public DateTime StartUtc { get; set; }

    /// <summary>When a remote desktop session ended (UTC); null for a pairing or while the session is open.</summary>
    public DateTime? EndUtc { get; set; }

    /// <summary>"desktop", "paired", "wrong-code".</summary>
    public string Kind { get; set; } = "";

    /// <summary>The name the other computer gave, and its address.</summary>
    public string Computer { get; set; } = "";
    public string Address { get; set; } = "";
}

/// <summary>
/// Who connected to this computer and when (C:\ProgramData\MaxaRemote\connections.log, one JSON object per line).
/// Written only by the service; the last <see cref="Keep"/> entries are kept.
/// </summary>
public sealed class ConnectionLog
{
    public const int Keep = 1000;
    private readonly object _lock = new();
    private readonly string _file;

    public ConnectionLog(string file) => _file = file;

    public static ConnectionLog ForThisComputer() => new(Path.Combine(AppPaths.DataDirectory, "connections.log"));

    public void Add(ConnectionLogEntry entry)
    {
        lock (_lock)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_file)!);
                File.AppendAllText(_file, JsonSerializer.Serialize(entry, JsonStore.CompactOptions) + "\n", Encoding.UTF8);
                // Trimmed now and then, not on every line.
                if (new FileInfo(_file).Length > 400_000)
                {
                    var lines = File.ReadAllLines(_file, Encoding.UTF8);
                    if (lines.Length > Keep) File.WriteAllLines(_file, lines[^Keep..], Encoding.UTF8);
                }
            }
            catch (IOException) { /* a log must never stop a connection */ }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>A remote desktop session: logged at the start, and the end time is filled in when it ends.</summary>
    public void SessionEnded(ConnectionLogEntry entry)
    {
        entry.EndUtc = DateTime.UtcNow;
        Add(entry);
    }

    /// <summary>The newest entries first. A session that ended is shown once, with its end time.</summary>
    public List<ConnectionLogEntry> Read(int max = 300)
    {
        lock (_lock)
        {
            if (!File.Exists(_file)) return new List<ConnectionLogEntry>();
            var list = new List<ConnectionLogEntry>();
            foreach (var line in File.ReadAllLines(_file, Encoding.UTF8))
            {
                try { if (JsonSerializer.Deserialize<ConnectionLogEntry>(line, JsonStore.Options) is { } e) list.Add(e); }
                catch (JsonException) { /* a damaged line */ }
            }
            // A session is written twice (start, end): keep the line with the end.
            var ended = list.Where(e => e.Kind == "desktop" && e.EndUtc is not null)
                .Select(e => (e.StartUtc, e.Computer, e.Address)).ToHashSet();
            return list
                .Where(e => !(e.Kind == "desktop" && e.EndUtc is null && ended.Contains((e.StartUtc, e.Computer, e.Address))))
                .OrderByDescending(e => e.StartUtc)
                .Take(max)
                .ToList();
        }
    }
}
