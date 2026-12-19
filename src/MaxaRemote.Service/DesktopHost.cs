using System.ComponentModel;
using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Remote;

namespace MaxaRemote.Service;

/// <summary>
/// Remote desktop on this computer. The service runs in session 0 and cannot see the screen,
/// so for each session it starts the screen helper (MaxaRemote.Screen.exe) in the session that is on
/// the screen and passes the bytes between it and the paired computer. One session at a time.
/// </summary>
public sealed class DesktopHost
{
    private readonly ILogger<DesktopHost> _logger;
    private readonly SemaphoreSlim _one = new(1, 1);

    public DesktopHost(ILogger<DesktopHost> logger) => _logger = logger;

    /// <summary>A remote desktop session to this computer is open.</summary>
    public bool Busy => _one.CurrentCount == 0;

    public async Task RunAsync(Stream connection, string clientName, CancellationToken ct)
    {
        if (!await _one.WaitAsync(0, ct))
        {
            await RefuseAsync(connection, "Another remote desktop session is open on this computer.", ct);
            return;
        }
        Process? helper = null;
        // Ctrl+Alt+Del: Windows accepts a software one only from a service (SoftwareSASGeneration = 1,
        // the usual setting), not from the helper. The helper asks over this pipe and the service sends it.
        var sasName = "MaxaRemote.Sas." + Guid.NewGuid().ToString("N");
        using var sasStop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var sasLoop = Task.CompletedTask;
        try
        {
            var pipeName = "MaxaRemote.Screen." + Guid.NewGuid().ToString("N");
            await using var pipe = CreatePipe(pipeName);
            sasLoop = SasLoopAsync(sasName, sasStop.Token);
            var exe = Path.Combine(AppContext.BaseDirectory, "MaxaRemote.Screen.exe");
            if (!File.Exists(exe))
            {
                await RefuseAsync(connection, "The screen helper (MaxaRemote.Screen.exe) is missing on this computer. Reinstall MaxaRemote.", ct);
                return;
            }
            var arguments = $"--pipe {pipeName} --sas {sasName} --client \"{Clean(clientName)}\" --lang {Language()}";
            try
            {
                helper = AppPaths.TestMode || !IsSystem()
                    ? Process.Start(new ProcessStartInfo(exe, arguments) { UseShellExecute = false })
                    : SessionLauncher.StartInConsoleSession(exe, arguments);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Remote desktop: the screen helper could not be started");
                await RefuseAsync(connection, "The screen helper could not be started: " + ex.Message, ct);
                return;
            }

            using (var wait = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                wait.CancelAfter(TimeSpan.FromSeconds(20));
                try { await pipe.WaitForConnectionAsync(wait.Token); }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    await RefuseAsync(connection, "The screen helper did not answer.", ct);
                    return;
                }
            }

            // Bytes both ways until one side closes: the window, the helper ("Disconnect") or the service.
            using var end = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var toWindow = pipe.CopyToAsync(connection, end.Token);
            var toHelper = connection.CopyToAsync(pipe, end.Token);
            await Task.WhenAny(toWindow, toHelper);
            end.Cancel();
            try { await Task.WhenAll(toWindow, toHelper); } catch { /* the other direction was cut */ }
        }
        finally
        {
            sasStop.Cancel();
            try { await sasLoop; } catch { /* ended with the session */ }
            try { if (helper is { HasExited: false }) helper.Kill(); } catch { /* already gone */ }
            helper?.Dispose();
            _one.Release();
        }
    }

    /// <summary>
    /// Serves the helper's Ctrl+Alt+Del requests (one byte each) for the length of the session.
    /// At most one a second: a stuck key on the other side cannot flood the logon screen.
    /// </summary>
    private async Task SasLoopAsync(string name, CancellationToken ct)
    {
        var last = DateTime.MinValue;
        var one = new byte[1];
        while (!ct.IsCancellationRequested)
        {
            await using var sas = CreatePipe(name);
            try { await sas.WaitForConnectionAsync(ct); }
            catch (OperationCanceledException) { return; }
            try
            {
                while (await sas.ReadAsync(one, ct) == 1)
                {
                    if (one[0] != 1 || DateTime.UtcNow - last < TimeSpan.FromSeconds(1)) continue;
                    last = DateTime.UtcNow;
                    try
                    {
                        SendSAS(false);
                        _logger.LogInformation("Remote desktop: Ctrl+Alt+Del sent");
                    }
                    catch (Exception ex) when (ex is DllNotFoundException or EntryPointNotFoundException)
                    {
                        _logger.LogWarning(ex, "Remote desktop: Ctrl+Alt+Del is not available on this computer");
                    }
                }
            }
            catch (OperationCanceledException) { return; }
            catch (IOException) { /* the helper closed its end: wait for it again */ }
        }
    }

    /// <summary>Ctrl+Alt+Del from a service running as SYSTEM (sas.dll, Windows 7 and newer).</summary>
    [DllImport("sas.dll")] private static extern void SendSAS(bool asUser);

    private static string Clean(string name) => new(name.Where(c => c != '"' && !char.IsControl(c)).Take(64).ToArray());

    private static string Language()
    {
        try { return AppSettings.Load().Language == "bg" ? "bg" : "en"; }
        catch { return "en"; }
    }

    private static bool IsSystem()
    {
        using var me = WindowsIdentity.GetCurrent();
        return me.IsSystem;
    }

    /// <summary>The pipe to the helper: only SYSTEM (the helper runs as SYSTEM in the user's session).</summary>
    private static NamedPipeServerStream CreatePipe(string name)
    {
        if (AppPaths.TestMode || !IsSystem())
            return new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous,
            0, 0, security);
    }

    private static async Task RefuseAsync(Stream connection, string message, CancellationToken ct)
    {
        try { await DesktopProtocol.WriteAsync(connection, DesktopFrame.Error, DesktopProtocol.Error(message), ct); }
        catch { /* the window is gone */ }
    }
}

/// <summary>
/// Starts a program as SYSTEM in the session that is on the screen (the console session), on its
/// interactive desktop. Only a service running as SYSTEM can do this.
/// </summary>
internal static class SessionLauncher
{
    public static Process StartInConsoleSession(string exe, string arguments)
    {
        var session = WTSGetActiveConsoleSessionId();
        if (session == 0xFFFFFFFF) throw new InvalidOperationException("No session is on the screen of this computer.");

        EnablePrivilege("SeTcbPrivilege");
        EnablePrivilege("SeAssignPrimaryTokenPrivilege");
        EnablePrivilege("SeIncreaseQuotaPrivilege");

        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ALL_ACCESS, out var own)) throw new Win32Exception();
        IntPtr token = IntPtr.Zero;
        try
        {
            if (!DuplicateTokenEx(own, TOKEN_ALL_ACCESS, IntPtr.Zero, 2 /* SecurityImpersonation */, 1 /* TokenPrimary */, out token))
                throw new Win32Exception();
            if (!SetTokenInformation(token, 12 /* TokenSessionId */, ref session, sizeof(uint))) throw new Win32Exception();

            var si = new STARTUPINFO { cb = Marshal.SizeOf<STARTUPINFO>(), lpDesktop = @"winsta0\default" };
            var commandLine = new StringBuilder($"\"{exe}\" {arguments}");
            if (!CreateProcessAsUser(token, exe, commandLine, IntPtr.Zero, IntPtr.Zero, false, CREATE_NO_WINDOW, IntPtr.Zero,
                    Path.GetDirectoryName(exe), ref si, out var pi))
                throw new Win32Exception();
            CloseHandle(pi.hThread);
            try { return Process.GetProcessById(pi.dwProcessId); }
            finally { CloseHandle(pi.hProcess); }
        }
        finally
        {
            if (token != IntPtr.Zero) CloseHandle(token);
            CloseHandle(own);
        }
    }

    private static void EnablePrivilege(string name)
    {
        if (!OpenProcessToken(Process.GetCurrentProcess().Handle, TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, out var token)) return;
        try
        {
            if (!LookupPrivilegeValue(null, name, out var luid)) return;
            var tp = new TOKEN_PRIVILEGES { PrivilegeCount = 1, Luid = luid, Attributes = SE_PRIVILEGE_ENABLED };
            AdjustTokenPrivileges(token, false, ref tp, 0, IntPtr.Zero, IntPtr.Zero);
        }
        finally
        {
            CloseHandle(token);
        }
    }

    private const uint TOKEN_ALL_ACCESS = 0xF01FF, TOKEN_ADJUST_PRIVILEGES = 0x20, TOKEN_QUERY = 0x8;
    private const uint SE_PRIVILEGE_ENABLED = 0x2, CREATE_NO_WINDOW = 0x08000000;

    [StructLayout(LayoutKind.Sequential)]
    private struct LUID { public uint Low; public int High; }

    [StructLayout(LayoutKind.Sequential)]
    private struct TOKEN_PRIVILEGES { public uint PrivilegeCount; public LUID Luid; public uint Attributes; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct STARTUPINFO
    {
        public int cb;
        public string? lpReserved, lpDesktop, lpTitle;
        public int dwX, dwY, dwXSize, dwYSize, dwXCountChars, dwYCountChars, dwFillAttribute, dwFlags;
        public short wShowWindow, cbReserved2;
        public IntPtr lpReserved2, hStdInput, hStdOutput, hStdError;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct PROCESS_INFORMATION { public IntPtr hProcess, hThread; public int dwProcessId, dwThreadId; }

    [DllImport("kernel32.dll")] private static extern uint WTSGetActiveConsoleSessionId();
    [DllImport("kernel32.dll", SetLastError = true)] private static extern bool CloseHandle(IntPtr h);
    [DllImport("advapi32.dll", SetLastError = true)] private static extern bool OpenProcessToken(IntPtr process, uint access, out IntPtr token);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool DuplicateTokenEx(IntPtr token, uint access, IntPtr attributes, int level, int type, out IntPtr newToken);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool SetTokenInformation(IntPtr token, int infoClass, ref uint info, int length);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool LookupPrivilegeValue(string? system, string name, out LUID luid);
    [DllImport("advapi32.dll", SetLastError = true)]
    private static extern bool AdjustTokenPrivileges(IntPtr token, bool disableAll, ref TOKEN_PRIVILEGES state, int length, IntPtr previous, IntPtr returnLength);
    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CreateProcessAsUser(IntPtr token, string application, StringBuilder commandLine, IntPtr processAttributes,
        IntPtr threadAttributes, bool inheritHandles, uint flags, IntPtr environment, string? directory, ref STARTUPINFO startup,
        out PROCESS_INFORMATION info);
}
