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
