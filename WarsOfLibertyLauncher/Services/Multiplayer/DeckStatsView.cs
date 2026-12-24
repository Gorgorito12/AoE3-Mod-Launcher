using System;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// What <c>/stats/decks</c> allows to be said, for the two places that read it: the typical deck of a
/// civilization (<see cref="TypicalDeckView"/>) and the player's own beside it (<see cref="OwnDeckView"/>).
///
/// <para><b>The denominator.</b> The response carries <c>Contributors</c>, the players who shared a
/// deck for the MOD: dividing a Mexican card by that counts everybody who never played Mexico. There is
/// no count per civilization on the wire, but every deck of every civilization holds the generic resource
/// shipments, so the LARGEST <c>Players</c> value inside a civilization is the number of its decks.</para>
/// </summary>
public static class DeckStatsView
{
    /// <summary>
    /// How many shared decks a civilization needs before a percentage is published for it.
    ///
    /// <para>Deliberately the same number as <see cref="CivStatsView.MinDecidedForPercent"/>.
    /// Two tables on the same page with two different thresholds is a page that contradicts
    /// itself; if one of them moves, both should.</para>
    /// </summary>
    public const int MinDecksForPercent = CivStatsView.MinDecidedForPercent;

    /// <summary>
    /// A card in this many decks or fewer is left out. One or two decks out of a handful says nothing
    /// about what the community prefers.
    /// </summary>
    public const int TailMaxPlayers = 2;

    /// <summary>
    /// The share of decks that carry a card, in whole percent.
    ///
    /// <para>Rounded away from zero so a card in one deck out of two hundred reads as 1 %, not
    /// as 0 %: a card that IS in somebody's deck must never be reported as being in nobody's.</para>
    /// </summary>
    public static int Percent(int players, int decks)
    {
        if (decks <= 0 || players <= 0) return 0;
        return (int)Math.Max(1, Math.Round(players * 100.0 / decks, MidpointRounding.AwayFromZero));
    }
}
