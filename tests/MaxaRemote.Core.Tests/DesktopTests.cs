using System.Net;
using System.Net.Sockets;
using MaxaRemote.Core.Remote;
using MaxaRemote.Core.Running;

namespace MaxaRemote.Core.Tests;

/// <summary>Remote desktop: the messages, the changed parts of the screen, the session over TLS.</summary>
public class DesktopProtocolTests
{
    [Fact]
    public void EveryMessageComesBackTheSame()
    {
        using var ms = new MemoryStream();
        var tiles = new List<DesktopTile> { new(0, 0, 128, 128, new byte[] { 1, 2, 3 }), new(1792, 1024, 128, 56, new byte[500]) };
        DesktopProtocol.Write(ms, DesktopFrame.Hello, DesktopProtocol.Hello(1920, 1080));
        DesktopProtocol.Write(ms, DesktopFrame.Tiles, DesktopProtocol.Tiles(7, tiles));
        DesktopProtocol.Write(ms, DesktopFrame.Mouse, DesktopProtocol.Mouse(new MouseEvent(MouseAction.Wheel, 100, 200, MouseButton.Middle, -120)));
        DesktopProtocol.Write(ms, DesktopFrame.Key, DesktopProtocol.Key(new KeyEvent(0x25, 0x4B, true, true)));
        DesktopProtocol.Write(ms, DesktopFrame.Error, DesktopProtocol.Error("Няма сесия"));
        ms.Position = 0;

        var hello = DesktopProtocol.Read(ms)!.Value;
        Assert.Equal(DesktopFrame.Hello, hello.Kind);
        Assert.Equal((1920, 1080), DesktopProtocol.ReadHello(hello.Payload));

        var (frame, back) = DesktopProtocol.ReadTiles(DesktopProtocol.Read(ms)!.Value.Payload);
        Assert.Equal(7u, frame);
        Assert.Equal(2, back.Count);
        Assert.Equal((1792, 1024, 128, 56), (back[1].X, back[1].Y, back[1].Width, back[1].Height));
        Assert.Equal(new byte[] { 1, 2, 3 }, back[0].Jpeg);

        Assert.Equal(new MouseEvent(MouseAction.Wheel, 100, 200, MouseButton.Middle, -120), DesktopProtocol.ReadMouse(DesktopProtocol.Read(ms)!.Value.Payload));
        Assert.Equal(new KeyEvent(0x25, 0x4B, true, true), DesktopProtocol.ReadKey(DesktopProtocol.Read(ms)!.Value.Payload));
        Assert.Equal("Няма сесия", DesktopProtocol.ReadError(DesktopProtocol.Read(ms)!.Value.Payload));
        Assert.Null(DesktopProtocol.Read(ms)); // end of the connection between messages
    }

    [Theory]
    [InlineData('a')]
    [InlineData('Я')]
    [InlineData('€')]
    [InlineData('漢')]
    [InlineData('\uD83D')] // half of a character outside the basic plane (emoji): each half goes by itself
    public void ACharacterFromAnOnScreenKeyboardComesBackTheSame(char c)
    {
        var back = DesktopProtocol.ReadKey(DesktopProtocol.Key(KeyEvent.Character(c, up: true)));
        Assert.True(back.IsCharacter);
        Assert.Equal(c, (char)back.ScanCode);
        Assert.True(back.Up);
        Assert.False(new KeyEvent('A', 0x1E, false, false).IsCharacter);
    }

    [Fact]
    public void AMessageCutInTheMiddleIsAnError()
    {
        using var ms = new MemoryStream();
        DesktopProtocol.Write(ms, DesktopFrame.Hello, DesktopProtocol.Hello(10, 10));
        var cut = new MemoryStream(ms.ToArray()[..6]);
        Assert.Throws<IOException>(() => DesktopProtocol.Read(cut));
    }

    [Fact]
    public void ATooLongMessageIsRefused()
    {
        var bad = new MemoryStream(new byte[] { 2, 0xFF, 0xFF, 0xFF, 0x7F });
        Assert.Throws<InvalidDataException>(() => DesktopProtocol.Read(bad));
    }
}

public class TileDiffTests
{
    private static byte[] Screen(int w, int h) => new byte[w * h * 4];

    [Fact]
    public void FirstPictureIsTheWholeScreenInRows()
    {
        var rects = TileDiff.Changed(ReadOnlySpan<byte>.Empty, Screen(300, 200), 300, 200);
        Assert.Equal(new[] { new TileRect(0, 0, 300, 128), new TileRect(0, 128, 300, 72) }, rects);
    }

    [Fact]
    public void NothingChangedNothingSent()
    {
        var a = Screen(300, 200);
        Assert.Empty(TileDiff.Changed(a, (byte[])a.Clone(), 300, 200));
    }

    [Fact]
    public void OnePixelGivesItsSquareAndNeighboursAreJoined()
    {
        var a = Screen(512, 256);
        var b = (byte[])a.Clone();
        b[(130 * 512 + 300) * 4] = 1;             // square (256,128)
        Assert.Equal(new[] { new TileRect(256, 128, 128, 128) }, TileDiff.Changed(a, b, 512, 256));

        b[(10 * 512 + 0) * 4] = 1;                // square (0,0)
        b[(10 * 512 + 200) * 4] = 1;              // square (128,0), next to it
        b[(10 * 512 + 511) * 4 + 3] = 1;          // square (384,0), not next to them
        Assert.Equal(new[]
        {
            new TileRect(0, 0, 256, 128),
            new TileRect(384, 0, 128, 128),
            new TileRect(256, 128, 128, 128),
        }, TileDiff.Changed(a, b, 512, 256));
    }

    [Fact]
    public void ScreenSizeNotAMultipleOfTheSquare()
    {
        var a = Screen(130, 130);
        var b = (byte[])a.Clone();
        b[(129 * 130 + 129) * 4] = 9;             // the last pixel
        Assert.Equal(new[] { new TileRect(128, 128, 2, 2) }, TileDiff.Changed(a, b, 130, 130));
    }
}

/// <summary>A remote desktop session over the real TLS listener, with a pretend screen helper.</summary>
public sealed class DesktopSessionTests : IDisposable
{
    private readonly Sandbox _dir = new();
    private readonly CancellationTokenSource _stop = new();
    private readonly List<MouseEvent> _mouse = new();
    private readonly List<uint> _acks = new();

    private RemoteHost NewHost(out int port, RemoteListener.DesktopHandler? desktop)
    {
        port = FreePort();
        var host = new RemoteHost(Path.Combine(_dir.Root, $"remote{port}.json"), Path.Combine(_dir.Root, $"server{port}.bin"), machineScope: false);
        host.Set(true, port);
        var listener = new RemoteListener(host, desktop);
        _ = listener.RunAsync(_stop.Token);
        var until = DateTime.UtcNow.AddSeconds(10);
        while (!host.Listening && DateTime.UtcNow < until) Thread.Sleep(20);
        return host;
    }

    /// <summary>What the service and the screen helper do together, in short.</summary>
    private async Task PretendScreen(Stream connection, string client, CancellationToken ct)
    {
        await DesktopProtocol.WriteAsync(connection, DesktopFrame.Hello, DesktopProtocol.Hello(800, 600), ct);
        await DesktopProtocol.WriteAsync(connection, DesktopFrame.Tiles,
            DesktopProtocol.Tiles(1, new[] { new DesktopTile(0, 0, 800, 128, new byte[] { 0xFF, 0xD8 }) }), ct);
        while (await DesktopProtocol.ReadAsync(connection, ct) is { } msg)
        {
            if (msg.Kind == DesktopFrame.Ack) lock (_acks) _acks.Add(DesktopProtocol.ReadAck(msg.Payload));
            if (msg.Kind == DesktopFrame.Mouse) lock (_mouse) _mouse.Add(DesktopProtocol.ReadMouse(msg.Payload));
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _dir.Dispose();
    }

    private async Task<(KnownComputer Computer, System.Security.Cryptography.X509Certificates.X509Certificate2 Cert)> Pair(RemoteHost host, int port, string name)
    {
        var cert = Identity.LoadOrCreate(Path.Combine(_dir.Root, name + port + ".bin"), name, machineScope: false);
        var computer = await RemoteChannel.PairAsync("127.0.0.1", port, host.StartPairing(), "Server", cert);
        return (computer, cert);
    }

    [Fact]
    public async Task PairedComputerSeesTheScreenAndMovesTheMouse()
    {
        var host = NewHost(out var port, PretendScreen);
        var (computer, cert) = await Pair(host, port, "laptop");

        await using var client = await DesktopClient.ConnectAsync(computer, cert);
        Assert.Equal((800, 600), (client.Width, client.Height));

        var tiles = await client.ReadAsync(CancellationToken.None);
        Assert.Equal(DesktopFrame.Tiles, tiles!.Value.Kind);
        var (frame, list) = DesktopProtocol.ReadTiles(tiles.Value.Payload);
        Assert.Single(list);
        await client.SendAckAsync(frame);
        await client.SendMouseAsync(new MouseEvent(MouseAction.Down, 400, 300, MouseButton.Right));

        var until = DateTime.UtcNow.AddSeconds(5);
        while (DateTime.UtcNow < until && (_mouse.Count == 0 || _acks.Count == 0)) await Task.Delay(20);
        Assert.Equal(new[] { 1u }, _acks);
        Assert.Equal(new MouseEvent(MouseAction.Down, 400, 300, MouseButton.Right), _mouse.Single());
    }

    [Fact]
    public async Task UnpairedComputerGetsNoScreen()
    {
        var host = NewHost(out var port, PretendScreen);
        var stranger = new KnownComputer { Host = "127.0.0.1", Port = port, ServerThumbprint = Identity.Thumbprint(host.Certificate) };
        var cert = Identity.LoadOrCreate(Path.Combine(_dir.Root, "stranger.bin"), "stranger", machineScope: false);
        var ex = await Assert.ThrowsAsync<DesktopRefusedException>(() => DesktopClient.ConnectAsync(stranger, cert));
        Assert.Contains("not paired", ex.Message);
        Assert.Empty(_mouse);
    }

    [Fact]
    public async Task ARefusalBeforeTheSessionIsShownInsteadOfHanging()
    {
        // No remote desktop on the other side: it answers with one line of JSON instead of frames.
        var host = NewHost(out var port, desktop: null);
        var (computer, cert) = await Pair(host, port, "laptop-nodesk");
        var ex = await Assert.ThrowsAsync<DesktopRefusedException>(() => DesktopClient.ConnectAsync(computer, cert));
        Assert.Contains("no remote desktop", ex.Message);
    }

    [Fact]
    public async Task RefusalOfTheOtherComputerIsShown()
    {
        var host = NewHost(out var port, (c, _, ct) =>
            DesktopProtocol.WriteAsync(c, DesktopFrame.Error, DesktopProtocol.Error("No session is on the screen of this computer."), ct));
        var (computer, cert) = await Pair(host, port, "laptop-refused");
        var ex = await Assert.ThrowsAsync<DesktopRefusedException>(() => DesktopClient.ConnectAsync(computer, cert));
        Assert.False(ex.TooOld);
        Assert.Equal("No session is on the screen of this computer.", ex.Message);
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
