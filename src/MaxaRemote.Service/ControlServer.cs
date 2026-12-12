using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Running;

namespace MaxaRemote.Service;

/// <summary>
/// Named pipe for the window on this computer. Only administrators and SYSTEM may connect:
/// switching access on and pairing a computer decide who may use this screen.
/// </summary>
public sealed class ControlServer : BackgroundService
{
    private readonly CommandHandler _handler;
    private readonly ILogger<ControlServer> _logger;

    public ControlServer(CommandHandler handler, ILogger<ControlServer> logger)
    {
        _handler = handler;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // After the start (as in MaxaBackup), never before: the service must answer Windows quickly.
        if (AppPaths.TestMode) Directory.CreateDirectory(AppPaths.DataDirectory);
        else
        {
            try { DataFolder.Secure(); }
            catch (Exception ex) { _logger.LogWarning(ex, "Data folder could not be secured"); }
        }
        await Task.Yield();
        while (!stoppingToken.IsCancellationRequested)
        {
            NamedPipeServerStream? pipe = null;
            try
            {
                pipe = CreatePipe();
                await pipe.WaitForConnectionAsync(stoppingToken);
                var connected = pipe;
                pipe = null;
                _ = Task.Run(() => HandleAsync(connected, stoppingToken), stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Control pipe error");
                await Task.Delay(1000, stoppingToken);
            }
            finally
            {
                pipe?.Dispose();
            }
        }
    }

    private static NamedPipeServerStream CreatePipe()
    {
        var security = new PipeSecurity();
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null), PipeAccessRights.FullControl, AccessControlType.Allow));
        // Test mode (started by hand): also the user who started it.
        if (AppPaths.TestMode && WindowsIdentity.GetCurrent().User is { } me)
            security.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.FullControl, AccessControlType.Allow));
        return NamedPipeServerStreamAcl.Create(AppPaths.PipeName, PipeDirection.InOut,
            NamedPipeServerStream.MaxAllowedServerInstances, PipeTransmissionMode.Byte, PipeOptions.Asynchronous,
            inBufferSize: 0, outBufferSize: 0, security);
    }

    private async Task HandleAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        await using (pipe)
        {
            try
            {
                var request = await LineIO.ReadJsonAsync<ControlRequest>(pipe, LineIO.MaxRequestBytes, ct);
                if (request is null) return;
                var response = _handler.Handle(request);
                await LineIO.WriteJsonAsync(pipe, response, ct);
            }
            catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
            {
                _logger.LogWarning(ex, "Bad control request");
            }
        }
    }
}

/// <summary>
/// C:\ProgramData\MaxaRemote holds the certificate and the open pairing code: only SYSTEM and administrators get in.
/// </summary>
public static class DataFolder
{
    public static void Secure()
    {
        var dir = new DirectoryInfo(AppPaths.DataDirectory);
        dir.Create();
        var security = new DirectorySecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        const InheritanceFlags inherit = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
            security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), FileSystemRights.FullControl, inherit, PropagationFlags.None, AccessControlType.Allow));
        dir.SetAccessControl(security);
    }
}
