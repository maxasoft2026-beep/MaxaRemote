using MaxaRemote.Core.Infrastructure;
using System.IO.Pipes;

namespace MaxaRemote.Screen;

/// <summary>
/// MaxaRemote.Screen.exe --pipe NAME [--sas NAME] --client NAME [--lang CODE]
/// Started by the MaxaRemote service in the session on the screen when a paired computer opens a
/// remote desktop. Talks only to the service over the named pipe and ends with the session.
/// While it runs, a bar at the top of the screen shows who is connected, with a "Disconnect" button.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        var pipeName = Arg(args, "--pipe");
        if (string.IsNullOrEmpty(pipeName)) return 2;
        var client = Arg(args, "--client") ?? "?";
        var texts = Languages.Load(Arg(args, "--lang") ?? "en");

        // Real pixels on every monitor, not scaled ones.
        Native.SetProcessDpiAwarenessContext(Native.DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2);

        // Asynchronous (overlapped) on purpose: one thread reads while others write. On a synchronous
        // pipe handle Windows queues them, and the waiting read would hold back every picture.
        var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.Asynchronous);
        try { pipe.Connect(15000); }
        catch (Exception) { return 3; }

        var session = new ScreenSession(pipe, Arg(args, "--sas"));
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        var bar = new SessionBar(client, texts);
        session.Ended += () =>
        {
            try { bar.BeginInvoke(() => bar.Close()); } catch { Environment.Exit(0); }
        };
        bar.DisconnectClicked += session.Stop;

        // Shared clipboard: text copied here goes to the managing computer and back.
        var clipboard = new MaxaRemote.Core.Remote.ClipboardSync();
        bar.ClipboardChanged += text => { if (clipboard.ShouldSend(text)) session.SendClipboard(text); };
        session.ClipboardReceived += text =>
        {
            try { bar.BeginInvoke(() => { clipboard.Received(text); bar.PutOnClipboard(text); }); }
            catch (InvalidOperationException) { /* bar closed */ }
        };
        // "Get files" from the managing computer: a window to choose files, here on this screen (the person at the
        // other computer sees it in the picture and chooses with their mouse).
        session.FilePickRequested += () =>
        {
            try
            {
                bar.BeginInvoke(() =>
                {
                    using var dialog = new OpenFileDialog
                    {
                        Multiselect = true, Title = texts["ScreenPick"], InitialDirectory = UserFolders.Desktop(),
                        CheckFileExists = true, RestoreDirectory = true,
                    };
                    using var owner = new Form { TopMost = true, ShowInTaskbar = false, Opacity = 0, StartPosition = FormStartPosition.CenterScreen, Size = new Size(1, 1) };
                    owner.Show();
                    if (dialog.ShowDialog(owner) == DialogResult.OK) session.SendFiles(dialog.FileNames);
                });
            }
            catch (InvalidOperationException) { /* bar closed */ }
        };
        bar.Shown += (_, _) => session.Start();
        Application.Run(bar);
        session.Stop();
        return 0;
    }

    private static string? Arg(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }
}

/// <summary>The bar at the top of the remote screen: who is connected, and "Disconnect".</summary>
internal sealed class SessionBar : Form
{
    public event Action? DisconnectClicked;

    public SessionBar(string client, Dictionary<string, string> texts)
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        TopMost = true;
        StartPosition = FormStartPosition.Manual;
        BackColor = Color.FromArgb(0xB0, 0x1E, 0x1E);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9.5f);
        Text = "MaxaRemote";

        var label = new Label
        {
            AutoSize = true,
            ForeColor = Color.White,
            Text = string.Format(texts["ScreenBar"], client),
            Margin = new Padding(10, 7, 10, 0),
        };
        var button = new Button
        {
            AutoSize = true,
            Text = texts["Disconnect"],
            FlatStyle = FlatStyle.Flat,
            ForeColor = Color.White,
            BackColor = Color.FromArgb(0x80, 0x10, 0x10),
            Margin = new Padding(0, 3, 6, 3),
        };
        button.FlatAppearance.BorderColor = Color.White;
        button.Click += (_, _) => DisconnectClicked?.Invoke();
        var row = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, WrapContents = false, Dock = DockStyle.Fill };
        row.Controls.Add(label);
        row.Controls.Add(button);
        Controls.Add(row);
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
    }

    protected override void OnLoad(EventArgs e)
    {
        base.OnLoad(e);
        var area = System.Windows.Forms.Screen.PrimaryScreen?.WorkingArea ?? new Rectangle(0, 0, 1024, 768);
        Location = new Point(area.Left + (area.Width - Width) / 2, area.Top);
    }

    // Windows can take "always on top" away from the bar, and then a maximized window hides it. The person here
    // must always see that somebody is connected, so once a second the bar checks itself and comes back.
    private readonly System.Windows.Forms.Timer _keepOnTop = new() { Interval = 1000 };

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _keepOnTop.Tick += (_, _) => KeepOnTop();
        _keepOnTop.Start();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _keepOnTop.Dispose();
        base.Dispose(disposing);
    }

    private void KeepOnTop()
    {
        const int GWL_EXSTYLE = -20, WS_EX_TOPMOST = 0x8, SW_SHOWNOACTIVATE = 4;
        const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
        if (IsIconic(Handle)) ShowWindow(Handle, SW_SHOWNOACTIVATE);
        if ((GetWindowLong(Handle, GWL_EXSTYLE) & WS_EX_TOPMOST) == 0 || !IsWindowVisible(Handle))
            SetWindowPos(Handle, new IntPtr(-1), 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE | SWP_SHOWWINDOW);
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsIconic(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool ShowWindow(IntPtr hwnd, int command);

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "GetWindowLongW")]
    private static extern int GetWindowLong(IntPtr hwnd, int index);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);

    /// <summary>Text was copied on this computer (by anyone: the person here or the remote keyboard).</summary>
    public event Action<string>? ClipboardChanged;

    private const int WM_CLIPBOARDUPDATE = 0x031D;

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool AddClipboardFormatListener(IntPtr hwnd);

    [System.Runtime.InteropServices.DllImport("user32.dll", SetLastError = true)]
    private static extern bool RemoveClipboardFormatListener(IntPtr hwnd);

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        AddClipboardFormatListener(Handle);
    }

    protected override void OnHandleDestroyed(EventArgs e)
    {
        RemoveClipboardFormatListener(Handle);
        base.OnHandleDestroyed(e);
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WM_CLIPBOARDUPDATE)
        {
            var text = ReadClipboardText();
            if (text is not null) ClipboardChanged?.Invoke(text);
        }
        base.WndProc(ref m);
    }

    /// <summary>The clipboard may be held by another program for a moment: a few tries.</summary>
    private static string? ReadClipboardText()
    {
        for (var i = 0; i < 5; i++)
        {
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; }
            catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(30); }
        }
        return null;
    }

    public void PutOnClipboard(string text)
    {
        for (var i = 0; i < 5; i++)
        {
            try { Clipboard.SetText(text); return; }
            catch (System.Runtime.InteropServices.ExternalException) { Thread.Sleep(30); }
        }
    }

    // Not focused when shown: typing on the remote computer goes on where it was.
    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            var cp = base.CreateParams;
            cp.ExStyle |= 0x08000000 /* WS_EX_NOACTIVATE */ | 0x80 /* WS_EX_TOOLWINDOW */;
            return cp;
        }
    }
}
