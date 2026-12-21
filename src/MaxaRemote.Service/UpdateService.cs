using System.Diagnostics;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Update;

namespace MaxaRemote.Service;

/// <summary>
/// Quiet automatic update: two minutes after the start and then once a day (24 hours, up to two more or less).
/// No retries in between: a failed check waits for the next one. MaxaRemote is "in use" while a
/// remote desktop session runs to or from this computer, or the window is open; then a downloaded update waits;
/// whether it may be installed is looked at every minute on this computer only, without the network.
/// </summary>
public sealed class UpdateService : BackgroundService
{
    private readonly Updater _updater;
    private readonly DesktopHost _desktop;
    private readonly ILogger<UpdateService> _logger;

    public UpdateService(Updater updater, DesktopHost desktop, ILogger<UpdateService> logger)
    {
        _updater = updater;
        _desktop = desktop;
        _logger = logger;
    }

    /// <summary>A session to this computer, or a MaxaRemote window (also a session from here) in any session of Windows.</summary>
    public bool InUse()
    {
        if (_desktop.Busy) return true;
        try
        {
            var windows = Process.GetProcessesByName("MaxaRemote");
            foreach (var p in windows) p.Dispose();
            return windows.Length > 0;
        }
        catch { return true; }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // This version runs: the update script that installed it may stop waiting.
        Updater.MarkHealthy(AppPaths.DataDirectory);
        if (AppPaths.TestMode) return;
        try
        {
            await Task.Delay(TimeSpan.FromMinutes(2), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                var result = await _updater.CheckAndApplyAsync(InUse, now: false, stoppingToken);
                if (result.StartsWith("installing", StringComparison.Ordinal)) _logger.LogInformation("Update: {Result}", result);
                var next = DateTime.UtcNow + Updater.NextCheck();
                while (DateTime.UtcNow < next)
                {
                    await Task.Delay(TimeSpan.FromMinutes(1), stoppingToken);
                    if (await _updater.ApplyReadyAsync(InUse, stoppingToken)) _logger.LogInformation("Update: installing the version that waited");
                }
            }
        }
        catch (OperationCanceledException) { }
    }
}
