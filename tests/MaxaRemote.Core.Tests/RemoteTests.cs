using System.Net;
using System.Net.Sockets;
using MaxaRemote.Core.Infrastructure;
using MaxaRemote.Core.Remote;
using MaxaRemote.Core.Running;

namespace MaxaRemote.Core.Tests;

public class PairingCodeTests
{
    [Fact]
    public void CodeIsSixDigitsInTwoGroups()
    {
        for (var i = 0; i < 50; i++)
        {
            var code = Pairing.NewCode();
            Assert.Matches("^[0-9]{3} [0-9]{3}$", code);
            Assert.True(Pairing.IsWellFormed(code.Replace(" ", "")));
            Assert.True(Pairing.IsWellFormed(code.Replace(" ", "-")));
        }
        Assert.False(Pairing.IsWellFormed("12345"));
        Assert.False(Pairing.IsWellFormed("12345A"));
        Assert.False(Pairing.IsWellFormed("ABCD-EFGH-JKLM"));
        Assert.Equal("482 913", Pairing.Format("482913"));
    }

    [Fact]
    public void VersionsWorkTogetherOnlyWithTheSameFirstTwoNumbers()
    {
        Assert.True(Versions.Compatible("0.3.0", "0.3.4"));
        Assert.False(Versions.Compatible("0.2.1", "0.3.0"));
        Assert.False(Versions.Compatible(null, "0.3.0"));
        Assert.True(Versions.IsNewer("0.3.10", "0.3.9"));
        Assert.False(Versions.IsNewer("0.3.0", "0.3.0"));
    }

    [Theory]
    [InlineData("192.168.2.10", true)]
    [InlineData("10.8.0.6", true)]       // OpenVPN / WireGuard
    [InlineData("172.20.1.1", true)]
    [InlineData("100.101.5.7", true)]    // Tailscale
    [InlineData("127.0.0.1", true)]
    [InlineData("fd7a:115c:a1e0::1", true)]
    [InlineData("8.8.8.8", false)]
    [InlineData("172.32.0.1", false)]
    [InlineData("100.128.0.1", false)]
    [InlineData("2a00:1450:4017::200e", false)]
    public void OnlyLocalNetworkAndVpnAddresses(string address, bool allowed) =>
        Assert.Equal(allowed, NetworkRules.IsAllowed(IPAddress.Parse(address)));

    [Fact]
    public void OwnPortSoMaxaBackupCanRunNextToIt() => Assert.Equal(47812, RemoteConfig.DefaultPort);
}

/// <summary>Pairing and the check of the connection over the real TLS listener.</summary>
public sealed class RemoteConnectionTests : IDisposable
{
    private readonly Sandbox _dir = new();
    private readonly RemoteHost _host;
    private readonly CancellationTokenSource _stop = new();
    private readonly int _port = Net.FreePort();

    public RemoteConnectionTests()
    {
        _host = new RemoteHost(Path.Combine(_dir.Root, "remote.json"), Path.Combine(_dir.Root, "server.bin"), machineScope: false);
        _host.Set(true, _port);
        var listener = new RemoteListener(_host, desktop: null);
        _ = listener.RunAsync(_stop.Token);
        WaitUntil(() => _host.Listening);
    }

    public void Dispose()
    {
        _stop.Cancel();
        _dir.Dispose();
    }

    private System.Security.Cryptography.X509Certificates.X509Certificate2 ClientCert(string name) =>
        Identity.LoadOrCreate(Path.Combine(_dir.Root, name + ".bin"), name, machineScope: false);

    [Fact]
    public async Task PairThenPing()
    {
        var code = _host.StartPairing();
        var cert = ClientCert("laptop");
        var computer = await RemoteChannel.PairAsync("127.0.0.1", _port, code, "Server", cert);

        Assert.Equal(Identity.Thumbprint(_host.Certificate), computer.ServerThumbprint);
        Assert.Equal("Server", computer.Name);
        Assert.Equal(_port, computer.Port);
        Assert.Single(_host.Snapshot().Clients);
        Assert.Null(_host.GetInfo().PairingCode); // one code, one computer

        var channel = new RemoteChannel(computer, cert);
        var response = await channel.SendAsync(new ControlRequest { Command = "ping" });
        Assert.True(response.Ok);
        Assert.Equal(RemoteListener.Version, response.Version);
        Assert.Equal(Environment.MachineName, response.MachineName);
        Assert.NotNull(_host.Snapshot().Clients.Single().LastSeenUtc);

        // Access cannot be changed from another computer, and other commands do nothing.
        var refused = await channel.SendAsync(new ControlRequest { Command = "remote-set", RemoteEnabled = false });
        Assert.False(refused.Ok);
        Assert.True(_host.Snapshot().Enabled);
        Assert.False((await channel.SendAsync(new ControlRequest { Command = "remote-pair-start" })).Ok);
        Assert.Null(_host.GetInfo().PairingCode);
        Assert.False((await channel.SendAsync(new ControlRequest { Command = "get-settings" })).Ok);

        // Removed on this computer → no more access.
        _host.RemoveClient(Identity.Thumbprint(cert));
        var afterRemove = await channel.SendAsync(new ControlRequest { Command = "ping" });
        Assert.False(afterRemove.Ok);
    }

    [Fact]
    public async Task WrongCodeIsRefusedAndClosesPairingAfterFiveTries()
    {
        var code = _host.StartPairing();
        var cert = ClientCert("intruder");
        var digits = Pairing.Normalize(code);
        var wrong = digits[..5] + (digits[5] == '9' ? '0' : (char)(digits[5] + 1));
        for (var i = 0; i < Pairing.MaxWrongAttempts; i++)
            await Assert.ThrowsAsync<InvalidOperationException>(() => RemoteChannel.PairAsync("127.0.0.1", _port, wrong, "", cert));
        // Even the right code no longer works: pairing was closed.
        await Assert.ThrowsAsync<InvalidOperationException>(() => RemoteChannel.PairAsync("127.0.0.1", _port, code, "", cert));
        Assert.Empty(_host.Snapshot().Clients);
    }

    [Fact]
    public async Task UnpairedComputerGetsNothing()
    {
        var stranger = new RemoteChannel(new KnownComputer
        {
            Host = "127.0.0.1", Port = _port, ServerThumbprint = Identity.Thumbprint(_host.Certificate),
        }, ClientCert("stranger"));
        var response = await stranger.SendAsync(new ControlRequest { Command = "ping" });
        Assert.False(response.Ok);
        Assert.Contains("not paired", response.Message);
    }

    [Fact]
    public async Task OtherServerCertificateIsRefused()
    {
        var code = _host.StartPairing();
        var cert = ClientCert("laptop2");
        var computer = await RemoteChannel.PairAsync("127.0.0.1", _port, code, "", cert);
        computer.ServerThumbprint = new string('A', 64); // e.g. someone else answers on that address
        await Assert.ThrowsAsync<IOException>(() => new RemoteChannel(computer, cert).SendAsync(new ControlRequest()));
    }

    [Fact]
    public void SwitchedOffStopsListening()
    {
        _host.Set(false, _port);
        WaitUntil(() => !_host.Listening);
        Assert.Throws<SocketException>(() => new TcpClient().Connect(IPAddress.Loopback, _port));
    }

    private static void WaitUntil(Func<bool> condition)
    {
        for (var i = 0; i < 100 && !condition(); i++) Thread.Sleep(50);
        Assert.True(condition());
    }
}

public class SettingsTests
{
    [Fact]
    public void LanguageIsThatOfWindowsByDefaultAndKept()
    {
        using var dir = new Sandbox();
        Assert.Equal(Languages.For(System.Globalization.CultureInfo.CurrentUICulture), AppSettings.Load().Language);
        new AppSettings { Language = "bg" }.Save();
        Assert.Equal("bg", AppSettings.Load().Language);
    }

    [Fact]
    public void ADamagedSettingsFileGivesTheDefaults()
    {
        using var dir = new Sandbox();
        Directory.CreateDirectory(AppPaths.DataDirectory);
        File.WriteAllText(AppPaths.SettingsFile, "{ not json");
        Assert.Equal(Languages.For(System.Globalization.CultureInfo.CurrentUICulture), AppSettings.Load().Language);
    }

    [Fact]
    public async Task ALineIsReadWithoutTakingWhatComesAfterIt()
    {
        // After the "desktop" request the same connection carries frames: nothing may be swallowed.
        var ms = new MemoryStream();
        await LineIO.WriteJsonAsync(ms, new ControlRequest { Command = "desktop" }, CancellationToken.None);
        DesktopProtocol.Write(ms, DesktopFrame.Hello, DesktopProtocol.Hello(640, 480));
        ms.Position = 0;
        var request = await LineIO.ReadJsonAsync<ControlRequest>(ms, LineIO.MaxRequestBytes, CancellationToken.None);
        Assert.Equal("desktop", request!.Command);
        var frame = DesktopProtocol.Read(ms)!.Value;
        Assert.Equal((640, 480), DesktopProtocol.ReadHello(frame.Payload));
    }
}
