using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace MaxaRemote.App;

/// <summary>Addresses the window opens in the browser (the site has a page in each language).</summary>
internal static class Links
{
    /// <summary>The page of the program in the language of the window (Bulgarian has no prefix on the site).</summary>
    public static string Site => "https://maxasoft.app/" + (Loc.I.Language == "bg" ? "" : Loc.I.Language.ToLowerInvariant() + "/") + "windows/maxaremote/";

    /// <summary>The donation block of the program's page (PayPal).</summary>
    public static string Donate => Site + "#donate";

    public const string Source = "https://github.com/maxasoft2026-beep/MaxaRemote";

    public static void Open(string url)
    {
        try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
        catch { /* no browser */ }
    }

    /// <summary>"0.3.0" from the assembly version.</summary>
    public static string Version
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v is null ? "" : $"{v.Major}.{v.Minor}.{v.Build}";
        }
    }

    /// <summary>When this version was installed or updated, as 2026-12-28: the installer writes the
    /// date (yyyyMMdd) to its uninstall entry. "–" when it is not there (a copy run without installing).</summary>
    public static string Installed
    {
        get
        {
            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(
                    @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{78925882-4DF8-45C7-85D0-5364617A867E}_is1");
                if (key?.GetValue("InstallDate") is string s &&
                    DateTime.TryParseExact(s, "yyyyMMdd", System.Globalization.CultureInfo.InvariantCulture,
                        System.Globalization.DateTimeStyles.None, out var date))
                    return date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
            }
            catch { }
            return "–";
        }
    }
}

/// <summary>"Help": how to use MaxaRemote, step by step, and "About" with the license and the links.</summary>
public sealed class HelpWindow : Window
{
    private static readonly string[] Sections =
        { "HelpWhat", "HelpInstall", "HelpAccess", "HelpPair", "HelpConnect", "HelpScreen", "HelpFiles", "HelpLogon", "HelpWake", "HelpUpdates", "HelpSecurity", "HelpTrouble" };

    public HelpWindow(Window owner)
    {
        Title = "MaxaRemote – " + Loc.T("Help");
        Owner = owner;
        Icon = owner.Icon;
        Width = 680;
        Height = 640;
        MinWidth = 480;
        MinHeight = 360;
        FontSize = 13;
        Background = Brushes.White;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;

        var body = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
        body.Children.Add(new TextBlock
        {
            Text = Loc.T("Help"), FontSize = 20, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 8),
            Foreground = (Brush)Application.Current.FindResource("Accent"),
        });
        for (var i = 0; i < Sections.Length; i++)
        {
            body.Children.Add(Ui.Header($"{i + 1}. {Loc.T(Sections[i] + "_T")}", 10));
            foreach (var paragraph in Loc.T(Sections[i] + "_B").Split('\n'))
                body.Children.Add(Ui.Text(paragraph, 2));
        }

        // About, with the logo of MaxaSoft
        body.Children.Add(Ui.Header(Loc.T("About"), 18));
        var about = new DockPanel();
        var logo = new Image { Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/maxasoft-logo.png")), Width = 56, Height = 56, Margin = new Thickness(0, 2, 14, 0), VerticalAlignment = VerticalAlignment.Top, ToolTip = "MaxaSoft" };
        RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
        about.Children.Add(logo);
        about.Children.Add(Ui.Text(Ui.F("AboutText", Links.Version, Links.Installed)));
        body.Children.Add(about);
        var links = new TextBlock { Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
        links.Inlines.Add(Link(Loc.T("Website"), Links.Site));
        links.Inlines.Add(new Run("   ·   "));
        links.Inlines.Add(Link(Loc.T("SourceCode"), Links.Source));
        links.Inlines.Add(new Run("   ·   "));
        links.Inlines.Add(Link("❤ " + Loc.T("Donate"), Links.Donate));
        body.Children.Add(links);

        // By hand only; the automatic update stays quiet.
        var result = Ui.Text("", 4);
        Button? check = null;
        check = Ui.Button(Loc.T("CheckUpdates"), async (_, _) =>
        {
            check!.IsEnabled = false;
            result.Text = Loc.T("UpdateChecking");
            result.Text = await Updates.NowAsync();
            check.IsEnabled = true;
        });
        check.HorizontalAlignment = HorizontalAlignment.Left;
        check.Margin = new Thickness(0, 8, 0, 0);
        body.Children.Add(check);
        body.Children.Add(result);
        body.Children.Add(Ui.Text(Loc.T("DonateText"), 4, color: Brushes.DimGray));

        var close = Ui.Button(Loc.T("Close"), (_, _) => Close());
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 8, 20, 12);
        close.IsCancel = true;

        var root = new DockPanel();
        DockPanel.SetDock(close, Dock.Bottom);
        root.Children.Add(close);
        root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
        Content = root;
    }

    private static Hyperlink Link(string text, string url)
    {
        var link = new Hyperlink(new Run(text)) { NavigateUri = new Uri(url), ToolTip = url };
        link.RequestNavigate += (_, e) => { Links.Open(e.Uri.AbsoluteUri); e.Handled = true; };
        return link;
    }
}
