using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using MaxaRemote.Core.Remote;
using MaxaRemote.Core.Running;

namespace MaxaRemote.App;

/// <summary>Small helpers for the windows built in code.</summary>
internal static class Ui
{
    public static TextBlock Text(string text, double top = 0, bool wrap = true, Brush? color = null) => new()
    {
        Text = text,
        TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
        Margin = new Thickness(0, top, 0, 4),
        Foreground = color ?? new SolidColorBrush(Color.FromRgb(0x44, 0x44, 0x44)),
    };

    public static TextBlock Header(string text, double top = 0) => new()
    {
        Text = text, FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, top, 0, 6),
    };

    public static Button Button(string text, RoutedEventHandler click, bool primary = false)
    {
        var b = new Button { Content = text };
        if (primary) b.Style = (Style)Application.Current.FindResource("Primary");
        b.Click += click;
        return b;
    }

    public static StackPanel Row(params UIElement[] children)
    {
        var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 4, 0, 0) };
        foreach (var c in children) p.Children.Add(c);
        return p;
    }

    public static Window Dialog(Window owner, string title, double width) => new()
    {
        Title = "MaxaRemote – " + title,
        Owner = owner,
        Icon = owner.Icon,
        Width = width,
        SizeToContent = SizeToContent.Height,
        ResizeMode = ResizeMode.NoResize,
        WindowStartupLocation = WindowStartupLocation.CenterOwner,
        FontSize = 13,
        Background = Brushes.White,
        ShowInTaskbar = false,
    };

    /// <summary>A text with values filled in. A text that asks for more values than given is shown as it is
    /// instead of closing the program (Help closed MaxaRemote 0.3.0 this way).</summary>
    public static string F(string key, params object[] args)
    {
        var text = Loc.T(key);
        try { return string.Format(CultureInfo.CurrentCulture, text, args); }
        catch (FormatException) { return text; }
    }
}

/// <summary>Pairs this computer with another one by its address and the code shown there.</summary>
public sealed class AddComputerDialog
{
    private readonly Window _window;
    private readonly TextBox _address = new();
    private readonly TextBox _port = new() { Width = 90, HorizontalAlignment = HorizontalAlignment.Left, Text = RemoteConfig.DefaultPort.ToString(CultureInfo.InvariantCulture) };
    private readonly TextBox _code = new() { FontFamily = new FontFamily("Consolas"), FontSize = 18, MaxLength = 9, Width = 140, HorizontalAlignment = HorizontalAlignment.Left };
    private readonly TextBox _name = new();
    private readonly TextBlock _status = Ui.Text("");
    private readonly Button _pair;

    public KnownComputer? Result { get; private set; }

    public AddComputerDialog(Window owner)
    {
        _window = Ui.Dialog(owner, Loc.T("AddComputerTitle"), 480);
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(Ui.Header(Loc.T("AddComputerTitle")));
        root.Children.Add(Ui.Text(Loc.T("AddComputerHelp")));
        root.Children.Add(Ui.Text(Loc.T("Address"), 8));
        root.Children.Add(_address);
        root.Children.Add(Ui.Text(Loc.T("Port")));
        root.Children.Add(_port);
        root.Children.Add(Ui.Text(Loc.T("PairingCode")));
        root.Children.Add(_code);
        root.Children.Add(Ui.Text(Loc.T("ComputerName")));
        root.Children.Add(_name);
        root.Children.Add(_status);
        _pair = Ui.Button(Loc.T("Pair"), async (_, _) => await PairAsync(), primary: true);
        var buttons = Ui.Row(_pair, Ui.Button(Loc.T("Cancel"), (_, _) => _window.DialogResult = false));
        buttons.HorizontalAlignment = HorizontalAlignment.Right;
        root.Children.Add(buttons);
        _window.Content = root;
        _window.Loaded += (_, _) => _address.Focus();
    }

    public bool ShowDialog() => _window.ShowDialog() == true;

    private async Task PairAsync()
    {
        _status.Foreground = Brushes.DarkRed;
        var host = _address.Text.Trim();
        if (host.Length == 0) { _status.Text = Loc.T("ErrAddress"); return; }
        if (!int.TryParse(_port.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) || port is < 1024 or > 65535)
        { _status.Text = Loc.T("ErrPort"); return; }
        if (!Pairing.IsWellFormed(_code.Text)) { _status.Text = Loc.T("ErrCode"); return; }

        _pair.IsEnabled = false;
        _status.Foreground = Brushes.DimGray;
        _status.Text = Loc.T("Pairing…");
        try
        {
            var cert = await Task.Run(() => ClientStore.Certificate);
            var computer = await RemoteChannel.PairAsync(host, port, _code.Text, _name.Text, cert);
            var list = ClientStore.Load();
            list.Computers.RemoveAll(c => string.Equals(c.Host, computer.Host, StringComparison.OrdinalIgnoreCase) && c.Port == computer.Port);
            list.Computers.Add(computer);
            ClientStore.Save(list);
            Result = computer;
            _window.DialogResult = true;
        }
        catch (Exception ex)
        {
            _status.Foreground = Brushes.DarkRed;
            _status.Text = ex.Message;
        }
        finally
        {
            _pair.IsEnabled = true;
        }
    }
}

/// <summary>
/// On the computer whose screen is shared: switch access on or off, show a pairing code, see and remove
/// paired computers. Talks to the local service only.
/// </summary>
public sealed class AccessDialog
{
    private readonly IControlChannel _local = new PipeChannel();
    private readonly Window _window;
    private readonly CheckBox _enabled = new() { Margin = new Thickness(0, 8, 0, 6) };
    private readonly TextBox _port = new() { Width = 90 };
    private readonly TextBlock _state = Ui.Text("");
    private readonly TextBlock _fingerprint = Ui.Text("", color: Brushes.Gray);
    private readonly TextBlock _code = new() { FontFamily = new FontFamily("Consolas"), FontSize = 28, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 6, 0, 0) };
    private readonly TextBlock _codeInfo = Ui.Text("", color: Brushes.Gray);
    private readonly TextBlock _message = Ui.Text("", color: Brushes.DarkRed);
    private readonly Button _closeCode;
    private readonly DataGrid _clients = new()
    {
        AutoGenerateColumns = false, IsReadOnly = true, HeadersVisibility = DataGridHeadersVisibility.Column,
        GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, Height = 130, Margin = new Thickness(0, 0, 0, 6),
    };
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private RemoteInfo? _info;

    public AccessDialog(Window owner)
    {
        _window = Ui.Dialog(owner, Loc.T("RemoteTitle"), 560);
        var root = new StackPanel { Margin = new Thickness(16) };
        root.Children.Add(Ui.Header(Loc.T("RemoteTitle")));
        root.Children.Add(Ui.Text(Loc.T("RemoteIntro")));
        _enabled.Content = Loc.T("RemoteEnable");
        // The tick switches it on or off at once – no separate button to forget.
        _enabled.Click += async (_, _) => await ApplyAsync();
        root.Children.Add(_enabled);
        var portLabel = Ui.Text(Loc.T("Port"), wrap: false);
        portLabel.VerticalAlignment = VerticalAlignment.Center;
        portLabel.Margin = new Thickness(0, 0, 8, 6);
        var apply = Ui.Button(Loc.T("ApplyPort"), async (_, _) => await ApplyAsync());
        apply.Margin = new Thickness(12, 0, 0, 6);
        root.Children.Add(Ui.Row(portLabel, _port, apply));
        root.Children.Add(_state);
        root.Children.Add(_fingerprint);

        root.Children.Add(Ui.Header(Loc.T("PairingHeader"), 10));
        root.Children.Add(Ui.Text(Loc.T("PairingHelp")));
        var showCode = Ui.Button(Loc.T("ShowCode"), async (_, _) => await ShowCodeAsync(), primary: true);
        _closeCode = Ui.Button(Loc.T("CloseCode"), async (_, _) => await SendAsync("remote-pair-stop"));
        root.Children.Add(Ui.Row(showCode, _closeCode));
        root.Children.Add(_code);
        root.Children.Add(_codeInfo);

        root.Children.Add(Ui.Header(Loc.T("PairedComputers"), 10));
        _clients.Columns.Add(new DataGridTextColumn { Header = Loc.T("ColName"), Binding = new System.Windows.Data.Binding("Name"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        _clients.Columns.Add(new DataGridTextColumn { Header = Loc.T("ColPaired"), Binding = new System.Windows.Data.Binding("PairedUtc") { Converter = LocalTimeConverter.I, StringFormat = "{0:yyyy-MM-dd HH:mm}" }, Width = 130 });
        _clients.Columns.Add(new DataGridTextColumn { Header = Loc.T("ColLastSeen"), Binding = new System.Windows.Data.Binding("LastSeenUtc") { Converter = LocalTimeConverter.I, StringFormat = "{0:yyyy-MM-dd HH:mm}" }, Width = 165 });
        root.Children.Add(_clients);
        root.Children.Add(Ui.Row(Ui.Button(Loc.T("Remove"), async (_, _) => await RemoveClientAsync()),
            Ui.Button(Loc.T("ConnectionLog"), async (_, _) => await ShowLogAsync())));
        root.Children.Add(_message);
        var close = Ui.Row(Ui.Button(Loc.T("Close"), (_, _) => _window.Close()));
        close.HorizontalAlignment = HorizontalAlignment.Right;
        root.Children.Add(close);
        _window.Content = root;

        _timer.Tick += async (_, _) => await SendAsync("remote-get", quiet: true);
        _window.Loaded += async (_, _) =>
        {
            await SendAsync("remote-get");
            if (_info is not null) { _enabled.IsChecked = _info.Enabled; _port.Text = _info.Port.ToString(CultureInfo.InvariantCulture); }
            _timer.Start();
        };
        _window.Closed += (_, _) => _timer.Stop();
    }

    public void ShowDialog() => _window.ShowDialog();

    private async Task ApplyAsync()
    {
        if (!int.TryParse(_port.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var port) || port is < 1024 or > 65535)
        { _message.Text = Loc.T("ErrPort"); return; }
        await SendAsync(new ControlRequest { Command = "remote-set", RemoteEnabled = _enabled.IsChecked == true, RemotePort = port });
        // The tick shows what the service really has (e.g. after an error).
        if (_info is not null) _enabled.IsChecked = _info.Enabled;
    }

    /// <summary>"Show pairing code" also switches access on, if it is still off.</summary>
    private async Task ShowCodeAsync()
    {
        if (_info is not { Enabled: true })
        {
            _enabled.IsChecked = true;
            await ApplyAsync();
            if (_info is not { Enabled: true }) return;
        }
        await SendAsync("remote-pair-start");
    }

    /// <summary>"Connection log…": who connected to this computer and when, newest first.</summary>
    private async Task ShowLogAsync()
    {
        try
        {
            var r = await _local.SendAsync(new ControlRequest { Command = "connection-log" }, 10000);
            if (!r.Ok) { _message.Text = r.Message; return; }
            new LogWindow(_window, r.Log ?? new List<ConnectionLogEntry>()).ShowDialog();
        }
        catch (Exception ex)
        {
            _message.Text = Loc.T("ServiceDown") + " – " + ex.Message;
        }
    }

    private async Task RemoveClientAsync()
    {
        if (_clients.SelectedItem is not PairedClient client) return;
        await SendAsync(new ControlRequest { Command = "remote-remove-client", ClientThumbprint = client.Thumbprint });
    }

    private Task SendAsync(string command, bool quiet = false) => SendAsync(new ControlRequest { Command = command }, quiet);

    private async Task SendAsync(ControlRequest request, bool quiet = false)
    {
        try
        {
            var r = await _local.SendAsync(request, 5000);
            if (!r.Ok) { if (!quiet) _message.Text = r.Message; return; }
            if (!quiet) _message.Text = "";
            Show(r.Remote);
        }
        catch (Exception ex)
        {
            if (!quiet) _message.Text = Loc.T("ServiceDown") + " – " + ex.Message;
        }
    }

    private void Show(RemoteInfo? info)
    {
        if (info is null) return;
        var previous = _info;
        _info = info;

        if (!info.Enabled) _state.Text = Loc.T("RemoteOff");
        else if (info.Error is not null) _state.Text = info.Error;
        else if (info.Listening)
            _state.Text = Ui.F("RemoteListening", info.Addresses.Count > 0 ? string.Join(", ", info.Addresses) : info.MachineName, info.Port);
        else _state.Text = Loc.T("RemoteStarting");
        _state.Foreground = info.Enabled && info.Listening ? Brushes.DarkGreen : info.Error is not null ? Brushes.DarkRed : Brushes.DimGray;
        _fingerprint.Text = info.Thumbprint is null ? "" : Ui.F("Fingerprint", Identity.Short(info.Thumbprint));

        _code.Text = info.PairingCode ?? "";
        _codeInfo.Text = info.PairingExpiresUtc is { } until ? Ui.F("CodeValidUntil", until.ToLocalTime().ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)) : "";
        _closeCode.IsEnabled = info.PairingCode is not null;

        // The code disappeared because a computer paired: say which one.
        if (previous?.PairingCode is not null && info.PairingCode is null && info.Clients.Count > previous.Clients.Count)
        {
            var added = info.Clients.FirstOrDefault(c => previous.Clients.All(p => p.Thumbprint != c.Thumbprint));
            if (added is not null) { _codeInfo.Text = Ui.F("PairedWith", added.Name); _codeInfo.Foreground = Brushes.DarkGreen; }
        }
        else if (info.PairingCode is not null) _codeInfo.Foreground = Brushes.Gray;

        var selected = (_clients.SelectedItem as PairedClient)?.Thumbprint;
        if (previous is null || !SameClients(previous.Clients, info.Clients))
        {
            _clients.ItemsSource = info.Clients;
            _clients.SelectedItem = info.Clients.FirstOrDefault(c => c.Thumbprint == selected);
        }
    }

    private static bool SameClients(List<PairedClient> a, List<PairedClient> b) =>
        a.Count == b.Count && a.Zip(b).All(x => x.First.Thumbprint == x.Second.Thumbprint && x.First.LastSeenUtc == x.Second.LastSeenUtc);
}

/// <summary>The connection log of this computer: when, who (name and address), what, and how long.</summary>
public sealed class LogWindow : Window
{
    private sealed record Row(ConnectionLogEntry E)
    {
        public DateTime Start => E.StartUtc.ToLocalTime();
        public string What => E.Kind switch
        {
            "desktop" => Loc.T("LogDesktop"),
            "paired" => Loc.T("LogPaired"),
            "wrong-code" => Loc.T("LogWrongCode"),
            _ => E.Kind,
        };
        public string Computer => E.Computer;
        public string Address => E.Address;
        public string Duration => E.EndUtc is { } end ? (end - E.StartUtc).ToString(@"hh\:mm\:ss", CultureInfo.InvariantCulture) : E.Kind == "desktop" ? "…" : "";
    }

    public LogWindow(Window owner, List<ConnectionLogEntry> entries)
    {
        Title = "MaxaRemote – " + Loc.T("ConnectionLogTitle");
        Owner = owner;
        Icon = owner.Icon;
        Width = 760;
        Height = 480;
        FontSize = 13;
        Background = Brushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        var grid = new DataGrid
        {
            AutoGenerateColumns = false, IsReadOnly = true, HeadersVisibility = DataGridHeadersVisibility.Column,
            GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, Margin = new Thickness(16, 8, 16, 8),
            ItemsSource = entries.Select(e => new Row(e)).ToList(),
        };
        grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("LogWhen"), Binding = new System.Windows.Data.Binding("Start") { StringFormat = "{0:yyyy-MM-dd HH:mm:ss}" }, Width = 150 });
        grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("LogWhat"), Binding = new System.Windows.Data.Binding("What"), Width = 170 });
        grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("ColName"), Binding = new System.Windows.Data.Binding("Computer"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("ColAddress"), Binding = new System.Windows.Data.Binding("Address"), Width = 130 });
        grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("LogDuration"), Binding = new System.Windows.Data.Binding("Duration"), Width = 110 });
        var help = Ui.Text(entries.Count == 0 ? Loc.T("LogEmpty") : Loc.T("LogHelp"), color: Brushes.DimGray);
        help.Margin = new Thickness(16, 12, 16, 0);
        var close = Ui.Button(Loc.T("Close"), (_, _) => Close());
        close.IsCancel = true;
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 0, 16, 12);
        var root = new DockPanel();
        DockPanel.SetDock(help, Dock.Top);
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(help);
        root.Children.Add(close);
        root.Children.Add(grid);
        Content = root;
    }
}
