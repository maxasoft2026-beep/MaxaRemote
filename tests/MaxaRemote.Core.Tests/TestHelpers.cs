using System.Net;
using System.Net.Sockets;
using MaxaRemote.Core.Infrastructure;

namespace MaxaRemote.Core.Tests;

/// <summary>A temporary folder for one test, deleted afterwards.</summary>
public sealed class Sandbox : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("maxaremote-test-").FullName;

    public Sandbox() => AppPaths.DataDirectory = Path.Combine(Root, "programdata");

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); } catch { /* best effort */ }
    }
}

public static class Net
{
    public static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}
