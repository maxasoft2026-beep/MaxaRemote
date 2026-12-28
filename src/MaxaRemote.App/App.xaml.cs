using System.Windows;
using MaxaRemote.Core.Infrastructure;

namespace MaxaRemote.App;

public partial class App : Application
{
    private void App_Startup(object sender, StartupEventArgs e)
    {
        // The language chosen in the installer (or later in the window); before that the one of Windows.
        Loc.I.SetLanguage(AppSettings.Load().Language);
        // So that Chinese and Japanese text gets its own shapes of the common characters.
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(System.Windows.Markup.XmlLanguage.GetLanguage(Loc.I.Language)));
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
