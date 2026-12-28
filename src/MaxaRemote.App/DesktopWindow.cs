using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using MaxaRemote.Core.Remote;
using MouseAction = MaxaRemote.Core.Remote.MouseAction;

namespace MaxaRemote.App;

/// <summary>
/// Remote desktop of a paired computer: its screen in a window, with mouse and keyboard.
/// The picture is scaled to the window; a click goes to the same place on the other screen.
/// From 0.3.0: choice of the monitor, full screen (Ctrl+Alt+Enter), files both ways and a check of the versions.
/// </summary>
public sealed class DesktopWindow : Window
{
    private readonly KnownComputer _computer;
    private readonly X509Certificate2 _cert;
    private readonly Image _image = new() { Stretch = Stretch.Uniform, Focusable = true, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _overlay = new() { Foreground = Brushes.White, FontSize = 16, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly Button _overlayButton = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 16, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Padding = new Thickness(16, 6, 16, 6) };
    private readonly TextBlock _status = new() { Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 10, 0) };
    private readonly TextBlock _fileStatus = new() { Foreground = Brushes.White, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 10, 0), TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ComboBox _monitors = new() { MinWidth = 150, Margin = new Thickness(0, 0, 6, 0), Focusable = false, Visibility = Visibility.Collapsed, VerticalContentAlignment = VerticalAlignment.Center };
    private readonly Button _fullButton = new() { Margin = new Thickness(0, 0, 6, 0), Focusable = false };
    private readonly DockPanel _bar = new() { Background = new SolidColorBrush(Color.FromRgb(0x1F, 0x6F, 0xB2)), LastChildFill = true, VerticalAlignment = VerticalAlignment.Top };
    private readonly Grid _screen = new() { ClipToBounds = true };
    private readonly CancellationTokenSource _stop = new();
    private readonly HashSet<(int Vk, int Scan, bool Ext)> _pressed = new();
    private readonly DispatcherTimer _moveTimer = new() { Interval = TimeSpan.FromMilliseconds(15) };
    private readonly DispatcherTimer _statsTimer = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly DispatcherTimer _hideBarTimer = new() { Interval = TimeSpan.FromSeconds(1.5) };
    private readonly ClipboardSync _clipboard = new();
    private readonly FileReceiver _files = new(DownloadsFolder);

    private DesktopClient? _client;
    private WriteableBitmap? _bitmap;
    private Point? _pendingMove;
    private Point _lastSent = new(-1, -1);
    private int _framesThisSecond;
    private long _bytesThisSecond;
    private bool _characterKey;
    private bool _fullScreen;
    private bool _monitorsReady;
    private WindowState _stateBeforeFull;
    private string? _lastReceivedFolder;

    public DesktopWindow(KnownComputer computer, X509Certificate2 cert)
    {
        _computer = computer;
        _cert = cert;
        Title = Ui.F("DesktopTitle", computer.Name);
        Icon = Application.Current.MainWindow?.Icon;
        // Most of the screen it is opened on, the size of the other screen is not known yet.
        var work = SystemParameters.WorkArea;
        Width = Math.Max(800, work.Width * 0.85);
        Height = Math.Max(560, work.Height * 0.85);
        Background = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        AllowDrop = true;

        // The bar: name, speed, files | monitor, send, get, full screen, Ctrl+Alt+Del, disconnect.
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 6, 4) };
        DockPanel.SetDock(buttons, Dock.Right);
        _monitors.SelectionChanged += async (_, _) => await MonitorChosenAsync();
        buttons.Children.Add(_monitors);
        buttons.Children.Add(BarButton(Loc.T("SendFiles"), (_, _) => PickAndSend()));
        buttons.Children.Add(BarButton(Loc.T("GetFiles"), async (_, _) =>
        {
            if (_client is null) return;
            _fileStatus.Text = Loc.T("GetFilesHint");
            await Try(() => _client.SendFilePickAsync());
        }));
        _fullButton.Content = Loc.T("FullScreen");
        _fullButton.ToolTip = "Ctrl+Alt+Enter";
        _fullButton.Click += (_, _) => ToggleFullScreen();
        buttons.Children.Add(_fullButton);
        buttons.Children.Add(BarButton("Ctrl+Alt+Del", async (_, _) => { if (_client is not null) await Try(() => _client.SendCtrlAltDelAsync()); }));
        var close = BarButton(Loc.T("Disconnect"), (_, _) => Close());
        close.Margin = new Thickness(0);
        buttons.Children.Add(close);
        _bar.Children.Add(buttons);
        _bar.Children.Add(new TextBlock { Text = computer.Name, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0) });
        _bar.Children.Add(_status);
        _fileStatus.Cursor = Cursors.Hand;
        _fileStatus.MouseLeftButtonUp += (_, _) => { if (_lastReceivedFolder is not null) Links.Open(_lastReceivedFolder); };
        _bar.Children.Add(_fileStatus);

        var overlay = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(40) };
        overlay.Children.Add(_overlay);
        overlay.Children.Add(_overlayButton);
        _screen.Children.Add(_image);
        _screen.Children.Add(overlay);
        RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.HighQuality);

        // The bar sits above the picture; in full screen it is laid over it and shows when the mouse is at the top.
        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition());
        Grid.SetRow(_bar, 0);
        Grid.SetRow(_screen, 1);
        root.Children.Add(_screen);
        root.Children.Add(_bar);
        Content = root;

        _image.MouseMove += Image_MouseMove;
        _image.MouseDown += Image_MouseDown;
        _image.MouseUp += Image_MouseUp;
        _image.MouseWheel += Image_MouseWheel;
        PreviewKeyDown += (_, e) => Key(e, up: false);
        PreviewKeyUp += (_, e) => Key(e, up: true);
        ComponentDispatcher.ThreadPreprocessMessage += Characters;
        Deactivated += (_, _) => ReleaseKeys();
        // Shared clipboard: what was copied on this computer meanwhile goes over when the
        // window is used again; what is copied there comes here at once.
        Activated += (_, _) => SendLocalClipboard();
        _moveTimer.Tick += (_, _) => SendPendingMove();
        _statsTimer.Tick += (_, _) => ShowStats();
        _hideBarTimer.Tick += (_, _) => { _hideBarTimer.Stop(); if (_fullScreen && !_bar.IsMouseOver) _bar.Visibility = Visibility.Collapsed; };
        PreviewMouseMove += (_, e) =>
        {
            if (!_fullScreen) return;
            if (e.GetPosition(this).Y <= 3) { _bar.Visibility = Visibility.Visible; _hideBarTimer.Stop(); }
            else if (_bar.Visibility == Visibility.Visible && !_bar.IsMouseOver && !_monitors.IsDropDownOpen) _hideBarTimer.Start();
        };
        Drop += async (_, e) => await DroppedAsync(e);

        _overlay.Text = Ui.F("DesktopConnecting", computer.Name);
        Loaded += async (_, _) => await ConnectAsync();
        Closed += async (_, _) =>
        {
            ComponentDispatcher.ThreadPreprocessMessage -= Characters;
            _stop.Cancel();
            _moveTimer.Stop();
            _statsTimer.Stop();
            _hideBarTimer.Stop();
            _files.Dispose();
            if (_client is not null) await _client.DisposeAsync();
        };
    }

    private static Button BarButton(string text, RoutedEventHandler click)
    {
        var b = new Button { Content = text, Margin = new Thickness(0, 0, 6, 0), Focusable = false, MinWidth = 0 };
        b.Click += click;
        return b;
    }

    // ---------- connection and pictures ----------

    private async Task ConnectAsync()
    {
        try
        {
            // Different versions do not work together: said plainly, with "Update now" when this one is older.
            if (await Updates.CheckOtherAsync(_computer, _stop.Token) is { } mismatch)
            {
                _overlay.Text = mismatch.Message;
                if (mismatch.UpdateHere) ShowUpdateButton();
                return;
            }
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

    private void ShowUpdateButton()
    {
        _overlayButton.Content = Loc.T("UpdateNow");
        _overlayButton.Visibility = Visibility.Visible;
        _overlayButton.Click += async (_, _) =>
        {
            _overlayButton.IsEnabled = false;
            _overlay.Text = Loc.T("UpdateChecking");
            _overlay.Text = await Updates.NowAsync();
        };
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
                    case DesktopFrame.Monitors:
                        var list = DesktopProtocol.ReadJson<MonitorList>(payload);
                        await Dispatcher.InvokeAsync(() => ShowMonitors(list));
                        break;
                    case DesktopFrame.FileStart:
                    {
                        var info = DesktopProtocol.ReadJson<FileStartInfo>(payload);
                        var error = _files.Start(info);
                        if (error is not null) await client.SendResultAsync(new FileResultInfo { Id = info.Id, Name = info.Name, Text = error });
                        else await Dispatcher.InvokeAsync(() => _fileStatus.Text = Ui.F("FileReceiving", info.Name, 0));
                        break;
                    }
                    case DesktopFrame.FileData:
                    {
                        var (id, data) = DesktopProtocol.ReadFileData(payload);
                        _files.Data(id, data.Span);
                        if (_files.Progress(id) is { } p && p.Size > 0)
                            await Dispatcher.InvokeAsync(() => _fileStatus.Text = Ui.F("FileReceiving", p.Name, p.Done * 100 / p.Size));
                        break;
                    }
                    case DesktopFrame.FileEnd:
                    {
                        var result = _files.End(DesktopProtocol.ReadFileId(payload));
                        await client.SendResultAsync(result);
                        await Dispatcher.InvokeAsync(() =>
                        {
                            if (result.Ok) _lastReceivedFolder = Path.GetDirectoryName(result.Text);
                            _fileStatus.Text = result.Ok ? Ui.F("FileReceived", result.Name) : Ui.F("FileFailed", result.Name, result.Text);
                        });
                        break;
                    }
                    case DesktopFrame.FileResult:
                    {
                        var result = DesktopProtocol.ReadJson<FileResultInfo>(payload);
                        await Dispatcher.InvokeAsync(() => _fileStatus.Text = result.Ok
                            ? Ui.F("FileSent", result.Name, result.Text)
                            : Ui.F("FileFailed", result.Name, result.Text));
                        break;
                    }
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
            if (_fullScreen) ToggleFullScreen();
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

    // ---------- monitors and full screen ----------

    /// <summary>"Monitor 1 (main) · 2560×1440", …, "All monitors". Shown only when there is more than one.</summary>
    private void ShowMonitors(MonitorList list)
    {
        _monitorsReady = false;
        _monitors.Items.Clear();
        for (var i = 0; i < list.Monitors.Count; i++)
        {
            var m = list.Monitors[i];
            var name = Ui.F("Monitor", i + 1) + (m.Primary ? " " + Loc.T("MonitorMain") : "") + $" · {m.Width}×{m.Height}";
            _monitors.Items.Add(new ComboBoxItem { Content = name, Tag = i });
        }
        _monitors.Items.Add(new ComboBoxItem { Content = Loc.T("MonitorAll"), Tag = -1 });
        _monitors.SelectedIndex = list.Selected >= 0 && list.Selected < list.Monitors.Count ? list.Selected : list.Monitors.Count;
        _monitors.Visibility = list.Monitors.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        _monitorsReady = true;
    }

    private async Task MonitorChosenAsync()
    {
        if (!_monitorsReady || _client is null || (_monitors.SelectedItem as ComboBoxItem)?.Tag is not int monitor) return;
        await Try(() => _client.SendSelectMonitorAsync(monitor));
        _image.Focus();
    }

    /// <summary>Full screen (button or Ctrl+Alt+Enter): no frame, the bar shows when the mouse is at the top edge.</summary>
    private void ToggleFullScreen()
    {
        _fullScreen = !_fullScreen;
        if (_fullScreen)
        {
            _stateBeforeFull = WindowState;
            WindowState = WindowState.Normal; // a maximized window keeps the taskbar otherwise
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            Grid.SetRow(_screen, 0);
            Grid.SetRowSpan(_screen, 2);
            _bar.Visibility = Visibility.Collapsed;
            WindowState = WindowState.Maximized;
            _fullButton.Content = Loc.T("ExitFullScreen");
        }
        else
        {
            WindowStyle = WindowStyle.SingleBorderWindow;
            ResizeMode = ResizeMode.CanResize;
            Grid.SetRow(_screen, 1);
            Grid.SetRowSpan(_screen, 1);
            _bar.Visibility = Visibility.Visible;
            WindowState = _stateBeforeFull;
            _fullButton.Content = Loc.T("FullScreen");
        }
        _image.Focus();
    }

    // ---------- files ----------

    private void PickAndSend()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Title = Loc.T("SendFiles") };
        if (dialog.ShowDialog(this) == true) _ = SendFilesAsync(dialog.FileNames);
    }

    private async Task DroppedAsync(DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        await SendFilesAsync(paths);
    }

    /// <summary>Files go one after another to the Desktop of the user on the other computer.</summary>
    private async Task SendFilesAsync(IEnumerable<string> paths)
    {
        if (_client is null) return;
        foreach (var path in paths)
        {
            if (Directory.Exists(path)) { _fileStatus.Text = Loc.T("FolderSkipped"); continue; }
            var name = Path.GetFileName(path);
            long size;
            try { size = new FileInfo(path).Length; } catch (Exception ex) { _fileStatus.Text = Ui.F("FileFailed", name, ex.Message); continue; }
            var lastShown = -1L;
            try
            {
                await Task.Run(() => _client.SendFileAsync(path, done =>
                {
                    var percent = size == 0 ? 100 : done * 100 / size;
                    if (percent == lastShown) return;
                    lastShown = percent;
                    Dispatcher.InvokeAsync(() => _fileStatus.Text = Ui.F("FileSending", name, percent));
                }, _stop.Token));
            }
            catch (Exception ex) when (!_stop.IsCancellationRequested)
            {
                _fileStatus.Text = Ui.F("FileFailed", name, ex.Message);
            }
        }
    }

    /// <summary>The Downloads folder of the user (where files from the other computer are saved).</summary>
    private static string DownloadsFolder()
    {
        try
        {
            if (SHGetKnownFolderPath(new Guid("374DE290-123F-4565-9164-39C4925E467B"), 0, IntPtr.Zero, out var p) == 0)
            {
                try { return Marshal.PtrToStringUni(p)!; }
                finally { Marshal.FreeCoTaskMem(p); }
            }
        }
        catch (Exception) { /* fall back below */ }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    [DllImport("shell32.dll")]
    private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);

    // ---------- clipboard ----------

    private void SendLocalClipboard()
    {
        if (_client is null) return;
        string? text = null;
        for (var i = 0; i < 5 && text is null; i++)
        {
            try { text = Clipboard.ContainsText() ? Clipboard.GetText() : ""; }
            catch (ExternalException) { Thread.Sleep(30); }
        }
        if (_clipboard.ShouldSend(text)) _ = Try(() => _client.SendClipboardAsync(text!));
    }

    private static void PutOnClipboard(string text)
    {
        for (var i = 0; i < 5; i++)
        {
            try { Clipboard.SetText(text); return; }
            catch (ExternalException) { Thread.Sleep(30); }
        }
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
        var key = e.Key switch { System.Windows.Input.Key.System => e.SystemKey, System.Windows.Input.Key.ImeProcessed => e.ImeProcessedKey, _ => e.Key };
        // Ctrl+Alt+Enter switches full screen here and does not go to the other computer
        // (F11 does: browsers on the other computer need it).
        if (key == System.Windows.Input.Key.Enter && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && Keyboard.Modifiers.HasFlag(ModifierKeys.Alt))
        {
            if (!up) ToggleFullScreen();
            e.Handled = true;
            return;
        }
        if (_client is null) return;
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

    /// <summary>
    /// On-screen keyboards, dictation and password managers send ready characters, not keys: Windows gives them
    /// as the key VK_PACKET and then the character itself (WM_CHAR). WPF has no key for that, so it is taken here.
    /// </summary>
    private void Characters(ref MSG msg, ref bool handled)
    {
        const int WM_KEYDOWN = 0x100, WM_CHAR = 0x102, WM_SYSKEYDOWN = 0x104, WM_SYSCHAR = 0x106;
        if (msg.message is WM_KEYDOWN or WM_SYSKEYDOWN) _characterKey = (int)msg.wParam == KeyEvent.CharacterKey;
        if (msg.message is not (WM_CHAR or WM_SYSCHAR) || !_characterKey || !IsActive || _client is null) return;
        if (PresentationSource.FromVisual(this) is not HwndSource source || source.Handle != msg.hwnd) return;
        var c = (char)(int)msg.wParam;
        _ = Try(() => _client.SendKeyAsync(KeyEvent.Character(c, up: false)));
        _ = Try(() => _client.SendKeyAsync(KeyEvent.Character(c, up: true)));
        handled = true;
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
