using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO.Pipes;
using MaxaRemote.Core.Remote;

namespace MaxaRemote.Screen;

/// <summary>A picture of the whole screen (all monitors), with the mouse pointer drawn in.</summary>
internal sealed unsafe class ScreenCapturer : IDisposable
{
    private IntPtr _memDc, _bitmap, _oldBitmap, _bits;

    public int Left { get; private set; }
    public int Top { get; private set; }
    public int Width { get; private set; }
    public int Height { get; private set; }

    /// <summary>
    /// Follows a change of resolution, monitors or the chosen monitor (<paramref name="area"/>; null: all monitors).
    /// True when the picture must start again (other size or another part of the screen).
    /// </summary>
    public bool Prepare(Rectangle? area = null)
    {
        var a = area ?? VirtualScreen();
        var w = Math.Max(1, a.Width);
        var h = Math.Max(1, a.Height);
        var moved = a.Left != Left || a.Top != Top;
        Left = a.Left;
        Top = a.Top;
        if (w == Width && h == Height && _bitmap != IntPtr.Zero) return moved;
        Release();
        Width = w;
        Height = h;
        var screen = Native.GetDC(IntPtr.Zero);
        _memDc = Native.CreateCompatibleDC(screen);
        Native.ReleaseDC(IntPtr.Zero, screen);
        var bmi = new Native.BITMAPINFO
        {
            biSize = 40, biWidth = w, biHeight = -h, // top-down rows
            biPlanes = 1, biBitCount = 32,
        };
        _bitmap = Native.CreateDIBSection(_memDc, ref bmi, 0, out _bits, IntPtr.Zero, 0);
        if (_bitmap == IntPtr.Zero) throw new InvalidOperationException("No memory for a picture of the screen.");
        _oldBitmap = Native.SelectObject(_memDc, _bitmap);
        return true;
    }

    /// <summary>All monitors together, in real pixels.</summary>
    public static Rectangle VirtualScreen() => new(
        Native.GetSystemMetrics(Native.SM_XVIRTUALSCREEN), Native.GetSystemMetrics(Native.SM_YVIRTUALSCREEN),
        Math.Max(1, Native.GetSystemMetrics(Native.SM_CXVIRTUALSCREEN)), Math.Max(1, Native.GetSystemMetrics(Native.SM_CYVIRTUALSCREEN)));

    public ReadOnlySpan<byte> Pixels => new((void*)_bits, Width * Height * 4);

    public IntPtr Bits => _bits;

    public int Stride => Width * 4;

    public bool Capture()
    {
        var screen = Native.GetDC(IntPtr.Zero);
        if (screen == IntPtr.Zero) return false;
        try
        {
            if (!Native.BitBlt(_memDc, 0, 0, Width, Height, screen, Left, Top, Native.SRCCOPY)) return false;
        }
        finally
        {
            Native.ReleaseDC(IntPtr.Zero, screen);
        }
        DrawCursor();
        return true;
    }

    private void DrawCursor()
    {
        var info = new Native.CURSORINFO { cbSize = sizeof(Native.CURSORINFO) };
        if (!Native.GetCursorInfo(ref info) || (info.flags & Native.CURSOR_SHOWING) == 0 || info.hCursor == IntPtr.Zero) return;
        var hx = 0;
        var hy = 0;
        if (Native.GetIconInfo(info.hCursor, out var icon))
        {
            hx = icon.xHotspot;
            hy = icon.yHotspot;
            if (icon.hbmMask != IntPtr.Zero) Native.DeleteObject(icon.hbmMask);
            if (icon.hbmColor != IntPtr.Zero) Native.DeleteObject(icon.hbmColor);
        }
        Native.DrawIconEx(_memDc, info.pt.X - Left - hx, info.pt.Y - Top - hy, info.hCursor, 0, 0, 0, IntPtr.Zero, Native.DI_NORMAL);
    }

    private void Release()
    {
        if (_memDc != IntPtr.Zero)
        {
            Native.SelectObject(_memDc, _oldBitmap);
            Native.DeleteDC(_memDc);
        }
        if (_bitmap != IntPtr.Zero) Native.DeleteObject(_bitmap);
        _memDc = _bitmap = _oldBitmap = _bits = IntPtr.Zero;
        Width = Height = 0;
    }

    public void Dispose() => Release();
}

/// <summary>
/// One remote desktop session over the pipe to the service: pictures out (only the changed parts,
/// the next one after the window has drawn the last), mouse and keys in.
/// </summary>
internal sealed class ScreenSession
{
    private readonly Stream _pipe;
    private readonly object _writeLock = new();
    private readonly AutoResetEvent _ack = new(false);
    private readonly BlockingCollection<object> _input = new();
    private readonly CancellationTokenSource _stop = new();
    private static readonly ImageCodecInfo Jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.FormatID == ImageFormat.Jpeg.Guid);

    // Screen position of the last picture, for the mouse.
    private volatile int _left, _top, _width = 1, _height = 1;

    // The monitor that is shown: its number in the list, or -1 for all (from 0.3.0; older windows get all).
    private volatile int _monitor = -2; // -2: not chosen yet – the main monitor when there is more than one
    private volatile bool _monitorChanged;
    private readonly MaxaRemote.Core.Remote.FileReceiver _files = new(UserFolders.Desktop);

    // Ctrl+Alt+Del goes through the service (Windows takes it only from a service); null: an old service.
    private readonly string? _sasPipeName;
    private NamedPipeClientStream? _sasPipe;

    public ScreenSession(Stream pipe, string? sasPipeName = null)
    {
        _pipe = pipe;
        _sasPipeName = sasPipeName;
    }

    /// <summary>Asks the service for Ctrl+Alt+Del; without the service's pipe, tries it here (works only where allowed).</summary>
    private void SendCtrlAltDel()
    {
        if (_sasPipeName is not null)
        {
            try
            {
                if (_sasPipe is not { IsConnected: true })
                {
                    _sasPipe?.Dispose();
                    _sasPipe = new NamedPipeClientStream(".", _sasPipeName, PipeDirection.Out);
                    _sasPipe.Connect(2000);
                }
                _sasPipe.Write(new byte[] { 1 });
                _sasPipe.Flush();
                return;
            }
            catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
            {
                _sasPipe?.Dispose();
                _sasPipe = null;
            }
        }
        try { Native.SendSAS(false); } catch { /* not allowed by policy or no sas.dll */ }
    }

    public long Quality { get; set; } = 70;

    public event Action? Ended;

    /// <summary>Text copied on the managing computer, to put on this computer's clipboard.</summary>
    public event Action<string>? ClipboardReceived;

    /// <summary>"Get files" from the managing computer: show the window to choose files (on the bar's thread).</summary>
    public event Action? FilePickRequested;

    /// <summary>Sends files chosen here to the managing computer (not on the caller's thread).</summary>
    public void SendFiles(IEnumerable<string> paths)
    {
        var list = paths.ToList();
        ThreadPool.QueueUserWorkItem(async _ =>
        {
            foreach (var path in list)
            {
                try
                {
                    await MaxaRemote.Core.Remote.FileSender.SendAsync(path, (kind, payload) => { Send(kind, payload); return Task.CompletedTask; }, null, _stop.Token);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException or OperationCanceledException)
                {
                    try { Send(DesktopFrame.FileResult, DesktopProtocol.Json(new MaxaRemote.Core.Remote.FileResultInfo { Name = Path.GetFileName(path), Text = ex.Message })); }
                    catch { return; }
                }
            }
        });
    }

    /// <summary>Text copied on this computer goes to the managing computer (not on the caller's thread).</summary>
    public void SendClipboard(string text)
    {
        var payload = DesktopProtocol.Clipboard(text);
        if (payload is null || _stop.IsCancellationRequested) return;
        ThreadPool.QueueUserWorkItem(_ =>
        {
            try { Send(DesktopFrame.Clipboard, payload); }
            catch (Exception ex) when (ex is IOException or ObjectDisposedException) { /* session ended */ }
        });
    }

    public void Start()
    {
        new Thread(ReadLoop) { IsBackground = true, Name = "read" }.Start();
        new Thread(InputLoop) { IsBackground = true, Name = "input" }.Start();
        new Thread(PictureLoop) { IsBackground = true, Name = "pictures" }.Start();
    }

    public void Stop()
    {
        if (_stop.IsCancellationRequested) return;
        _stop.Cancel();
        _ack.Set();
        _input.CompleteAdding();
        try { _pipe.Dispose(); } catch { /* closed */ }
        try { lock (_files) _files.Dispose(); } catch { /* best effort */ }
        Ended?.Invoke();
    }

    private void Send(DesktopFrame kind, byte[] payload)
    {
        lock (_writeLock) DesktopProtocol.Write(_pipe, kind, payload);
    }

    // ---------- pictures ----------

    private void PictureLoop()
    {
        try
        {
            var desktop = new InputDesktop();
            using var capturer = new ScreenCapturer();
            byte[] previous = Array.Empty<byte>();
            uint frame = 0;
            var clock = Stopwatch.StartNew();
            string sentMonitors = "";
            long monitorsCheckedAt = -10_000;
            List<Rectangle> monitors = new();
            MonitorList? pendingMonitors = null; // sent after the Hello: the window expects the Hello first
            while (!_stop.IsCancellationRequested)
            {
                var started = clock.ElapsedMilliseconds;
                desktop.Follow();
                // The monitors: looked at once a second; the window is told when they or the choice change.
                if (started - monitorsCheckedAt >= 1000 || _monitorChanged)
                {
                    monitorsCheckedAt = started;
                    _monitorChanged = false;
                    var screens = System.Windows.Forms.Screen.AllScreens
                        .OrderByDescending(x => x.Primary).ThenBy(x => x.Bounds.X).ThenBy(x => x.Bounds.Y).ToList();
                    monitors = screens.Select(x => x.Bounds).ToList();
                    if (_monitor == -2) _monitor = screens.Count > 1 ? 0 : -1;
                    if (_monitor >= monitors.Count) _monitor = -1;
                    var list = new MonitorList
                    {
                        Selected = _monitor,
                        Monitors = screens.Select(x => new MonitorInfo { X = x.Bounds.X, Y = x.Bounds.Y, Width = x.Bounds.Width, Height = x.Bounds.Height, Primary = x.Primary }).ToList(),
                    };
                    var json = System.Text.Json.JsonSerializer.Serialize(list);
                    if (json != sentMonitors)
                    {
                        sentMonitors = json;
                        pendingMonitors = list;
                    }
                }
                var monitor = _monitor;
                Rectangle? area = monitor >= 0 && monitor < monitors.Count ? monitors[monitor] : null;
                if (capturer.Prepare(area))
                {
                    previous = Array.Empty<byte>();
                    Send(DesktopFrame.Hello, DesktopProtocol.Hello(capturer.Width, capturer.Height));
                }
                if (pendingMonitors is not null)
                {
                    Send(DesktopFrame.Monitors, DesktopProtocol.Json(pendingMonitors));
                    pendingMonitors = null;
                }
                _left = capturer.Left; _top = capturer.Top; _width = capturer.Width; _height = capturer.Height;

                if (!capturer.Capture())
                {
                    // The desktop changed under us (lock screen, UAC): try again on the new one.
                    Thread.Sleep(100);
                    continue;
                }
                var pixels = capturer.Pixels;
                var changed = TileDiff.Changed(previous, pixels, capturer.Width, capturer.Height);
                if (changed.Count > 0)
                {
                    var tiles = changed.Select(r => new DesktopTile(r.X, r.Y, r.Width, r.Height, Encode(capturer, r))).ToList();
                    if (previous.Length != pixels.Length) previous = new byte[pixels.Length];
                    pixels.CopyTo(previous);
                    frame++;
                    Send(DesktopFrame.Tiles, DesktopProtocol.Tiles(frame, tiles));
                    // The next picture only after the window has drawn this one: no queue builds up on a slow line.
                    while (!_ack.WaitOne(1000) && !_stop.IsCancellationRequested) { }
                }
                // At most about 25 pictures a second; when nothing changes, look 20 times a second.
                var wait = (changed.Count > 0 ? 40 : 50) - (int)(clock.ElapsedMilliseconds - started);
                if (wait > 0) Thread.Sleep(wait);
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            TrySendError(ex.Message);
        }
        finally
        {
            Stop();
        }
    }

    private byte[] Encode(ScreenCapturer capturer, TileRect r)
    {
        var start = capturer.Bits + r.Y * capturer.Stride + r.X * 4;
        using var bmp = new Bitmap(r.Width, r.Height, capturer.Stride, PixelFormat.Format32bppRgb, start);
        using var ms = new MemoryStream();
        using var parameters = new EncoderParameters(1);
        parameters.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, Quality);
        bmp.Save(ms, Jpeg, parameters);
        return ms.ToArray();
    }

    private void TrySendError(string message)
    {
        try { Send(DesktopFrame.Error, DesktopProtocol.Error(message)); } catch { /* pipe gone */ }
    }

    // ---------- from the window ----------

    private void ReadLoop()
    {
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var msg = DesktopProtocol.Read(_pipe);
                if (msg is null) break;
                var (kind, payload) = msg.Value;
                switch (kind)
                {
                    case DesktopFrame.Ack: _ack.Set(); break;
                    case DesktopFrame.Mouse: _input.TryAdd(DesktopProtocol.ReadMouse(payload)); break;
                    case DesktopFrame.Key: _input.TryAdd(DesktopProtocol.ReadKey(payload)); break;
                    case DesktopFrame.CtrlAltDel: _input.TryAdd("sas"); break;
                    case DesktopFrame.Clipboard: ClipboardReceived?.Invoke(DesktopProtocol.ReadClipboard(payload)); break;
                    case DesktopFrame.SelectMonitor:
                        _monitor = Math.Max(-1, DesktopProtocol.ReadInt(payload));
                        _monitorChanged = true;
                        break;
                    case DesktopFrame.FilePick: FilePickRequested?.Invoke(); break;
                    case DesktopFrame.FileStart:
                    {
                        var info = DesktopProtocol.ReadJson<MaxaRemote.Core.Remote.FileStartInfo>(payload);
                        string? error;
                        lock (_files) error = _files.Start(info);
                        if (error is not null) Send(DesktopFrame.FileResult, DesktopProtocol.Json(new MaxaRemote.Core.Remote.FileResultInfo { Id = info.Id, Name = info.Name, Text = error }));
                        break;
                    }
                    case DesktopFrame.FileData:
                    {
                        var (id, data) = DesktopProtocol.ReadFileData(payload);
                        lock (_files) _files.Data(id, data.Span);
                        break;
                    }
                    case DesktopFrame.FileEnd:
                    {
                        MaxaRemote.Core.Remote.FileResultInfo result;
                        lock (_files) result = _files.End(DesktopProtocol.ReadFileId(payload));
                        Send(DesktopFrame.FileResult, DesktopProtocol.Json(result));
                        break;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidDataException)
        {
            // the window or the service closed the connection
        }
        finally
        {
            Stop();
        }
    }

    private void InputLoop()
    {
        var desktop = new InputDesktop();
        var size = System.Runtime.InteropServices.Marshal.SizeOf<Native.INPUT>();
        try
        {
            foreach (var item in _input.GetConsumingEnumerable(_stop.Token))
            {
                desktop.Follow();
                switch (item)
                {
                    case MouseEvent m:
                        var inputs = MouseInputs(m);
                        Native.SendInput((uint)inputs.Length, inputs, size);
                        break;
                    case KeyEvent k: Native.SendInput(1, new[] { KeyInput(k) }, size); break;
                    case "sas": SendCtrlAltDel(); break;
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private Native.INPUT[] MouseInputs(MouseEvent m)
    {
        // Absolute position over all monitors: 0..65535 of the whole (virtual) screen.
        // The picture may be one monitor only: its pixel (x, y) is (left + x, top + y) on the whole screen.
        var all = ScreenCapturer.VirtualScreen();
        var vx = _left + Math.Clamp(m.X, 0, Math.Max(0, _width - 1)) - all.Left;
        var vy = _top + Math.Clamp(m.Y, 0, Math.Max(0, _height - 1)) - all.Top;
        var nx = (int)Math.Clamp(vx * 65535L / Math.Max(1, all.Width - 1), 0, 65535);
        var ny = (int)Math.Clamp(vy * 65535L / Math.Max(1, all.Height - 1), 0, 65535);
        var move = Mouse(Native.MOUSEEVENTF_MOVE | Native.MOUSEEVENTF_ABSOLUTE | Native.MOUSEEVENTF_VIRTUALDESK, nx, ny, 0);
        uint flags = (m.Action, m.Button) switch
        {
            (MouseAction.Down, MouseButton.Left) => Native.MOUSEEVENTF_LEFTDOWN,
            (MouseAction.Up, MouseButton.Left) => Native.MOUSEEVENTF_LEFTUP,
            (MouseAction.Down, MouseButton.Right) => Native.MOUSEEVENTF_RIGHTDOWN,
            (MouseAction.Up, MouseButton.Right) => Native.MOUSEEVENTF_RIGHTUP,
            (MouseAction.Down, MouseButton.Middle) => Native.MOUSEEVENTF_MIDDLEDOWN,
            (MouseAction.Up, MouseButton.Middle) => Native.MOUSEEVENTF_MIDDLEUP,
            (MouseAction.Wheel, _) => Native.MOUSEEVENTF_WHEEL,
            (MouseAction.HWheel, _) => Native.MOUSEEVENTF_HWHEEL,
            _ => 0,
        };
        return flags == 0 ? new[] { move } : new[] { move, Mouse(flags, 0, 0, m.Delta) };
    }

    private static Native.INPUT Mouse(uint flags, int x, int y, int data) => new()
    {
        type = Native.INPUT_MOUSE,
        u = new Native.InputUnion { mi = new Native.MOUSEINPUT { dx = x, dy = y, mouseData = data, dwFlags = flags } },
    };

    private static Native.INPUT KeyInput(KeyEvent k)
    {
        if (k.IsCharacter)
            return new Native.INPUT
            {
                type = Native.INPUT_KEYBOARD,
                u = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = 0, wScan = (ushort)k.ScanCode, dwFlags = Native.KEYEVENTF_UNICODE | (k.Up ? Native.KEYEVENTF_KEYUP : 0) } },
            };
        var scan = k.ScanCode != 0 ? (ushort)k.ScanCode : (ushort)Native.MapVirtualKey((uint)k.VirtualKey, 0);
        uint flags = 0;
        if (k.Extended) flags |= Native.KEYEVENTF_EXTENDEDKEY;
        if (k.Up) flags |= Native.KEYEVENTF_KEYUP;
        return new Native.INPUT
        {
            type = Native.INPUT_KEYBOARD,
            u = new Native.InputUnion { ki = new Native.KEYBDINPUT { wVk = (ushort)k.VirtualKey, wScan = scan, dwFlags = flags } },
        };
    }
}
