using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Remote;
using MaxaRemote.Core.Running;

namespace MaxaRemote.App;

/// <summary>
/// The start window: the paired computers (double-click → remote desktop), adding and removing them,
/// "Access to this computer…" for the other direction, and the language.
/// </summary>
public sealed class MainWindow : Window
{
    private readonly DataGrid _grid = new()
    {
        AutoGenerateColumns = false, IsReadOnly = true, HeadersVisibility = DataGridHeadersVisibility.Column,
        GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, SelectionMode = DataGridSelectionMode.Single,
        CanUserAddRows = false, Margin = new Thickness(0, 6, 0, 8), MinHeight = 160,
    };
    private readonly TextBlock _empty = Ui.Text(Loc.T("NoComputers"), color: Brushes.DimGray);
    private readonly TextBlock _message = Ui.Text("");
    private readonly TextBlock _service = Ui.Text("", color: Brushes.DimGray);
    private bool _languageReady;

    /// <summary>A line of the list.</summary>
    private sealed record Row(KnownComputer Computer)
    {
        public string Name => Computer.Name;
        public string Address => $"{Computer.Host}:{Computer.Port}";
        public DateTime PairedUtc => Computer.PairedUtc;
    }

    public MainWindow()
    {
        Title = "MaxaRemote";
        Width = 860;
        Height = 520;
        MinWidth = 760;
        MinHeight = 400;
        FontSize = 13;
        Background = Brushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        try { Icon = BitmapFrame.Create(new Uri("pack://application:,,,/maxaremote.ico")); } catch { /* no icon */ }

        var root = new DockPanel { Margin = new Thickness(16) };

        // Top: name, language, access to this computer.
        var top = new DockPanel { Margin = new Thickness(0, 0, 0, 8) };
        var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        var language = new ComboBox { Width = 160, Margin = new Thickness(6, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        foreach (var (code, name) in Languages.Names) language.Items.Add(new ComboBoxItem { Content = name, Tag = code });
        language.SelectedIndex = Math.Max(0, Array.FindIndex(Languages.Names, n => n.Code == Loc.I.Language));
        language.SelectionChanged += (_, _) => ChangeLanguage((language.SelectedItem as ComboBoxItem)?.Tag as string);
        right.Children.Add(new TextBlock { Text = Loc.T("Language"), VerticalAlignment = VerticalAlignment.Center });
        right.Children.Add(language);
        var access = Ui.Button(Loc.T("AccessThis"), (_, _) => { new AccessDialog(this).ShowDialog(); _ = ShowServiceAsync(); });
        access.Margin = new Thickness(0);
        right.Children.Add(access);
        DockPanel.SetDock(right, Dock.Right);
        top.Children.Add(right);
        top.Children.Add(new TextBlock
        {
            Text = "MaxaRemote", FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.FindResource("Accent"),
        });
        DockPanel.SetDock(top, Dock.Top);
        root.Children.Add(top);

        // Bottom: the state of the service on this computer.
        DockPanel.SetDock(_service, Dock.Bottom);
        root.Children.Add(_service);

        // Middle: the computers.
        var middle = new DockPanel();
        var header = new StackPanel();
        header.Children.Add(Ui.Header(Loc.T("Computers"), 6));
        header.Children.Add(Ui.Text(Loc.T("ComputersHelp")));
        DockPanel.SetDock(header, Dock.Top);
        middle.Children.Add(header);

        // In the longer languages and a narrow window the buttons go on a second line instead of being cut.
        var buttons = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
        foreach (var b in new[]
        {
            Ui.Button(Loc.T("Connect"), (_, _) => Connect(), primary: true),
            Ui.Button(Loc.T("AddComputer"), (_, _) => Add()),
            Ui.Button(Loc.T("CheckConnection"), async (_, _) => await CheckAsync()),
            Ui.Button(Loc.T("WakeUp"), async (_, _) => await WakeAsync()),
            Ui.Button(Loc.T("RemoveComputer"), (_, _) => Remove()),
        })
        {
            b.Margin = new Thickness(b.Margin.Left, b.Margin.Top, b.Margin.Right, 6);
            buttons.Children.Add(b);
        }
        // Right of the buttons: Help, and "Support" (free program: opens the donation block of the site, PayPal).
        var help = Ui.Button(Loc.T("Help"), (_, _) => new HelpWindow(this).ShowDialog());
        var donate = Ui.Button("❤ " + Loc.T("Donate"), (_, _) => Links.Open(Links.Donate));
        donate.Margin = new Thickness(0);
        donate.Foreground = new SolidColorBrush(Color.FromRgb(0xB0, 0x1E, 0x3C));
        donate.ToolTip = Loc.T("DonateText");
        var extra = Ui.Row(help, donate);
        extra.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(extra, Dock.Right);
        var buttonLine = new DockPanel();
        buttonLine.Children.Add(extra);
        buttonLine.Children.Add(buttons);
        var bottom = new StackPanel();
        bottom.Children.Add(buttonLine);
        bottom.Children.Add(_message);
        DockPanel.SetDock(bottom, Dock.Bottom);
        middle.Children.Add(bottom);

        _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("ColName"), Binding = new System.Windows.Data.Binding("Name"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("ColAddress"), Binding = new System.Windows.Data.Binding("Address"), Width = 200 });
        _grid.Columns.Add(new DataGridTextColumn { Header = Loc.T("ColPaired"), Binding = new System.Windows.Data.Binding("PairedUtc") { Converter = LocalTimeConverter.I, StringFormat = "{0:yyyy-MM-dd HH:mm}" }, Width = 140 });
        _grid.MouseDoubleClick += (_, e) => { if (e.OriginalSource is FrameworkElement { DataContext: Row }) Connect(); };
        _grid.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Connect(); e.Handled = true; } };
        var list = new Grid();
        list.Children.Add(_grid);
        _empty.Margin = new Thickness(12, 40, 12, 0);
        _empty.HorizontalAlignment = HorizontalAlignment.Center;
        _empty.TextAlignment = TextAlignment.Center;
        _empty.IsHitTestVisible = false;
        list.Children.Add(_empty);
        middle.Children.Add(list);
        root.Children.Add(middle);

        Content = root;
        Loaded += async (_, _) =>
        {
            _languageReady = true;
            Reload();
            await ShowServiceAsync();
        };
    }

    private void Reload(Guid? select = null)
    {
        var list = ClientStore.Load();
        var rows = list.Computers.OrderBy(c => c.Name, StringComparer.CurrentCultureIgnoreCase).Select(c => new Row(c)).ToList();
        _grid.ItemsSource = rows;
        var chosen = select ?? list.LastSelected;
        _grid.SelectedItem = rows.FirstOrDefault(r => r.Computer.Id == chosen) ?? rows.FirstOrDefault();
        _empty.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private KnownComputer? Selected()
    {
        if (_grid.SelectedItem is Row row) return row.Computer;
        _message.Foreground = Brushes.DarkRed;
        _message.Text = Loc.T("SelectComputer");
        return null;
    }

    private void Remember(KnownComputer computer)
    {
        try
        {
            var list = ClientStore.Load();
            list.LastSelected = computer.Id;
            ClientStore.Save(list);
        }
        catch (Exception) { /* only a convenience */ }
    }

    private void Connect()
    {
        if (Selected() is not { } computer) return;
        _message.Text = "";
        Remember(computer);
        var window = new DesktopWindow(computer, ClientStore.Certificate);
        window.Show();
    }

    private void Add()
    {
        var dialog = new AddComputerDialog(this);
        if (dialog.ShowDialog() && dialog.Result is { } computer)
        {
            Remember(computer);
            Reload(computer.Id);
            _message.Foreground = Brushes.DarkGreen;
            _message.Text = Ui.F("CheckOk", computer.Name, RemoteListener.Version);
        }
    }

    private void Remove()
    {
        if (Selected() is not { } computer) return;
        if (MessageBox.Show(this, Ui.F("ConfirmRemove", computer.Name), "MaxaRemote", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        var list = ClientStore.Load();
        list.Computers.RemoveAll(c => c.Id == computer.Id);
        if (list.LastSelected == computer.Id) list.LastSelected = null;
        ClientStore.Save(list);
        _message.Text = "";
        Reload();
    }

    private async Task CheckAsync()
    {
        if (Selected() is not { } computer) return;
        _message.Foreground = Brushes.DimGray;
        _message.Text = Ui.F("Checking", computer.Name);
        try
        {
            var r = await new RemoteChannel(computer, ClientStore.Certificate).SendAsync(new ControlRequest { Command = "ping" }, 10000);
            if (r.Macs is { Count: > 0 } macs) Updates.Remember(computer, macs);
            _message.Foreground = r.Ok ? Brushes.DarkGreen : Brushes.DarkRed;
            _message.Text = r.Ok ? Ui.F("CheckOk", computer.Name, r.Version) : r.Message;
            if (r.Ok && !Versions.Compatible(r.Version, RemoteListener.Version))
            {
                _message.Foreground = Brushes.DarkOrange;
                _message.Text = Versions.IsNewer(r.Version, RemoteListener.Version)
                    ? Ui.F("VersionNewerThere", computer.Name, r.Version, RemoteListener.Version)
                    : Ui.F("VersionOlderThere", computer.Name, string.IsNullOrEmpty(r.Version) ? "0.2" : r.Version, RemoteListener.Version);
            }
        }
        catch (Exception ex)
        {
            _message.Foreground = Brushes.DarkRed;
            _message.Text = ex.Message;
        }
    }

    /// <summary>"Wake up": Wake-on-LAN to the network cards the computer had at the last check or connection.</summary>
    private async Task WakeAsync()
    {
        if (Selected() is not { } computer) return;
        if (computer.Macs.Count == 0)
        {
            _message.Foreground = Brushes.DarkOrange;
            _message.Text = Ui.F("WakeNoMac", computer.Name);
            return;
        }
        try
        {
            await WakeOnLan.SendAsync(computer.Macs, computer.Host);
            _message.Foreground = Brushes.DarkGreen;
            _message.Text = Ui.F("WakeSent", computer.Name);
        }
        catch (Exception ex)
        {
            _message.Foreground = Brushes.DarkRed;
            _message.Text = ex.Message;
        }
    }

    private async Task ShowServiceAsync()
    {
        try
        {
            var r = await new PipeChannel().SendAsync(new ControlRequest { Command = "remote-get" }, 3000);
            _service.Foreground = Brushes.DimGray;
            _service.Text = Ui.F("ServiceOk", r.Version, Loc.T(r.Remote is { Enabled: true } ? "AccessOn" : "AccessOff"));
        }
        catch (Exception)
        {
            _service.Foreground = Brushes.DarkOrange;
            _service.Text = Loc.T("ServiceDown");
        }
    }

    private void ChangeLanguage(string? language)
    {
        if (!_languageReady || language is null || language == Loc.I.Language) return;
        try
        {
            var settings = AppSettings.Load();
            settings.Language = language;
            settings.Save();
            _message.Foreground = Brushes.DimGray;
            _message.Text = new Loc().With(language)["LanguageRestart"];
        }
        catch (Exception ex)
        {
            _message.Foreground = Brushes.DarkRed;
            _message.Text = ex.Message;
        }
    }
}
