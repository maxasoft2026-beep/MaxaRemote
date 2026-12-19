using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Remote;
using MaxaRemote.Service;

// MaxaRemote service: lets paired computers see and use the screen of this computer (remote desktop),
// also at the lock screen and when nobody is logged in. Off until switched on at this computer.
// The installer registers it as the Windows service "MaxaRemote".
// Nothing slow may run before host.Run(): Windows waits only 30 s for the service to answer
// (the data folder is secured later, in ControlServer).
//
// For trying it out without installing (developer use): MaxaRemote.Service.exe --test-data C:\Temp\MRTest
// Allowed only when started by hand, not as a Windows service.
var testIndex = Array.IndexOf(args, "--test-data");
if (testIndex >= 0 && testIndex + 1 < args.Length && !Microsoft.Extensions.Hosting.WindowsServices.WindowsServiceHelpers.IsWindowsService())
{
    AppPaths.DataDirectory = Path.GetFullPath(args[testIndex + 1]);
    AppPaths.PipeName += ".Test";
    AppPaths.TestMode = true;
}

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddWindowsService(options => options.ServiceName = "MaxaRemote");
builder.Services.AddSingleton(_ => AppPaths.TestMode
    ? new RemoteHost(AppPaths.RemoteFile, AppPaths.RemoteIdentityFile, machineScope: false)
    : RemoteHost.ForThisComputer());
builder.Services.AddSingleton(sp => new MaxaRemote.Core.Update.Updater(AppPaths.DataDirectory,
    message => sp.GetRequiredService<ILogger<UpdateService>>().LogInformation("{Message}", message)));
builder.Services.AddSingleton<UpdateService>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<UpdateService>());
builder.Services.AddSingleton<CommandHandler>();
builder.Services.AddSingleton<DesktopHost>();
builder.Services.AddHostedService<ControlServer>();
// Access from other computers (off until switched on at this computer): TLS, paired computers only, local network and VPN.
builder.Services.AddHostedService<RemoteServer>();

var host = builder.Build();
host.Run();
