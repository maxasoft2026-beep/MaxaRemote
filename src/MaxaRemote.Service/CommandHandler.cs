using MaxaRemote.Core.Remote;
using MaxaRemote.Core.Running;

namespace MaxaRemote.Service;

/// <summary>
/// Requests from the window on this computer (the pipe): switch access on or off, pairing, paired computers.
/// Never reachable from another computer – the TLS listener answers only "pair", "ping" and "desktop".
/// </summary>
public sealed class CommandHandler
{
    private readonly RemoteHost _remote;
    private readonly MaxaRemote.Core.Update.Updater _updater;
    private readonly UpdateService _updates;
    private readonly ILogger<CommandHandler> _logger;

    public CommandHandler(RemoteHost remote, MaxaRemote.Core.Update.Updater updater, UpdateService updates, ILogger<CommandHandler> logger)
    {
        _remote = remote;
        _updater = updater;
        _updates = updates;
        _logger = logger;
    }

    public ControlResponse Handle(ControlRequest request)
    {
        ControlResponse response;
        try
        {
            response = HandleCore(request);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Request {Command} failed", request.Command);
            response = new ControlResponse { Message = ex.Message };
        }
        response.Version = RemoteListener.Version;
        response.MachineName = Environment.MachineName;
        return response;
    }

    private ControlResponse HandleCore(ControlRequest request)
    {
        switch (request.Command.ToLowerInvariant())
        {
            case "ping":
                return new ControlResponse { Ok = true };

            case "remote-get":
                return new ControlResponse { Ok = true, Remote = _remote.GetInfo() };

            case "remote-set":
            {
                var current = _remote.Snapshot();
                _remote.Set(request.RemoteEnabled ?? current.Enabled, request.RemotePort ?? current.Port);
                _logger.LogInformation("Access to this computer: {State}, port {Port}",
                    _remote.Snapshot().Enabled ? "on" : "off", _remote.Snapshot().Port);
                return new ControlResponse { Ok = true, Remote = _remote.GetInfo() };
            }

            case "remote-pair-start":
                _remote.StartPairing();
                _logger.LogInformation("Pairing code shown");
                return new ControlResponse { Ok = true, Remote = _remote.GetInfo() };

            case "remote-pair-stop":
                _remote.StopPairing();
                return new ControlResponse { Ok = true, Remote = _remote.GetInfo() };

            case "remote-remove-client":
                if (string.IsNullOrEmpty(request.ClientThumbprint)) return new ControlResponse { Message = "No computer chosen." };
                if (_remote.RemoveClient(request.ClientThumbprint)) _logger.LogInformation("Paired computer removed");
                return new ControlResponse { Ok = true, Remote = _remote.GetInfo() };

            case "connection-log":
                return new ControlResponse { Ok = true, Log = ConnectionLog.ForThisComputer().Read() };

            case "update-now":
            {
                // "Update now" in the window: check at once and install even though the window is open
                // (the installer closes it). The answer comes before the installer starts.
                var result = _updater.CheckAndApplyAsync(_updates.InUse, now: true).GetAwaiter().GetResult();
                _logger.LogInformation("Update now: {Result}", result);
                return new ControlResponse { Ok = true, Message = result };
            }

            default:
                return new ControlResponse { Message = $"Unknown command: {request.Command}" };
        }
    }
}
