using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The deck a civilization usually brings (Statistics, design 144).</summary>
public class TypicalDeckViewTests
{
    private static DeckCardEntry Card(string civ, string card, int players) =>
        new() { ModId = "wol", Civ = civ, Card = card, Players = players };

    /// <summary>
    /// THE ONE THAT MATTERS. The share is of THAT CIVILIZATION's decks. The only headcount the payload
    /// carries is of players who shared a deck for the mod, and dividing by it counts everybody who never
    /// played this civilization.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheShareIsOfThisCivilizationsOwnDecks()
    {
        var decks = TypicalDeckView.Of(new[]
        {
            Card("Mexicans", "HCWood", 6), Card("Mexicans", "HCHorses", 5),
            Card("British", "HCWood", 20), Card("British", "HCHorses", 5),
        }, null);

        Assert.Equal(new[] { "British", "Mexicans" }, decks.Select(d => d.Label));
        Assert.Equal(25, decks[0].Cards.Single(c => c.Card == "HCHorses").Percent);
        Assert.Equal(83, decks[1].Cards.Single(c => c.Card == "HCHorses").Percent);
    }

    [Fact]
    public void ACardInOneOrTwoDecksIsLeftOut_UnlessThereAreNoMoreDecksThanThat()
    {
        var known = Assert.Single(TypicalDeckView.Of(new[] { Card("A", "HCWood", 9), Card("A", "HCRare", 2), Card("A", "HCThree", 3) }, null));
        Assert.Equal(new[] { "HCWood", "HCThree" }, known.Cards.Select(c => c.Card));

        // Two decks have no rare cards: they are all there is, and a row with none would read as a fault.
        var few = Assert.Single(TypicalDeckView.Of(new[] { Card("B", "HCWood", 2), Card("B", "HCRare", 1) }, null));
        Assert.Equal(2, few.Cards.Count);
        Assert.False(TypicalDeckView.IsKnown(few));
    }

    [Fact]
    public void ADeckHoldsTwentyFiveCardsAndTheMostRepeatedAreTheOnesKept()
    {
        var rows = Enumerable.Range(0, 60).Select(i => Card("A", "HC" + i.ToString("00"), 70 - i));
        var deck = Assert.Single(TypicalDeckView.Of(rows.ToList(), null));
        Assert.Equal(TypicalDeckView.DeckSize, deck.Cards.Count);
        Assert.Equal(70, deck.Decks);
        Assert.Equal(46, deck.Cards.Min(c => c.Players));
    }

    [Fact]
    public void FourDecksSayNothingYetAndFiveDo()
    {
        CivDecks Of(int decks) => Assert.Single(TypicalDeckView.Of(new[] { Card("A", "HCWood", decks) }, null));
        Assert.False(TypicalDeckView.IsKnown(Of(4)));
        Assert.True(TypicalDeckView.IsKnown(Of(5)));
        Assert.False(TypicalDeckView.IsKnown(null));
    }

    [Fact]
    public void BrokenRowsAreSkipped()
    {
        Assert.Empty(TypicalDeckView.Of(null, null));
        Assert.Empty(TypicalDeckView.Of(new[] { Card("A", " ", 3), Card("", "HCWood", 3) }, null));
    }

    private static TypicalCard Typical(string card, int? age, int players = 5) => new(card, card, players, 50, null, age);

    /// <summary>Without the mod's files no card has an age, and the deck is one row (the design's own rule).</summary>
    [Fact]
    public void TheCardsGoByAge_AndWithNoAgeAtAllTheyAreOneRow()
    {
        var ages = TypicalDeckView.ByAge(new[] { Typical("c", 3), Typical("a", 1), Typical("x", null), Typical("b", 1), Typical("odd", 9) });
        Assert.Equal(new int?[] { 1, 3, null }, ages.Select(a => a.Age));
        Assert.Equal(new[] { "a", "b" }, ages[0].Cards.Select(c => c.Card));
        Assert.Equal(new[] { "x", "odd" }, ages[2].Cards.Select(c => c.Card));

        var none = Assert.Single(TypicalDeckView.ByAge(new[] { Typical("a", null), Typical("b", null) }));
        Assert.Null(none.Age);
    }

    [Fact]
    public void ComparingSaysWhatIsCarriedAndWhatIsMissing_MostRepeatedFirst()
    {
        var cards = new[] { Typical("HCWood", 1, 9), Typical("HCHorses", 1, 8), Typical("HCGold", 2, 7) };
        var compared = TypicalDeckView.Compare(cards, new[] { "hcwood", "HCSomethingElse", " " });
        Assert.Equal(new[] { "HCWood" }, compared.Carried);
        Assert.Equal(new[] { "HCHorses", "HCGold" }, compared.Missing.Select(c => c.Card));
    }
}
