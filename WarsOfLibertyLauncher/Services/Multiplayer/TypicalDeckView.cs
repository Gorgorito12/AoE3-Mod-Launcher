using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>A card many decks of one civilization carry.</summary>
/// <param name="Players">In how many of the decks it is.</param>
/// <param name="Count">How many units it ships, when the mod says so.</param>
/// <param name="Age">The age it can be sent from, 1 to 5, when the mod says so.</param>
internal sealed record TypicalCard(string Card, string Label, int Players, int Percent, int? Count, int? Age);

/// <summary>The decks one civilization shares.</summary>
internal sealed record CivDecks(string Civ, string Label, int Decks, IReadOnlyList<TypicalCard> Cards);

/// <summary>How a typical deck compares with the player's own.</summary>
internal sealed record DeckComparison(IReadOnlySet<string> Carried, IReadOnlyList<TypicalCard> Missing);

/// <summary>
/// What people bring with each civilization (Statistics, design 144). "Bring", never "play": a
/// deck holds 25 cards, a match may use five, and no recording carries the card that was sent.
/// </summary>
internal static class TypicalDeckView
{
    /// <summary>A deck's size in the game: the typical one never claims more.</summary>
    internal const int DeckSize = 25;

    /// <summary>
    /// The decks of every civilization, those with most decks first. Its cards are those in more
    /// than <see cref="DeckStatsView.TailMaxPlayers"/> decks, the most repeated first; all of them while
    /// there are no more decks than that.
    /// </summary>
    /// <remarks>The server keys the cards by the mod's internal name for the civilization, and two
    /// of those can be the same one on screen: they are kept apart by card, and the civilization's
    /// decks are the larger of the two (<see cref="DeckStatsView"/> says why).</remarks>
    internal static IReadOnlyList<CivDecks> Of(IReadOnlyList<DeckCardEntry>? rows, DeckCardNames.Vocabulary? names)
    {
        var words = names ?? DeckCardNames.Vocabulary.None;
        return (rows ?? Array.Empty<DeckCardEntry>())
            .Where(r => r != null && !string.IsNullOrWhiteSpace(r.Card) && !string.IsNullOrWhiteSpace(r.Civ))
            .GroupBy(r => words.CivOf(r.Civ), StringComparer.OrdinalIgnoreCase)
            .Select(g =>
            {
                string civ = g.First().Civ;
                int decks = g.Max(r => r.Players);
                var cards = g
                    .GroupBy(r => r.Card, StringComparer.OrdinalIgnoreCase)
                    .Select(c => (Card: c.Key, Players: c.Max(r => r.Players)))
                    // With so few decks there is no tail to leave out: they are all there is.
                    .Where(c => decks <= DeckStatsView.TailMaxPlayers || c.Players > DeckStatsView.TailMaxPlayers)
                    .Select(c =>
                    {
                        var ships = words.ShipmentOf(civ, c.Card);
                        return new TypicalCard(c.Card, words.NameOf(c.Card), c.Players,
                            DeckStatsView.Percent(c.Players, decks), ships.Count is > 0 ? ships.Count : null, ships.Age);
                    })
                    .OrderByDescending(c => c.Players)
                    .ThenBy(c => c.Label, StringComparer.CurrentCultureIgnoreCase)
                    .Take(DeckSize)
                    .ToList();
                return new CivDecks(civ, g.Key, decks, cards);
            })
            .OrderByDescending(g => g.Decks)
            .ThenBy(g => g.Label, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    /// <summary>Whether so many decks say what people usually bring.</summary>
    internal static bool IsKnown(CivDecks? decks)
        => decks != null && decks.Decks >= DeckStatsView.MinDecksForPercent && decks.Cards.Count > 0;

    /// <summary>
    /// The cards by the age they can be sent from. Those whose age the mod does not say go last
    /// under no age; when it says none, because the mod is not installed here, that is the one row.
    /// </summary>
    internal static IReadOnlyList<(int? Age, IReadOnlyList<TypicalCard> Cards)> ByAge(IReadOnlyList<TypicalCard> cards)
        => cards.GroupBy(c => c.Age is >= 1 and <= 5 ? c.Age : null)
            .OrderBy(g => g.Key ?? int.MaxValue)
            .Select(g => (g.Key, (IReadOnlyList<TypicalCard>)g.ToList()))
            .ToList();

    /// <summary>The cards the player carries among the typical ones, and the ones he does not,
    /// most repeated first. <paramref name="own"/> is every card of every deck he has of it.</summary>
    internal static DeckComparison Compare(IReadOnlyList<TypicalCard> cards, IEnumerable<string> own)
    {
        var mine = new HashSet<string>(own.Where(c => !string.IsNullOrWhiteSpace(c)), StringComparer.OrdinalIgnoreCase);
        return new DeckComparison(
            cards.Where(c => mine.Contains(c.Card)).Select(c => c.Card).ToHashSet(StringComparer.OrdinalIgnoreCase),
            cards.Where(c => !mine.Contains(c.Card)).ToList());
    }
}
