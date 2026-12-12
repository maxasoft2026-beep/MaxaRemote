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
    private readonly ILogger<CommandHandler> _logger;

    public CommandHandler(RemoteHost remote, ILogger<CommandHandler> logger)
    {
        _remote = remote;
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

            default:
                return new ControlResponse { Message = $"Unknown command: {request.Command}" };
        }
    }
}
