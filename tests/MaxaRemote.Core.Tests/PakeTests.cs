using MaxaRemote.Core.Remote;

namespace MaxaRemote.Core.Tests;

/// <summary>J-PAKE through the JSON form of its messages, many times (some numbers are negative).</summary>
public class PakeTests
{
    private static bool Run(string codeClient, string codeServer)
    {
        var c = Pairing.NewParticipant("client", "AA", codeClient);
        var s = Pairing.NewParticipant("server", "BB", codeServer);
        var c1 = PakeRound1.From(c.CreateRound1PayloadToSend());
        var s1 = PakeRound1.From(s.CreateRound1PayloadToSend());
        s.ValidateRound1PayloadReceived(c1.ToPayload());
        c.ValidateRound1PayloadReceived(s1.ToPayload());
        var s2 = PakeRound2.From(s.CreateRound2PayloadToSend());
        var c2 = PakeRound2.From(c.CreateRound2PayloadToSend());
        c.ValidateRound2PayloadReceived(s2.ToPayload());
        s.ValidateRound2PayloadReceived(c2.ToPayload());
        var kc = c.CalculateKeyingMaterial();
        var ks = s.CalculateKeyingMaterial();
        try { s.ValidateRound3PayloadReceived(PakeRound3.From(c.CreateRound3PayloadToSend(kc)).ToPayload(), ks); return true; }
        catch (Org.BouncyCastle.Crypto.CryptoException) { return false; }
    }

    [Fact]
    public void SameCodeAlwaysAgrees()
    {
        for (var i = 0; i < 25; i++)
        {
            var code = Pairing.NewCode();
            Assert.True(Run(code, code.Replace(" ", "")));
        }
    }

    [Fact]
    public void DifferentCodesNeverAgree()
    {
        Assert.False(Run("123 456", "123 457"));
        Assert.False(Run("000 000", "999 999"));
    }

    [Fact]
    public void DamagedNumbersAreRefused()
    {
        var bad = new PakeRound3 { Id = "x", Mac = "12<script>" };
        Assert.Throws<Org.BouncyCastle.Crypto.CryptoException>(() => bad.ToPayload());
    }
}

public class UpdaterTests
{
    private static System.Text.Json.JsonDocument Doc(string version, string url) => System.Text.Json.JsonDocument.Parse(
        "{\"apps\":{\"MaxaRemote\":{\"version\":\"" + version + "\",\"url\":\"" + url + "\",\"sha256\":\"AB\",\"size\":1}}}");

    [Fact]
    public void OnlyANewerVersionOverHttpsIsTaken()
    {
        Assert.NotNull(MaxaRemote.Core.Update.Updater.Parse(Doc("0.3.1", "https://github.com/x.exe"), "0.3.0"));
        Assert.Null(MaxaRemote.Core.Update.Updater.Parse(Doc("0.3.0", "https://github.com/x.exe"), "0.3.0"));
        Assert.Null(MaxaRemote.Core.Update.Updater.Parse(Doc("0.4.0", "http://github.com/x.exe"), "0.3.0"));
        Assert.Null(MaxaRemote.Core.Update.Updater.Parse(System.Text.Json.JsonDocument.Parse("{\"apps\":{}}"), "0.3.0"));
    }

    [Fact]
    public void AnUnsignedFileIsNotTakenForMaxaSoft()
    {
        var f = Path.GetTempFileName();
        try { File.WriteAllText(f, "not a program"); Assert.False(MaxaRemote.Core.Update.Updater.SignedByMaxaSoft(f)); }
        finally { File.Delete(f); }
    }
}

public class ConnectionLogTests
{
    [Fact]
    public void SessionsShowOnceWithTheirEndAndNewestFirst()
    {
        // Its own file, without Sandbox (which changes the data folder of the other tests running at the same time).
        var file = Path.Combine(Path.GetTempPath(), "maxaremote-log-" + Guid.NewGuid().ToString("N") + ".log");
        var log = new MaxaRemote.Core.Remote.ConnectionLog(file);
        var first = new MaxaRemote.Core.Remote.ConnectionLogEntry { StartUtc = DateTime.UtcNow.AddMinutes(-10), Kind = "desktop", Computer = "A", Address = "10.0.0.2" };
        log.Add(first);
        log.SessionEnded(first);
        log.Add(new MaxaRemote.Core.Remote.ConnectionLogEntry { StartUtc = DateTime.UtcNow, Kind = "wrong-code", Computer = "B", Address = "10.0.0.3" });
        var read = log.Read();
        Assert.Equal(2, read.Count);
        Assert.Equal("wrong-code", read[0].Kind);
        Assert.NotNull(read[1].EndUtc);
        File.Delete(file);
    }
}

public class FileTransferTests
{
    [Theory]
    [InlineData("report.pdf", "report.pdf")]
    [InlineData("..\\..\\Windows\\evil.dll", "evil.dll")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("a:b*c?.txt", "a_b_c_.txt")]
    [InlineData("   ", "file")]
    public void OnlyTheNameIsKept(string sent, string kept) => Assert.Equal(kept, FileReceiver.SafeName(sent));

    [Fact]
    public async Task AFileComesWholeAndAnExistingNameIsNotOverwritten()
    {
        var root = Directory.CreateTempSubdirectory("maxaremote-files-").FullName;
        try
        {
            var source = Path.Combine(root, "src");
            var target = Path.Combine(root, "dst");
            Directory.CreateDirectory(source);
            Directory.CreateDirectory(target);
            var file = Path.Combine(source, "data.bin");
            var bytes = new byte[DesktopProtocol.FileChunkBytes * 3 + 17];
            new Random(5).NextBytes(bytes);
            File.WriteAllBytes(file, bytes);
            File.WriteAllText(Path.Combine(target, "data.bin"), "already here");

            // The frames go through a stream, as over the connection.
            var wire = new MemoryStream();
            await FileSender.SendAsync(file, (kind, payload) => DesktopProtocol.WriteAsync(wire, kind, payload, default), null, default);
            wire.Position = 0;
            using var receiver = new FileReceiver(() => target);
            FileResultInfo? result = null;
            while (DesktopProtocol.Read(wire) is { } frame)
            {
                switch (frame.Kind)
                {
                    case DesktopFrame.FileStart: Assert.Null(receiver.Start(DesktopProtocol.ReadJson<FileStartInfo>(frame.Payload))); break;
                    case DesktopFrame.FileData: var (id, data) = DesktopProtocol.ReadFileData(frame.Payload); receiver.Data(id, data.Span); break;
                    case DesktopFrame.FileEnd: result = receiver.End(DesktopProtocol.ReadFileId(frame.Payload)); break;
                }
            }
            Assert.True(result!.Ok);
            Assert.Equal(Path.Combine(target, "data (2).bin"), result.Text);
            Assert.Equal(bytes, File.ReadAllBytes(result.Text));
            Assert.Equal("already here", File.ReadAllText(Path.Combine(target, "data.bin")));
            Assert.Empty(Directory.GetFiles(target, "*.maxaremote-part"));
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void AHalfReceivedFileIsDeleted()
    {
        var target = Directory.CreateTempSubdirectory("maxaremote-files-").FullName;
        try
        {
            var receiver = new FileReceiver(() => target);
            Assert.Null(receiver.Start(new FileStartInfo { Id = 7, Name = "big.iso", Size = 1000 }));
            receiver.Data(7, new byte[10]);
            receiver.Dispose(); // the session ended in the middle
            Assert.Empty(Directory.GetFiles(target));
        }
        finally { Directory.Delete(target, true); }
    }
}

public class WakeOnLanTests
{
    [Fact]
    public void MagicPacketIsSixFfAndTheMacSixteenTimes()
    {
        var p = WakeOnLan.MagicPacket("00-1A-2B-3C-4D-5E");
        Assert.Equal(102, p.Length);
        Assert.All(p[..6], b => Assert.Equal(0xFF, b));
        Assert.Equal(new byte[] { 0x00, 0x1A, 0x2B, 0x3C, 0x4D, 0x5E }, p[96..]);
        Assert.Equal(p, WakeOnLan.MagicPacket("001A2B3C4D5E"));
        Assert.Throws<ArgumentException>(() => WakeOnLan.MagicPacket("12:34"));
    }
}
