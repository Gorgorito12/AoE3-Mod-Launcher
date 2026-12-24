using System;
using System.Collections.Generic;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The sentences of the Statistics page (design 144).</summary>
[Collection("wpf-and-language")]
public class StatsWordsTests
{
    private static void In(string language, Action check)
    {
        var previous = Strings.Language;
        try { Strings.SetLanguage(language); check(); }
        finally { Strings.SetLanguage(previous); }
    }

    private static CivBoardRow Row(string name, int wins, int losses) => new(name, name, wins + losses, wins, losses, null);

    [Fact]
    public void NamesAreJoinedAsEachLanguageJoinsThem()
    {
        In("es", () =>
        {
            Assert.Equal("", StatsWords.Join(Array.Empty<string>()));
            Assert.Equal("A", StatsWords.Join(new[] { "A" }));
            Assert.Equal("A y B", StatsWords.Join(new[] { "A", "B" }));
            Assert.Equal("A, B e Italianos", StatsWords.Join(new[] { "A", "B", "Italianos" }));
            Assert.Equal("A y Hielo", StatsWords.Join(new[] { "A", "Hielo" }));
        });
        In("en", () => Assert.Equal("A, B and Italians", StatsWords.Join(new[] { "A", "B", "Italians" })));
    }

    /// <summary>The verdict never names a civilization luck could explain, and says so when there is none.</summary>
    [Fact]
    public void TheVerdictNamesOnlyTheOnesThatStandOut()
        => In("es", () =>
        {
            Assert.Equal("Alemanes ganan más de lo normal. Holandeses pierden más.",
                StatsWords.Verdict(new[] { Row("Alemanes", 60, 30), Row("Holandeses", 30, 60), Row("Suecos", 5, 5), Row("Otomanos", 2, 0) }));
            Assert.Equal(Strings.Get("StsVerdictEven"), StatsWords.Verdict(new[] { Row("Suecos", 5, 5), Row("Otomanos", 2, 0) }));
            Assert.Equal(Strings.Get("StsVerdictFew"), StatsWords.Verdict(new[] { Row("Otomanos", 2, 0) }));
            Assert.EndsWith(Strings.Get("StsVerdictNoneLess"), StatsWords.Verdict(new[] { Row("Alemanes", 60, 30) }));
        });

    /// <summary>What a server did not send is left out, never written as a zero.</summary>
    [Fact]
    public void TheHeadSaysOnlyWhatItWasTold()
        => In("es", () =>
        {
            Assert.Equal("", StatsWords.HeadLine(null, false));
            Assert.Equal("", StatsWords.HeadLine(new CommunityTotals { Matches = 0, WindowDays = 30 }, false));

            var full = new CommunityTotals
            {
                Matches = 325, WindowDays = 30, Players = 21, PlayersWindowDays = 7, Rated = 231,
                UnratedTopReason = "no_decided_result", UnratedTopReasonMatches = 54,
            };
            Assert.Equal("21 jugadores esta semana, unas 11 partidas al día. 231 puntuaron para el ELO y 54 se quedaron sin resultado.",
                StatsWords.HeadLine(full, false));

            // Another reason is not "no result", and is not said.
            full.UnratedTopReason = "same_side";
            Assert.DoesNotContain("54", StatsWords.HeadLine(full, false));
            Assert.Contains("por semana", StatsWords.HeadLine(new CommunityTotals { Matches = 9, WindowDays = 30 }, false));
        });

    [Fact]
    public void TeamGamesSayHowManyWereOfEachSize()
        => In("es", () =>
        {
            var totals = new CommunityTotals { Matches = 9, WindowDays = 30, TeamFormats = new() { new() { Players = 4, Matches = 6 }, new() { Players = 6, Matches = 3 } } };
            Assert.Contains("6 de 2v2 y 3 de 3v3", StatsWords.HeadLine(totals, true));
            Assert.DoesNotContain("2v2", StatsWords.HeadLine(totals, false));
            totals.TeamFormats.RemoveAt(1);
            Assert.Contains("Todas fueron de 2v2.", StatsWords.HeadLine(totals, true));
        });

    [Theory]
    [InlineData(1, "2nd", 2)]
    [InlineData(1, "3rd", 3)]
    [InlineData(1, "11th", 11)]
    [InlineData(1, "21st", 21)]
    [InlineData(1, "112th", 112)]
    public void PlacesAreOrdinals(int _, string said, int place)
    {
        In("en", () => Assert.Contains(said, StatsWords.Place(place)));
        In("es", () => Assert.Contains(place + ".ª", StatsWords.Place(place)));
    }

    /// <summary>
    /// Without the mod's files a card has only its internal name, and every tile of the deck read "HCS".
    /// </summary>
    [Theory]
    [InlineData("HCShipMiners2", "MIN")]
    [InlineData("HCXPUnlockFort2", "XPU")]
    [InlineData("YPHCExpandedTradingPost", "EXP")]
    [InlineData("HCRodeo", "ROD")]
    [InlineData("HCRas", "RAS")]
    [InlineData("HCSh", "HCS")]             // nothing left once the prefix goes
    [InlineData("Refrigeration", "REF")]
    [InlineData("4 Gauchos", "GAU")]
    public void ACardWithNoPictureIsToldApartByItsLetters(string name, string letters)
        => Assert.Equal(letters, StatsWords.CardLetters(name));

    [Fact]
    public void ComparingNamesTheFirstThreeMissingCards()
        => In("es", () =>
        {
            static TypicalCard Card(string n) => new(n, n, 5, 50, null, null);
            var cards = new[] { Card("A"), Card("B"), Card("C"), Card("D"), Card("E") };
            string Line(params string[] mine) => MultiplayerTab.ComparisonLine(cards, TypicalDeckView.Compare(cards, mine));
            Assert.Contains("5", Line("A", "B", "C", "D", "E"));
            Assert.Contains("B, C y D", Line("A"));
            Assert.DoesNotContain("E", Line("A").Split("B, C y D")[1]);
            Assert.EndsWith("E.", Line("A", "B", "C", "D"));
        });

    /// <summary>A mod's file writes "UnitedStates" where the game shows "United States": the deck of the
    /// civilization on screen was "nobody's".</summary>
    [Theory]
    [InlineData("UnitedStates", "United States", true)]
    [InlineData("Austrohungarians", "Austro-Hungarians", true)]
    [InlineData("Argentineans", "Argentines", false)]
    [InlineData(null, "British", false)]
    public void OneCivilizationIsTheSameByItsLetters(string? a, string? b, bool same)
        => Assert.Equal(same, MultiplayerTab.SameCiv(a, b));
}
