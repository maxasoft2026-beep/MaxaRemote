using MaxaRemote.Core.Remote;
using MaxaRemote.Core.Running;

namespace MaxaRemote.App;

/// <summary>"Update now" and the check of the other computer's version before a session.</summary>
internal static class Updates
{
    /// <summary>Asks the service on this computer to update at once. The text says what happens.</summary>
    public static async Task<string> NowAsync()
    {
        try
        {
            var r = await new PipeChannel().SendAsync(new ControlRequest { Command = "update-now" }, 180000);
            if (r.Message.StartsWith("installing", StringComparison.Ordinal)) return Loc.T("Updating");
            if (r.Message == "up-to-date") return Ui.F("UpToDate", RemoteListener.Version);
            return Loc.T("UpdateFailed");
        }
        catch (Exception)
        {
            return Loc.T("ServiceDown");
        }
    }

    /// <summary>
    /// Asks the other computer for its version (and its network cards, kept for "Wake up").
    /// Null when the versions work together; otherwise the message to show and whether this computer is the older one.
    /// </summary>
    public static async Task<(string Message, bool UpdateHere)?> CheckOtherAsync(KnownComputer computer, CancellationToken ct)
    {
        var r = await new RemoteChannel(computer, ClientStore.Certificate).SendAsync(new ControlRequest { Command = "ping" }, 15000, ct);
        if (r.Macs is { Count: > 0 } macs) Remember(computer, macs);
        if (!r.Ok || Versions.Compatible(r.Version, RemoteListener.Version)) return null;
        // 0.2 and older say no version to a computer they do not know yet.
        var theirs = string.IsNullOrEmpty(r.Version) ? "0.2" : r.Version;
        return Versions.IsNewer(theirs, RemoteListener.Version)
            ? (Ui.F("VersionNewerThere", computer.Name, theirs, RemoteListener.Version), true)
            : (Ui.F("VersionOlderThere", computer.Name, theirs, RemoteListener.Version), false);
    }

    /// <summary>Keeps the MAC addresses in the list (only when they changed).</summary>
    public static void Remember(KnownComputer computer, List<string> macs)
    {
        try
        {
            var list = ClientStore.Load();
            var c = list.Computers.FirstOrDefault(x => x.Id == computer.Id);
            if (c is null || c.Macs.SequenceEqual(macs)) return;
            c.Macs = macs;
            computer.Macs = macs;
            ClientStore.Save(list);
        }
        catch (Exception) { /* only a convenience */ }
    }
}
