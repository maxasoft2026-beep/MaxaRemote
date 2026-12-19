using System.Diagnostics;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Remote;

namespace MaxaRemote.Service;

/// <summary>Access from other computers: the TLS listener and the Windows firewall rule that goes with it.</summary>
public sealed class RemoteServer : BackgroundService
{
    private readonly RemoteHost _host;
    private readonly DesktopHost _desktop;
    private readonly ILogger<RemoteServer> _logger;

    public RemoteServer(RemoteHost host, DesktopHost desktop, ILogger<RemoteServer> logger)
    {
        _host = host;
        _desktop = desktop;
        _logger = logger;
        _host.ConfigChanged += config => Firewall.Apply(config, _logger);
    }

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // The rule may be missing after an update or a firewall reset.
        Firewall.Apply(_host.Snapshot(), _logger);
        var listener = new RemoteListener(_host, _desktop.RunAsync,
            message => _logger.LogInformation("{Message}", message),
            bindAddress: AppPaths.TestMode ? System.Net.IPAddress.Loopback : null,
            connectionLog: ConnectionLog.ForThisComputer());
        return listener.RunAsync(stoppingToken);
    }
}

/// <summary>
/// One inbound rule for the service, only for the local network and VPN ranges.
/// Switched off → the rule is removed.
/// </summary>
public static class Firewall
{
    public const string RuleName = "MaxaRemote";

    public static void Apply(RemoteConfig config, ILogger logger)
    {
        if (!OperatingSystem.IsWindows() || AppPaths.TestMode) return;
        try
        {
            Netsh($"advfirewall firewall delete rule name=\"{RuleName}\"");
            if (!config.Enabled) return;
            var exe = Environment.ProcessPath ?? "";
            var code = Netsh($"advfirewall firewall add rule name=\"{RuleName}\" dir=in action=allow protocol=TCP " +
                             $"localport={config.Port} remoteip={NetworkRules.FirewallRemoteIps} profile=any program=\"{exe}\"");
            if (code != 0) logger.LogWarning("Firewall rule could not be added (netsh exit code {Code})", code);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Firewall rule could not be changed");
        }
    }

    private static int Netsh(string arguments)
    {
        using var p = Process.Start(new ProcessStartInfo("netsh.exe", arguments)
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        })!;
        p.StandardOutput.ReadToEnd();
        p.StandardError.ReadToEnd();
        p.WaitForExit(15000);
        return p.ExitCode;
    }
}
