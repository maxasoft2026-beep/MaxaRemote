using System.Windows;
using MaxaRemote.Core.Infrastructure;

namespace MaxaRemote.App;

public partial class App : Application
{
    private void App_Startup(object sender, StartupEventArgs e)
    {
        // The language chosen in the installer (or later in the window), English by default.
        Loc.I.SetLanguage(AppSettings.Load().Language);
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
