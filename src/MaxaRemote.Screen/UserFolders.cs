using System.ComponentModel;
using System.Runtime.InteropServices;

namespace MaxaRemote.Screen;

/// <summary>
/// Folders of the user who is signed in on the screen. The helper runs as SYSTEM in that user's session, so its
/// own "Desktop" would be the one of SYSTEM: the user's token is asked from Windows instead.
/// </summary>
internal static class UserFolders
{
    private static readonly Guid DesktopId = new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641");

    /// <summary>The Desktop of the signed-in user; the Public Desktop when nobody is signed in (lock screen after a restart).</summary>
    public static string Desktop()
    {
        try
        {
            var session = WTSGetActiveConsoleSessionId();
            if (session != 0xFFFFFFFF && WTSQueryUserToken(session, out var token))
            {
                try
                {
                    if (SHGetKnownFolderPath(DesktopId, 0, token, out var path) == 0)
                    {
                        try { return Marshal.PtrToStringUni(path)!; }
                        finally { Marshal.FreeCoTaskMem(path); }
                    }
                }
                finally { CloseHandle(token); }
            }
        }
        catch (Exception ex) when (ex is Win32Exception or DllNotFoundException or EntryPointNotFoundException) { }
        // Not SYSTEM (test mode, started by hand): the Desktop of whoever runs it.
        if (!System.Security.Principal.WindowsIdentity.GetCurrent().IsSystem)
            return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        return Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
    }

    [DllImport("kernel32.dll")] private static extern uint WTSGetActiveConsoleSessionId();
    [DllImport("wtsapi32.dll", SetLastError = true)] private static extern bool WTSQueryUserToken(uint session, out IntPtr token);
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath([MarshalAs(UnmanagedType.LPStruct)] Guid id, uint flags, IntPtr token, out IntPtr path);
    [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr h);
}
