namespace MaxaRemote.Core.Remote;

/// <summary>
/// Which versions of MaxaRemote work together: the same first two numbers (0.3.0 and 0.3.4 do, 0.2.1 and 0.3.0
/// do not). Different versions are refused with a plain message (decision of 12.12.2026) – both computers
/// update themselves within about 15 minutes.
/// </summary>
public static class Versions
{
    public static bool Compatible(string? other, string mine) =>
        System.Version.TryParse(other, out var a) && System.Version.TryParse(mine, out var b) && a.Major == b.Major && a.Minor == b.Minor;

    /// <summary>The newer of the two (null when one cannot be read).</summary>
    public static bool IsNewer(string candidate, string current) =>
        System.Version.TryParse(candidate, out var a) && System.Version.TryParse(current, out var b) && a > b;

    public static string MismatchMessage(string? theirs, string mine) =>
        $"The two computers have different versions of MaxaRemote (this one {mine}, the other {(string.IsNullOrEmpty(theirs) ? "an older one" : theirs)}). " +
        "They do not work together. MaxaRemote updates itself within about 15 minutes; or install the new version from maxasoft.app.";

    public static string TooOldMessage(string? theirs, string mine) =>
        $"This computer has MaxaRemote {mine} with a new way of pairing (6-digit code). Update MaxaRemote on your computer " +
        "(it updates itself within about 15 minutes, or install the new version from maxasoft.app) and pair again.";
}
