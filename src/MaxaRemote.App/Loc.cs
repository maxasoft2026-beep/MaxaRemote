using System.Globalization;
using System.Windows.Data;
using MaxaRemote.Core.Infrastructure;

namespace MaxaRemote.App;

/// <summary>Texts of the window in the chosen language; they are in MaxaRemote.Core\Lang (see <see cref="Languages"/>).</summary>
public sealed class Loc
{
    public static Loc I { get; } = new();

    private Dictionary<string, string> _texts = Languages.Load("en");

    public string Language { get; private set; } = "en";

    public void SetLanguage(string language)
    {
        Language = Languages.Normalize(language);
        _texts = Languages.Load(Language);
    }

    /// <summary>For one text in another language (e.g. "the new language is used from the next start").</summary>
    public Loc With(string language)
    {
        SetLanguage(language);
        return this;
    }

    public string this[string key] => _texts.TryGetValue(key, out var t) ? t : key;

    public static string T(string key) => I[key];
}

/// <summary>Shows a UTC time as local time in a grid.</summary>
public sealed class LocalTimeConverter : IValueConverter
{
    public static readonly LocalTimeConverter I = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is DateTime d ? d.ToLocalTime() : value;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
