using System.IO;
using System.Reflection;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MaxaRemote.Core.Remote;
using MouseAction = MaxaRemote.Core.Remote.MouseAction;

namespace MaxaRemote.App;

/// <summary>
/// Remote desktop of a paired computer: its screen in a window, with mouse and keyboard.
/// The picture is scaled to the window; a click goes to the same place on the other screen.
/// </summary>
public sealed class DesktopWindow : Window
{
    private readonly KnownComputer _computer;
    private readonly X509Certificate2 _cert;
    private readonly Image _image = new() { Stretch = Stretch.Uniform, Focusable = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _overlay = new() { Foreground = Brushes.White, FontSize = 16, TextWrapping = TextWrapping.Wrap, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center, Margin = new Thickness(40) };
    private readonly TextBlock _status = new() { Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
    private readonly CancellationTokenSource _stop = new();
    private readonly HashSet<(int Vk, int Scan, bool Ext)> _pressed = new();
    private readonly DispatcherTimer _moveTimer = new() { Interval = TimeSpan.FromMilliseconds(15) };
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromSeconds(1) };

    private DesktopClient? _client;
    private readonly ClipboardSync _clipboard = new();

    private void SendLocalClipboard()
    {
        if (_client is null) return;
        string? text = null;
        for (var i = 0; i < 5 && text is null; i++)
        {
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(30); }
        }
        if (_clipboard.ShouldSend(text)) _ = Try(() => _client.SendClipboardAsync(text!));
    }

    private static void PutOnClipboard(string text)
    {
        for (var i = 0; i < 5; i++)
        {
            try { Clipboard.SetText(text); return; }
            catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(30); }
        }
    }
    private WriteableBitmap? _bitmap;
    private Point? _pendingMove;
    private Point _lastSent = new(-1, -1);
    private int _framesThisSecond;
    private long _bytesThisSecond;

    public DesktopWindow(KnownComputer computer, X509Certificate2 cert)
    {
        _computer = computer;
        _cert = cert;
        Title = Ui.F("DesktopTitle", computer.Name);
        Icon = Application.Current.MainWindow?.Icon;
        Width = 1280;
        Height = 800;
        Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var bar = new DockPanel { Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x6F, 0xB2)), LastChildFill = true };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 6, 4) };
        DockPanel.SetDock(buttons, Dock.Right);
        var cad = new Button { Content = "Ctrl+Alt+Del", Margin = new Thickness(0, 0, 6, 0), Focusable = false };
        cad.Click += async (_, _) => { if (_client is not null) await Try(() => _client.SendCtrlAltDelAsync()); };
        var close = new Button { Content = Loc.T("Disconnect"), Margin = new Thickness(0), Focusable = false };
        close.Click += (_, _) => Close();
        buttons.Children.Add(cad);
        buttons.Children.Add(close);
        bar.Children.Add(buttons);
        bar.Children.Add(new TextBlock { Text = computer.Name, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
        bar.Children.Add(_status);

        var screen = new Grid { ClipToBounds = true };
        screen.Children.Add(_image);
        screen.Children.Add(_overlay);
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);

        var root = new DockPanel();
        DockPanel.SetDock(bar, Dock.Top);
        root.Children.Add(bar);
        root.Children.Add(screen);
        Content = root;

        _image.MouseMove += Image_MouseMove;
        _image.MouseDown += Image_MouseDown;
        _image.MouseUp += Image_MouseUp;
        _image.MouseWheel += Image_MouseWheel;
        PreviewKeyDown += (_, e) => Key(e, up: false);
        PreviewKeyUp += (_, e) => Key(e, up: true);
        Deactivated += (_, _) => ReleaseKeys();
        // Shared clipboard: what was copied on this computer meanwhile goes over when the
        // window is used again; what is copied there comes here at once.
        Activated += (_, _) => SendLocalClipboard();
        _moveTimer.Tick += (_, _) => SendPendingMove();
        _statsTimer.Tick += (_, _) => ShowStats();

        _overlay.Text = Ui.F("DesktopConnecting", computer.Name);
        Loaded += async (_, _) => await ConnectAsync();
        Closed += async (_, _) =>
        {
            _stop.Cancel();
            _moveTimer.Stop();
            _statsTimer.Stop();
            if (_client is not null) await _client.DisposeAsync();
        };
    }

    // ---------- connection and pictures ----------

    private async Task ConnectAsync()
    {
        try
        {
            _client = await DesktopClient.ConnectAsync(_computer, _cert, _stop.Token);
        }
        catch (DesktopRefusedException ex) when (ex.TooOld)
        {
            _overlay.Text = Ui.F("DesktopTooOld", _computer.Name);
            return;
        }
        catch (Exception ex) when (!_stop.IsCancellationRequested)
        {
            _overlay.Text = ex.Message;
            return;
        }
        catch
        {
            return;
        }
        SetSize(_client.Width, _client.Height);
        _overlay.Text = "";
        _image.Focus();
        SendLocalClipboard();
        _moveTimer.Start();
        _statsTimer.Start();
        _ = Task.Run(ReceiveLoopAsync);
    }

    private void SetSize(int width, int height)
    {
        _bitmap = new WriteableBitmap(width, height, 96, 96, PixelFormats.Bgr32, null);
        _image.Source = _bitmap;
    }

    private async Task ReceiveLoopAsync()
    {
        var client = _client!;
        string? endMessage = null;
        try
        {
            while (!_stop.IsCancellationRequested)
            {
                var msg = await client.ReadAsync(_stop.Token);
                if (msg is null) break;
                var (kind, payload) = msg.Value;
                switch (kind)
                {
                    case DesktopFrame.Hello:
                        var (w, h) = DesktopProtocol.ReadHello(payload);
                        await Dispatcher.InvokeAsync(() => SetSize(w, h));
                        break;
                    case DesktopFrame.Tiles:
                        var (frame, tiles) = DesktopProtocol.ReadTiles(payload);
                        // Decoded here, drawn on the window's thread.
                        var decoded = tiles.Select(Decode).ToList();
                        await Dispatcher.InvokeAsync(() => Draw(decoded));
                        Interlocked.Increment(ref _framesThisSecond);
                        Interlocked.Add(ref _bytesThisSecond, payload.Length);
                        await client.SendAckAsync(frame);
                        break;
                    case DesktopFrame.Error:
                        endMessage = DesktopProtocol.ReadError(payload);
                        break;
                    case DesktopFrame.Clipboard:
                        var text = DesktopProtocol.ReadClipboard(payload);
                        await Dispatcher.InvokeAsync(() => { _clipboard.Received(text); PutOnClipboard(text); });
                        break;
                }
            }
        }
        catch (Exception ex) when (!_stop.IsCancellationRequested)
        {
            endMessage ??= ex.Message;
        }
        catch
        {
            return;
        }
        if (_stop.IsCancellationRequested) return;
        await Dispatcher.InvokeAsync(() =>
        {
            _overlay.Text = Loc.T("DesktopEnded") + (string.IsNullOrEmpty(endMessage) ? "" : "\n" + endMessage);
            _image.Opacity = 0.35;
            _moveTimer.Stop();
            _statsTimer.Stop();
            _status.Text = "";
        });
    }

    private static (DesktopTile Tile, byte[] Pixels, int Stride) Decode(DesktopTile tile)
    {
        var decoder = new JpegBitmapDecoder(new MemoryStream(tile.Jpeg), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        BitmapSource source = decoder.Frames[0];
        if (source.Format != PixelFormats.Bgr32) source = new FormatConvertedBitmap(source, PixelFormats.Bgr32, null, 0);
        var stride = source.PixelWidth * 4;
        var pixels = new byte[stride * source.PixelHeight];
        source.CopyPixels(pixels, stride, 0);
        return (tile, pixels, stride);
    }

    private void Draw(List<(DesktopTile Tile, byte[] Pixels, int Stride)> tiles)
    {
        if (_bitmap is null) return;
        foreach (var (t, pixels, stride) in tiles)
        {
            var w = Math.Min(t.Width, _bitmap.PixelWidth - t.X);
            var h = Math.Min(t.Height, _bitmap.PixelHeight - t.Y);
            if (w <= 0 || h <= 0) continue;
            _bitmap.WritePixels(new Int32Rect(t.X, t.Y, w, h), pixels, stride, 0);
        }
    }

    private void ShowStats()
    {
        var frames = Interlocked.Exchange(ref _framesThisSecond, 0);
        var bytes = Interlocked.Exchange(ref _bytesThisSecond, 0);
        _status.Text = $"{frames} fps · {bytes * 8 / 1000:N0} kbit/s";
    }

    // ---------- mouse ----------

    /// <summary>Position on the remote screen, in its pixels.</summary>
    private Point Remote(MouseEventArgs e)
    {
        var p = e.GetPosition(_image);
        if (_bitmap is null || _image.ActualWidth <= 0 || _image.ActualHeight <= 0) return p;
        return new Point(
            Math.Clamp(p.X * _bitmap.PixelWidth / _image.ActualWidth, 0, _bitmap.PixelWidth - 1),
            Math.Clamp(p.Y * _bitmap.PixelHeight / _image.ActualHeight, 0, _bitmap.PixelHeight - 1));
    }

    private void Image_MouseMove(object sender, MouseEventArgs e) => _pendingMove = Remote(e);

    private void SendPendingMove()
    {
        if (_client is null || _pendingMove is not { } p || p == _lastSent) return;
        _pendingMove = null;
        _lastSent = p;
        _ = Try(() => _client.SendMouseAsync(new MouseEvent(MouseAction.Move, (int)p.X, (int)p.Y)));
    }

    private void Image_MouseDown(object sender, MouseButtonEventArgs e)
    {
        _image.Focus();
        _image.CaptureMouse();
        SendButton(e, MouseAction.Down);
        e.Handled = true;
    }

    private void Image_MouseUp(object sender, MouseButtonEventArgs e)
    {
        SendButton(e, MouseAction.Up);
        if (e.LeftButton == MouseButtonState.Released && e.RightButton == MouseButtonState.Released && e.MiddleButton == MouseButtonState.Released)
            _image.ReleaseMouseCapture();
        e.Handled = true;
    }

    private void SendButton(MouseButtonEventArgs e, MouseAction action)
    {
        if (_client is null) return;
        var button = e.ChangedButton switch
        {
            System.Windows.Input.MouseButton.Right => Core.Remote.MouseButton.Right,
            System.Windows.Input.MouseButton.Middle => Core.Remote.MouseButton.Middle,
            System.Windows.Input.MouseButton.Left => Core.Remote.MouseButton.Left,
            _ => (Core.Remote.MouseButton?)null,
        };
        if (button is null) return;
        var p = Remote(e);
        _pendingMove = null;
        _lastSent = p;
        _ = Try(() => _client.SendMouseAsync(new MouseEvent(action, (int)p.X, (int)p.Y, button.Value)));
    }

    private void Image_MouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (_client is null) return;
        var p = Remote(e);
        _ = Try(() => _client.SendMouseAsync(new MouseEvent(MouseAction.Wheel, (int)p.X, (int)p.Y, Delta: e.Delta)));
        e.Handled = true;
    }

    // ---------- keyboard ----------

    private static readonly PropertyInfo? ScanCodeProperty = typeof(KeyEventArgs).GetProperty("ScanCode", BindingFlags.NonPublic | BindingFlags.Instance);
    private static readonly PropertyInfo? ExtendedProperty = typeof(KeyEventArgs).GetProperty("IsExtendedKey", BindingFlags.NonPublic | BindingFlags.Instance);

    private void Key(KeyEventArgs e, bool up)
    {
        if (_client is null) return;
        var key = e.Key switch { System.Windows.Input.Key.System => e.SystemKey, System.Windows.Input.Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key };
        var vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk == 0) return;
        var scan = ScanCodeProperty?.GetValue(e) is int s ? s : 0;
        var ext = ExtendedProperty?.GetValue(e) is bool x && x;
        var id = (vk, scan, ext);
        if (up) _pressed.Remove(id); else _pressed.Add(id);
        _ = Try(() => _client.SendKeyAsync(new KeyEvent(vk, scan, up, ext)));
        // Every key goes to the other computer: Tab, Alt, F10 … do nothing in this window.
        e.Handled = true;
    }

    /// <summary>Keys still held when the window loses the focus are let go on the other computer.</summary>
    private void ReleaseKeys()
    {
        if (_client is null) return;
        foreach (var (vk, scan, ext) in _pressed.ToList())
            _ = Try(() => _client.SendKeyAsync(new KeyEvent(vk, scan, true, ext)));
        _pressed.Clear();
    }

    private static async Task Try(Func<Task> send)
    {
        try { await send(); }
        catch { /* the end of the session is shown by the receive loop */ }
    }
}
