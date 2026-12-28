namespace MaxaRemote.Core.Infrastructure;

/// <summary>Where MaxaRemote keeps its own files on this machine.</summary>
public static class AppPaths
{
    /// <summary>Overridable for tests.</summary>
    public static string DataDirectory { get; set; } = DefaultDataDirectory();

    /// <summary>The language of the program ({"Language": "en"}, see <see cref="Languages"/>); the installer writes it first.</summary>
    public static string SettingsFile => Path.Combine(DataDirectory, "settings.json");

    /// <summary>Access to this computer: on/off, port, paired computers (written only by the service).</summary>
    public static string RemoteFile => Path.Combine(DataDirectory, "remote.json");

    /// <summary>The service's own certificate, encrypted with DPAPI (machine).</summary>
    public static string RemoteIdentityFile => Path.Combine(DataDirectory, "remote-identity.bin");

    /// <summary>Name of the control pipe between the window and the service (another name in test mode).</summary>
    public static string PipeName { get; set; } = "MaxaRemote.Control";

    /// <summary>
    /// Test mode of the service started by hand with --test-data (never as a Windows service):
    /// own data folder and pipe, connections only on 127.0.0.1, no firewall changes.
    /// </summary>
    public static bool TestMode { get; set; }

    private static string DefaultDataDirectory()
    {
        // C:\ProgramData\MaxaRemote on Windows: shared by the service (SYSTEM) and the window.
        var root = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
        if (string.IsNullOrEmpty(root))
            root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share");
        return Path.Combine(root, "MaxaRemote");
    }
}

/// <summary>
/// The 21 languages of MaxaRemote. The texts are in Lang\&lt;code&gt;.json: the same keys in every file
/// (a test checks it), so one more language is one more file and one more line here.
/// </summary>
public static class Languages
{
    /// <summary>The languages as they are shown in the list: their own names.</summary>
    public static readonly (string Code, string Name)[] Names =
    {
        ("en", "English"), ("bg", "Български"), ("de", "Deutsch"), ("fr", "Français"), ("es", "Español"), ("it", "Italiano"),
        ("pt", "Português"), ("pt-BR", "Português (Brasil)"), ("nl", "Nederlands"), ("pl", "Polski"), ("cs", "Čeština"), ("hu", "Magyar"),
        ("ro", "Română"), ("ru", "Русский"), ("el", "Ελληνικά"), ("tr", "Türkçe"), ("sv", "Svenska"), ("ja", "日本語"),
        ("ko", "한국어"), ("zh-CN", "简体中文"), ("id", "Bahasa Indonesia"),
    };

    public static readonly string[] All = Names.Select(n => n.Code).ToArray();

    public static string Normalize(string? code) => code is not null && All.Contains(code) ? code : "en";

    /// <summary>The language for a Windows display language ("de-AT" → "de"); English when it is not one of the 21.</summary>
    public static string For(System.Globalization.CultureInfo windows)
    {
        if (All.Contains(windows.Name)) return windows.Name;
        var two = windows.TwoLetterISOLanguageName;
        // Traditional Chinese is another script: English instead of Simplified Chinese.
        if (two == "zh") return windows.Name.Contains("Hant") || windows.Name is "zh-TW" or "zh-HK" or "zh-MO" ? "en" : "zh-CN";
        return Normalize(two);
    }

    /// <summary>All texts of a language.</summary>
    public static Dictionary<string, string> Load(string code)
    {
        using var stream = typeof(Languages).Assembly.GetManifestResourceStream($"Lang.{Normalize(code)}.json")
                           ?? throw new InvalidOperationException("No texts for " + code);
        return System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(stream)!;
    }
}

/// <summary>The few settings of the program on this computer.</summary>
public sealed class AppSettings
{
    /// <summary>One of <see cref="Languages.All"/>; the language of Windows until one is chosen.</summary>
    public string Language { get; set; } = Languages.For(System.Globalization.CultureInfo.CurrentUICulture);

    public static AppSettings Load()
    {
        try { return JsonStore.LoadOrNew<AppSettings>(AppPaths.SettingsFile); }
        catch (Exception) { return new AppSettings(); }
    }

    public void Save() => JsonStore.Save(AppPaths.SettingsFile, this);
}
