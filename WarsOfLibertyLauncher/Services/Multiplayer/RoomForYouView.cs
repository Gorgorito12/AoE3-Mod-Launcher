using System;
using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>A rating the viewer may see, with its deviation. Null on either means it is not theirs to
/// see (still being placed, or kept private) or not known.</summary>
internal readonly record struct SeenRating(double? Rating, double? Rd)
{
    internal bool Known => Rating.HasValue && Rd.HasValue;
}

/// <summary>What "For you" says of a room.</summary>
internal enum RoomForYouKind
{
    None,
    /// <summary>A 1v1: the viewer's chance of winning.</summary>
    Odds,
    /// <summary>A team room: the average rating of who is in it.</summary>
    Average,
}

/// <param name="Value">The per cent of winning, or the average rating.</param>
internal readonly record struct RoomForYou(RoomForYouKind Kind, int Value);

/// <summary>
/// The "For you" column of the rooms list and the odds bar of an open room (design 150). Pure.
///
/// <para>The chance is the server's own formula (<c>winProbability</c> in its <c>glicko2.ts</c>), so
/// the figure here is the one the room itself shows a moment later. It says nothing when either
/// side's rating is not the viewer's to see: a chance would give the hidden number away.</para>
/// </summary>
internal static class RoomForYouView
{
    /// <summary>The server's constants.</summary>
    private const double Scale = 173.7178;
    private const double DefaultRating = 1500;

    /// <summary>The viewer's chance against a rival, 1 to 99.</summary>
    internal static int? WinChance(SeenRating me, SeenRating rival)
    {
        if (!me.Known || !rival.Known) return null;
        var gap = (me.Rating!.Value - DefaultRating) / Scale - (rival.Rating!.Value - DefaultRating) / Scale;
        var phi = Math.Sqrt(Square(me.Rd!.Value / Scale) + Square(rival.Rd!.Value / Scale));
        var g = 1 / Math.Sqrt(1 + 3 * phi * phi / (Math.PI * Math.PI));
        // Half away from zero, as the server's Math.round does with a positive number.
        return (int)Math.Clamp(Math.Round(100 / (1 + Math.Exp(-g * gap)), MidpointRounding.AwayFromZero), 1, 99);
    }

    private static double Square(double x) => x * x;

    /// <summary>How the chance reads, a <c>Strings</c> key.</summary>
    internal static string WordKey(int chance) => chance switch
    {
        >= 45 and <= 55 => "RmOddsVeryEven",
        >= 40 and <= 60 => "RmOddsEven",
        > 60 => "RmOddsFavourite",
        _ => "RmOddsUnderdog",
    };

    /// <param name="seats">Seats to play in, without the ones to watch from.</param>
    /// <param name="others">Everybody playing in the room, the host first.</param>
    /// <param name="unknown">How many more are in it that the launcher knows nothing of.</param>
    internal static RoomForYou Of(int seats, bool inGame, bool mine, SeenRating me, IReadOnlyList<SeenRating> others, int unknown = 0)
    {
        if (inGame || others.Count == 0) return default;
        if (seats == 2)
            return !mine && WinChance(me, others[0]) is int chance ? new RoomForYou(RoomForYouKind.Odds, chance) : default;
        // An average that left somebody out would be wrong, and one that said so would point at them.
        if (others.Count < 2 || unknown > 0 || others.Any(o => !o.Rating.HasValue)) return default;
        return new RoomForYou(RoomForYouKind.Average, (int)Math.Round(others.Average(o => o.Rating!.Value), MidpointRounding.AwayFromZero));
    }
}
