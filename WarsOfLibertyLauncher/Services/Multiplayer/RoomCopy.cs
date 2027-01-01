using WarsOfLibertyLauncher.Localization;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>What was read in the folder of one copy of the mod.</summary>
/// <param name="Observer">It carries the observer maps; null for a mod that has none to carry.</param>
/// <param name="Entry">Whether ITS game can go into the LAN room by itself: the DLL goes in each folder.</param>
/// <param name="SameVersion">Its fingerprint is the room's.</param>
public sealed record RoomCopyCheck(bool? Observer, RoomLanAvailability Entry, bool SameVersion);

/// <summary>One copy of the room's mod, as the list under the room's version shows it (design 172).</summary>
/// <param name="Check">Null while its folder is being read.</param>
public sealed record RoomCopy(string InstallId, string Name, string Version, string Folder, bool Active, RoomCopyCheck? Check = null)
{
    /// <summary>Whether it can be picked. The server compares the version only on the way in, so nobody else
    /// would notice a player who went on to another one: it is checked here, before switching.</summary>
    internal bool CanPick => !Active && Check is { SameVersion: true };

    internal bool OtherVersion => Check is { SameVersion: false };

    internal string Says()
    {
        if (Check == null) return Strings.Get("RoomCopyReading");
        if (OtherVersion) return Strings.Get("RoomCopyOther");
        var entry = Strings.Get(Check.Entry switch
        {
            RoomLanAvailability.Available => "RoomCopyEntryReady",
            RoomLanAvailability.NotSetUp => "RoomCopyEntryNotYet",
            _ => "RoomCopyEntryNone",
        });
        return Check.Observer is { } observer
            ? Strings.Get(observer ? "RoomCopyWith" : "RoomCopyWithout") + " \u00B7 " + entry
            : char.ToUpper(entry[0], Strings.Culture) + entry[1..];
    }
}
