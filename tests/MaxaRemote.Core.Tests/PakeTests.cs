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
