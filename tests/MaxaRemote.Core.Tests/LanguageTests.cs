using System.Globalization;
using System.Text.RegularExpressions;
using MaxaRemote.Core.Infrastructure;

namespace MaxaRemote.Core.Tests;

/// <summary>The 21 languages: no text is missing and none lost a place for a name or a number.</summary>
public class LanguageTests
{
    public static IEnumerable<object[]> Codes => Languages.All.Select(c => new object[] { c });

    [Fact]
    public void ThereAre21Languages() => Assert.Equal(21, Languages.All.Distinct().Count());

    [Theory]
    [MemberData(nameof(Codes))]
    public void EveryTextIsTranslatedWithTheSamePlaces(string code)
    {
        var english = Languages.Load("en");
        var texts = Languages.Load(code);
        Assert.Equal(english.Keys.Order(), texts.Keys.Order());
        foreach (var (key, text) in texts)
        {
            Assert.False(string.IsNullOrWhiteSpace(text), key);
            Assert.Equal(Places(english[key]), Places(text));
            Assert.Equal(english[key].Count(c => c == '\n'), text.Count(c => c == '\n'));
            if (code != "en" && english[key].Length > 40) Assert.NotEqual(english[key], text);
        }
        static string Places(string s) => string.Join(" ", Regex.Matches(s, @"\{\d\}").Select(m => m.Value).Order());
    }

    [Theory]
    [InlineData("de-AT", "de")]
    [InlineData("pt-BR", "pt-BR")]
    [InlineData("pt-PT", "pt")]
    [InlineData("zh-CN", "zh-CN")]
    [InlineData("zh-SG", "zh-CN")]
    [InlineData("zh-TW", "en")]
    [InlineData("bg-BG", "bg")]
    [InlineData("fi-FI", "en")]
    public void TheLanguageOfWindowsIsUsed(string windows, string expected) =>
        Assert.Equal(expected, Languages.For(CultureInfo.GetCultureInfo(windows)));
}
