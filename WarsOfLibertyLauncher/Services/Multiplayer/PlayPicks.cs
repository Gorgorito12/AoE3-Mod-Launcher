using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// "Play with your friends" (design 168): whom the player can mark, what room that makes and what the
/// card says of it. Pure.
/// </summary>
internal static class PlayPicks
{
    /// <summary>Five and the player fill a 3v3, the largest room with a format.</summary>
    internal const int Most = 5;

    /// <summary>The friends who are connected, the ones free to come first: in no room, in another one,
    /// playing. By name within each.</summary>
    internal static List<(SocialPerson Person, PlayerPresence At)> Listed(IEnumerable<SocialPerson> friends, Func<string, PlayerPresence?> where)
        => FriendsView.ByName(friends).Select(f => (Person: f, At: where(f.UserId))).Where(f => f.At != null)
            .Select(f => (f.Person, f.At!.Value)).OrderBy(f => f.Value.InGame ? 2 : f.Value.InRoom ? 1 : 0).ToList();

    /// <summary>Not somebody who is playing: the invitation would be lost.</summary>
    internal static bool MayMark(PlayerPresence? at) => at is { InGame: false };

    /// <summary>Takes the mark off whoever started to play or left. True when it took any.</summary>
    internal static bool DropWhoCannotCome(HashSet<string> marked, Func<string, PlayerPresence?> where)
        => marked.RemoveWhere(id => !MayMark(where(id))) > 0;

    /// <summary>The smallest room where all of them fit with the player.</summary>
    internal static RoomFormat FormatFor(int marked) => marked switch
    {
        <= 1 => RoomFormat.OneVOne,
        <= 3 => RoomFormat.TwoVTwo,
        _ => RoomFormat.ThreeVThree,
    };

    /// <summary>The seats that nobody marked would take.</summary>
    internal static int Missing(int marked) => FormatFor(marked) switch
    {
        RoomFormat.OneVOne => 2,
        RoomFormat.TwoVTwo => 4,
        _ => 6,
    } - 1 - marked;

    /// <summary>"2v2 room": the part in bold. Empty with nobody marked.</summary>
    internal static string RoomText(int marked) => marked == 0 ? "" : Strings.Format("FrPlayRoom", Strings.Get(RoomFormats.LabelKey(FormatFor(marked))!));

    internal static string SeatsText(int marked) => marked == 0 ? Strings.Get("FrPlayNone") : Missing(marked) switch
    {
        0 => Strings.Get("FrPlayFull"),
        1 => Strings.Get("FrPlayMissingOne"),
        var n => Strings.Format("FrPlayMissing", n),
    };

    internal static string ButtonText(int marked) => marked switch
    {
        0 => Strings.Get("FrPlayButton"),
        1 => Strings.Get("FrPlayOpen"),
        _ => Strings.Format("FrPlayOpenMany", marked),
    };

    /// <summary>Where they are, on their box.</summary>
    internal static string PlaceText(PlayerPresence at) => Strings.Get(at.InGame ? "FrInvitePlaying" : at.InRoom ? "FrInAnotherRoom" : "DmOnline");
}
