using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Remote;

namespace MaxaRemote.Core.Update;

/// <summary>
/// Quiet automatic update (rule of 18.12.2026, the same as in MaxaScan): at the start and every 15 minutes the
/// service reads the common file with the versions of all MaxaSoft programs on maxasoft.app. A newer MaxaRemote is
/// downloaded from GitHub, checked (SHA-256 and the Certum signature of MaxaSoft) and installed without any window
/// while MaxaRemote is not in use. A helper script waits for the new version to report that it started well;
/// if it does not, it installs the previous one again.
/// </summary>
public sealed class Updater
{
    public const string App = "MaxaRemote";

    public static string VersionsUrl => Environment.GetEnvironmentVariable("MAXAREMOTE_VERSIONS_URL") is { Length: > 0 } u ? u : "https://maxasoft.app/versions.json";

    /// <summary>Who must have signed the installer (Certum Open Source certificate of MaxaSoft).</summary>
    public const string SignerSubject = "OGNYAN GEORGIEV ZDRAVKOV";

    private readonly string _dataDir;
    private readonly Action<string>? _log;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };
    private readonly SemaphoreSlim _one = new(1, 1);

    public Updater(string dataDir, Action<string>? log = null)
    {
        _dataDir = dataDir;
        _log = log;
    }

    private string UpdateDir => Path.Combine(_dataDir, "update");

    public sealed class Entry
    {
        public string Version { get; set; } = "";
        public string Url { get; set; } = "";
        public string Sha256 { get; set; } = "";
        public long Size { get; set; }
    }

    /// <summary>
    /// Reads the versions file: {"apps": {"MaxaRemote": {"version": "0.3.0", "url": "...", "sha256": "...", "size": 123}}}.
    /// Null when there is no newer version or the file cannot be read (then nothing happens, quietly).
    /// </summary>
    public async Task<Entry?> CheckAsync(CancellationToken ct = default)
    {
        try
        {
            using var doc = JsonDocument.Parse(await Http.GetStringAsync(VersionsUrl, ct));
            return Parse(doc, RemoteListener.Version);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>The entry of MaxaRemote when it is newer than <paramref name="current"/> and comes over https.</summary>
    public static Entry? Parse(JsonDocument doc, string current)
    {
        if (!doc.RootElement.TryGetProperty("apps", out var apps) || !apps.TryGetProperty(App, out var e)) return null;
        var entry = e.Deserialize<Entry>(JsonStore.Options);
        if (entry is null || !Versions.IsNewer(entry.Version, current)) return null;
        if (!entry.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return null;
        return entry;
    }

    /// <summary>
    /// Checks and, when a newer version is there, downloads it; installs it only when <paramref name="inUse"/>
    /// says MaxaRemote is not used (or <paramref name="now"/>: "Update now" pressed in the window).
    /// </summary>
    /// <returns>What happened, for the log and the window.</returns>
    public async Task<string> CheckAndApplyAsync(Func<bool> inUse, bool now = false, CancellationToken ct = default)
    {
        if (!await _one.WaitAsync(0, ct)) return "busy";
        try
        {
            var entry = await CheckAsync(ct);
            if (entry is null) return "up-to-date";
            var setup = await DownloadAsync(entry, ct);
            if (setup is null) return "failed";
            if (!now && inUse()) { _log?.Invoke($"Update {entry.Version} is ready, waits until MaxaRemote is not in use"); return "waiting"; }
            Apply(setup, entry.Version);
            return "installing " + entry.Version;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _log?.Invoke("update: " + ex.Message);
            return "failed";
        }
        finally
        {
            _one.Release();
        }
    }

    private async Task<string?> DownloadAsync(Entry entry, CancellationToken ct)
    {
        Directory.CreateDirectory(UpdateDir);
        var file = Path.Combine(UpdateDir, $"{App}-Setup-{entry.Version}.exe");
        if (!File.Exists(file) || !HashMatches(file, entry.Sha256))
        {
            var tmp = file + ".part";
            await using (var s = await Http.GetStreamAsync(entry.Url, ct))
            await using (var f = File.Create(tmp)) await s.CopyToAsync(f, ct);
            File.Move(tmp, file, true);
        }
        if (!HashMatches(file, entry.Sha256)) { _log?.Invoke($"Update {entry.Version}: SHA-256 does not match – not installed"); File.Delete(file); return null; }
        if (!SignedByMaxaSoft(file)) { _log?.Invoke($"Update {entry.Version}: not signed by MaxaSoft – not installed"); File.Delete(file); return null; }
        return file;
    }

    public static bool HashMatches(string file, string sha256)
    {
        using var s = File.OpenRead(file);
        return string.Equals(Convert.ToHexString(SHA256.HashData(s)), sha256.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Valid Authenticode signature (Windows checks it) by the MaxaSoft Certum certificate.</summary>
    public static bool SignedByMaxaSoft(string file)
    {
        if (!OperatingSystem.IsWindows() || !VerifyTrust(file)) return false;
        try
        {
#pragma warning disable SYSLIB0057
            var cert = X509Certificate.CreateFromSignedFile(file);
#pragma warning restore SYSLIB0057
            return cert.Subject.Contains(SignerSubject, StringComparison.OrdinalIgnoreCase);
        }
        catch (CryptographicException) { return false; }
    }

    /// <summary>
    /// Runs the installer quietly through a helper script that outlives the service (the installer stops it).
    /// The script installs, waits up to 3 minutes for health-&lt;version&gt;.ok and otherwise installs the previous version again.
    /// </summary>
    public void Apply(string setup, string version)
    {
        var installed = Path.Combine(UpdateDir, "installed");
        var previous = Directory.Exists(installed)
            ? Directory.GetFiles(installed, $"{App}-Setup-*.exe").OrderByDescending(f => f).FirstOrDefault()
            : null;
        // The new setup replaces the kept copy, so the previous one is set aside first for a way back.
        if (previous is not null)
        {
            var keep = Path.Combine(UpdateDir, "rollback-setup.exe");
            File.Copy(previous, keep, true);
            previous = keep;
        }
        var mark = Path.Combine(_dataDir, $"health-{version}.ok");
        var log = Path.Combine(_dataDir, "update.log");
        static string Q(string s) => s.Replace("'", "''");
        var script = new StringBuilder();
        script.AppendLine("$ErrorActionPreference = 'Continue'");
        script.AppendLine($"$log = '{Q(log)}'");
        script.AppendLine("function L($m) { Add-Content -Path $log -Value ((Get-Date -Format 'yyyy-MM-dd HH:mm:ss') + ' ' + $m) }");
        script.AppendLine($"L 'Installing {version}'");
        script.AppendLine($"Remove-Item -LiteralPath '{Q(mark)}' -ErrorAction SilentlyContinue");
        script.AppendLine($"$p = Start-Process -FilePath '{Q(setup)}' -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCANCEL','/UPDATE=1' -Wait -PassThru");
        script.AppendLine("L ('Installer exit code ' + $p.ExitCode)");
        script.AppendLine("$ok = $false");
        script.AppendLine($"for ($i = 0; $i -lt 36; $i++) {{ if (Test-Path -LiteralPath '{Q(mark)}') {{ $ok = $true; break }}; Start-Sleep -Seconds 5 }}");
        script.AppendLine($"if ($ok) {{ L 'Version {version} started well' }}");
        if (previous is not null)
        {
            script.AppendLine("else {");
            script.AppendLine($"  L 'Version {version} did not start - going back to the previous version'");
            script.AppendLine($"  Start-Process -FilePath '{Q(previous)}' -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/NOCANCEL','/UPDATE=1' -Wait");
            script.AppendLine("  L 'Previous version installed again'");
            script.AppendLine("}");
        }
        else script.AppendLine("else { L 'Version did not start and there is no previous installer to go back to' }");
        var ps1 = Path.Combine(UpdateDir, "apply-update.ps1");
        File.WriteAllText(ps1, script.ToString(), new UTF8Encoding(true));
        _log?.Invoke($"Installing update {version} quietly");
        Process.Start(new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"{ps1}\"")
        {
            UseShellExecute = false, CreateNoWindow = true,
        });
    }

    /// <summary>The new version started well: the update script waits for this mark before it gives up the old one.</summary>
    public static void MarkHealthy(string dataDir)
    {
        try { File.WriteAllText(Path.Combine(dataDir, $"health-{RemoteListener.Version}.ok"), DateTime.UtcNow.ToString("o")); } catch { }
    }

    // ---- WinVerifyTrust ----
    [DllImport("wintrust.dll", CharSet = CharSet.Unicode)]
    private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid action, ref WINTRUST_DATA data);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WINTRUST_FILE_INFO
    {
        public int cbStruct;
        public string pcwszFilePath;
        public IntPtr hFile, pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WINTRUST_DATA
    {
        public int cbStruct;
        public IntPtr pPolicyCallbackData, pSIPClientData;
        public int dwUIChoice, fdwRevocationChecks, dwUnionChoice;
        public IntPtr pFile;
        public int dwStateAction;
        public IntPtr hWVTStateData, pwszURLReference;
        public int dwProvFlags, dwUIContext;
        public IntPtr pSignatureSettings;
    }

    private static bool VerifyTrust(string file)
    {
        var fileInfo = new WINTRUST_FILE_INFO { cbStruct = Marshal.SizeOf<WINTRUST_FILE_INFO>(), pcwszFilePath = file };
        var pFile = Marshal.AllocHGlobal(Marshal.SizeOf<WINTRUST_FILE_INFO>());
        try
        {
            Marshal.StructureToPtr(fileInfo, pFile, false);
            var data = new WINTRUST_DATA
            {
                cbStruct = Marshal.SizeOf<WINTRUST_DATA>(),
                dwUIChoice = 2,          // WTD_UI_NONE
                fdwRevocationChecks = 0, // WTD_REVOKE_NONE
                dwUnionChoice = 1,       // WTD_CHOICE_FILE
                pFile = pFile,
                dwStateAction = 0,
                dwProvFlags = 0x80,      // WTD_CACHE_ONLY_URL_RETRIEVAL
            };
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            return WinVerifyTrust(IntPtr.Zero, ref action, ref data) == 0;
        }
        finally
        {
            Marshal.FreeHGlobal(pFile);
        }
    }
}
