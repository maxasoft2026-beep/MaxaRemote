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

/// <summary>The languages of MaxaRemote (Ogi, 19.12.2026): English first (default), then the others.</summary>
public static class Languages
{
    public static readonly string[] All = { "en", "bg", "de", "fr", "es", "it" };

    public static string Normalize(string? code) => code is not null && All.Contains(code) ? code : "en";
}

/// <summary>The few settings of the program on this computer.</summary>
public sealed class AppSettings
{
    /// <summary>"en" (default), "bg", "de", "fr", "es" or "it".</summary>
    public string Language { get; set; } = "en";

    public static AppSettings Load()
    {
        try { return JsonStore.LoadOrNew<AppSettings>(AppPaths.SettingsFile); }
        catch (Exception) { return new AppSettings(); }
    }

    public void Save() => JsonStore.Save(AppPaths.SettingsFile, this);
}
