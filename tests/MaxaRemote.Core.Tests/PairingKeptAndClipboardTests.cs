using System.Net;
using System.Net.Sockets;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Remote;
using MaxaRemote.Core.Running;

namespace MaxaRemote.Core.Tests;

/// <summary>The pairing code is valid for 3 days and survives a restart of the service.</summary>
public sealed class PairingCodeKeptTests : IDisposable
{
    private readonly Sandbox _dir = new();
    private string ConfigFile => Path.Combine(_dir.Root, "remote.json");

    private RemoteHost NewHost()
    {
        var host = new RemoteHost(ConfigFile, Path.Combine(_dir.Root, "server.bin"), machineScope: false);
        return host;
    }

    public void Dispose() => _dir.Dispose();

    private static string Proof(RemoteHost host, string code, string client) =>
        Pairing.Proof(code, "client", Identity.Thumbprint(host.Certificate), client);

    [Fact]
    public void CodeIsValidForThreeDays()
    {
        var host = NewHost();
        host.Set(true, 47812);
        host.StartPairing();
        var until = host.GetInfo().PairingExpiresUtc!.Value;
        Assert.InRange(until - DateTime.UtcNow, TimeSpan.FromDays(3) - TimeSpan.FromMinutes(1), TimeSpan.FromDays(3));
    }

    [Fact]
    public void CodeSurvivesARestartAndIsNotInTheFileAsPlainText()
    {
        var host = NewHost();
        host.Set(true, 47812);
        var code = host.StartPairing();
        var until = host.GetInfo().PairingExpiresUtc;
        Assert.DoesNotContain(Pairing.Normalize(code), Pairing.Normalize(File.ReadAllText(ConfigFile)));

        var again = NewHost(); // e.g. the computer was restarted
        Assert.Equal(code, again.GetInfo().PairingCode);
        Assert.Equal(until, again.GetInfo().PairingExpiresUtc);
        var (ok, _, _) = again.TryPair("CLIENT1", "laptop", Proof(again, code, "CLIENT1"));
        Assert.True(ok);

        // Used once: gone, also after the next restart.
        Assert.Null(NewHost().GetInfo().PairingCode);
        Assert.Single(NewHost().Snapshot().Clients);
    }

    [Fact]
    public void ClosedByHandStaysClosedAfterARestart()
    {
        var host = NewHost();
        host.Set(true, 47812);
        host.StartPairing();
        host.StopPairing();
        Assert.Null(NewHost().GetInfo().PairingCode);
    }

    [Fact]
    public void WrongTriesAreCountedOverARestart()
    {
        var host = NewHost();
        host.Set(true, 47812);
        var code = host.StartPairing();
        for (var i = 0; i < Pairing.MaxWrongAttempts - 1; i++)
            Assert.False(host.TryPair("X", "x", "wrong").Ok);

        var again = NewHost();
        Assert.Equal(code, again.GetInfo().PairingCode);
        Assert.False(again.TryPair("X", "x", "wrong").Ok); // the fifth one
        Assert.Null(again.GetInfo().PairingCode);
        Assert.Null(NewHost().GetInfo().PairingCode);
    }

    [Fact]
    public void ExpiredCodeIsNotTakenBack()
    {
        var host = NewHost();
        host.Set(true, 47812);
        host.StartPairing();
        var config = JsonStore.LoadOrNew<RemoteConfig>(ConfigFile);
        config.OpenPairing!.ExpiresUtc = DateTime.UtcNow.AddMinutes(-1);
        JsonStore.Save(ConfigFile, config);
        Assert.Null(NewHost().GetInfo().PairingCode);
    }

    [Fact]
    public void SwitchingRemoteManagementOffClosesTheCode()
    {
        var host = NewHost();
        host.Set(true, 47812);
        host.StartPairing();
        host.Set(false, 47812);
        Assert.Null(JsonStore.LoadOrNew<RemoteConfig>(ConfigFile).OpenPairing);
        host.Set(true, 47812);
        Assert.Null(NewHost().GetInfo().PairingCode);
    }
}

public class ClipboardSyncTests
{
    [Fact]
    public void TextIsSentOnceAndNotSentBack()
    {
        var sync = new ClipboardSync();
        Assert.True(sync.ShouldSend("копие 1"));
        Assert.False(sync.ShouldSend("копие 1"));      // the window was activated again, nothing new
        sync.Received("от сървъра");
        Assert.False(sync.ShouldSend("от сървъра"));   // came from there: not sent back
        Assert.True(sync.ShouldSend("копие 2"));
        Assert.False(sync.ShouldSend(""));
        Assert.False(sync.ShouldSend(null));
        Assert.False(sync.ShouldSend(new string('x', DesktopProtocol.MaxClipboardChars + 1)));
    }

    [Fact]
    public void ClipboardMessageKeepsCyrillicAndLines()
    {
        var text = "Ред 1\r\nРед 2 – „кавички“ €";
        Assert.Equal(text, DesktopProtocol.ReadClipboard(DesktopProtocol.Clipboard(text)!));
        Assert.Null(DesktopProtocol.Clipboard(""));
    }
}

/// <summary>Copied text goes both ways over the real TLS connection.</summary>
public sealed class ClipboardSessionTests : IDisposable
{
    private readonly Sandbox _dir = new();
    private readonly CancellationTokenSource _stop = new();

    public void Dispose()
    {
        _stop.Cancel();
        _dir.Dispose();
    }

    [Fact]
    public async Task TextGoesBothWays()
    {
        var port = FreePort();
        var host = new RemoteHost(Path.Combine(_dir.Root, "remote.json"), Path.Combine(_dir.Root, "server.bin"), machineScope: false);
        host.Set(true, port);
        var gotOnServer = new TaskCompletionSource<string>();
        var listener = new RemoteListener(host,
            desktop: async (c, _, ct) =>
            {
                await DesktopProtocol.WriteAsync(c, DesktopFrame.Hello, DesktopProtocol.Hello(100, 100), ct);
                while (await DesktopProtocol.ReadAsync(c, ct) is { } msg)
                {
                    if (msg.Kind != DesktopFrame.Clipboard) continue;
                    gotOnServer.TrySetResult(DesktopProtocol.ReadClipboard(msg.Payload));
                    await DesktopProtocol.WriteAsync(c, DesktopFrame.Clipboard, DesktopProtocol.Clipboard("копирано на сървъра")!, ct);
                }
            });
        _ = listener.RunAsync(_stop.Token);
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!host.Listening && DateTime.UtcNow < until) await Task.Delay(20);

        var cert = Identity.LoadOrCreate(Path.Combine(_dir.Root, "laptop.bin"), "laptop", machineScope: false);
        var computer = await RemoteChannel.PairAsync("127.0.0.1", port, host.StartPairing(), "Server", cert);
        await using var client = await DesktopClient.ConnectAsync(computer, cert);

        await client.SendClipboardAsync("копирано на лаптопа");
        Assert.Equal("копирано на лаптопа", await gotOnServer.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        var back = await client.ReadAsync(CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(DesktopFrame.Clipboard, back!.Value.Kind);
        Assert.Equal("копирано на сървъра", DesktopProtocol.ReadClipboard(back.Value.Payload));
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}
