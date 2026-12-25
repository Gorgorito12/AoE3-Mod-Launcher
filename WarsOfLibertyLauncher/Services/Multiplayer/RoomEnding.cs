using System;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Who won a match the player asked to be told about, in words for the notice (design 151i). Pure.
/// </summary>
internal static class RoomEnding
{
    /// <param name="Who">"Ganó Almirante": the news itself, drawn bold.</param>
    /// <param name="After">" en 24 min.", or a full stop when nobody measured it.</param>
    internal readonly record struct Words(string Who, string After);

    /// <summary>The longest a name gets, alone and beside another: the whole notice is two lines.</summary>
    internal const int NameMax = 16, PairMax = 12;

    /// <summary>Null when nobody won: a match with no result stored, or one nobody could decide.</summary>
    internal static Words? Said(LobbyLiveResult? result)
    {
        var won = (result?.Players ?? new()).Where(p => p.Result > .5).Select(p => (p.DisplayName ?? "").Trim()).Where(n => n.Length > 0).ToList();
        if (won.Count == 0) return null;
        var who = won.Count switch
        {
            1 => Strings.Format("ToastWonOne", Short(won[0], NameMax)),
            2 => Strings.Format("ToastWonTwo", Short(won[0], PairMax), Short(won[1], PairMax)),
            _ => Strings.Format("ToastWonTeam", Short(won[0], NameMax)),
        };
        var after = result!.DurationSeconds is > 0 and var s ? Strings.Format("ToastWonIn", Math.Max(1, (int)Math.Round(s / 60.0))) : ".";
        return new Words(who, after);
    }

    private static string Short(string name, int max)
    {
        if (name.Length <= max) return name;
        // Never half of a character that takes two (an emoji in a name).
        var kept = char.IsHighSurrogate(name[max - 2]) ? max - 2 : max - 1;
        return name[..kept].TrimEnd() + "…";
    }
}
