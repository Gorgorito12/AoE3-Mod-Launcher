using System;
using System.Collections.Generic;
using System.Linq;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>The way back through the links (design 168 F), without a window.</summary>
[Collection("wpf-and-language")]
public class ReturnTrailTests
{
    private static ReturnStop Stop(ReturnPage page, List<ReturnPage>? opened = null, string? name = null)
        => new(page, () => opened?.Add(page), name);

    /// <summary>THE ONE THAT MATTERS: four jumps come back in order, each to the page it left, and then there
    /// is nowhere left to go.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_FourJumpsComeBackInOrder()
    {
        var opened = new List<ReturnPage>();
        var trail = new ReturnTrail();
        foreach (var page in new[] { ReturnPage.Rooms, ReturnPage.Matches, ReturnPage.Civ, ReturnPage.Tournament }) trail.Leave(Stop(page, opened));
        while (trail.Back()) { }
        Assert.Equal(new[] { ReturnPage.Tournament, ReturnPage.Civ, ReturnPage.Matches, ReturnPage.Rooms }, opened);
        Assert.False(trail.Back());
        Assert.Equal("", trail.Label);
    }

    [Fact]
    public void ItKeepsTheLastEight()
    {
        var trail = new ReturnTrail();
        trail.Leave(Stop(ReturnPage.Library));
        for (int i = 0; i < ReturnTrail.Longest; i++) trail.Leave(Stop(ReturnPage.Matches));
        Assert.Equal(ReturnTrail.Longest, trail.Count);
        while (trail.Count > 1) trail.Back();
        Assert.Equal(ReturnPage.Matches, trail.Last!.Page);
    }

    /// <summary>Putting a page back goes through the methods a link and a tab go through: neither adds a stop
    /// nor empties the trail then.</summary>
    [Fact]
    public void PuttingAPageBackIsNotAnotherJump()
    {
        var trail = new ReturnTrail();
        trail.Leave(Stop(ReturnPage.Rooms));
        trail.Leave(new ReturnStop(ReturnPage.Matches, () =>
        {
            trail.Leave(Stop(ReturnPage.Stats));
            trail.Forget();
        }));
        Assert.True(trail.Back());
        Assert.Equal(ReturnPage.Rooms, Assert.IsType<ReturnStop>(trail.Last).Page);
        Assert.Equal(1, trail.Count);
    }

    /// <summary>A page that fails to come back leaves the trail working.</summary>
    [Fact]
    public void AFailureDoesNotLockTheTrail()
    {
        var trail = new ReturnTrail();
        trail.Leave(new ReturnStop(ReturnPage.Rooms, () => throw new InvalidOperationException()));
        Assert.Throws<InvalidOperationException>(() => trail.Back());
        trail.Leave(Stop(ReturnPage.Stats));
        Assert.Equal(1, trail.Count);
    }

    [Fact]
    public void TheButtonIsToldOfEveryChange()
    {
        var trail = new ReturnTrail();
        var said = new List<string>();
        var previous = Strings.Language;
        Strings.SetLanguage(Strings.LangEs);
        try
        {
            trail.Changed += () => said.Add(trail.Label);
            trail.Leave(Stop(ReturnPage.Matches));
            trail.Leave(Stop(ReturnPage.Profile, name: "Halcón"));
            trail.Leave(Stop(ReturnPage.Profile));
            trail.Back();
            trail.Forget();
            trail.Forget();
            Assert.Equal(new[] { "Volver a Partidas", "Halcón", "Mi perfil", "Halcón", "" }, said);
        }
        finally { Strings.SetLanguage(previous); }
    }

    /// <summary>Every page a jump can leave from has its own words, in both languages.</summary>
    [Fact]
    public void EveryPageHasItsWords()
    {
        var previous = Strings.Language;
        try
        {
            foreach (var language in new[] { Strings.LangEn, Strings.LangEs })
            {
                Strings.SetLanguage(language);
                var words = Enum.GetValues<ReturnPage>().Select(p => ReturnTrail.Says(Stop(p))).ToList();
                Assert.DoesNotContain(words, w => w.StartsWith("Return", StringComparison.Ordinal) || w.Length == 0);
                Assert.Equal(words.Count, words.Distinct().Count());
            }
        }
        finally { Strings.SetLanguage(previous); }
    }
}
