using System.Linq;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>"@name" in the global chat. The cases of <c>Names</c> are the server's own
/// (<c>src/global/mentions.test.ts</c>): the two have to agree on who a line names.</summary>
public class MentionTextTests
{
    private static readonly MentionCandidate[] People =
    {
        new("1", "Kaiser"), new("2", "Malinche"), new("3", "kai"), new("4", "Bismark", Online: false), new("5", "Makai", Online: false),
        new("me", "Kaique"),
    };

    [Theory]
    [InlineData("@", 1, 0, "")]
    [InlineData("hola @kai", 9, 5, "kai")]
    [InlineData("hola @kai", 7, 5, "k")]
    [InlineData("(@el.taita", 10, 1, "el.taita")]
    public void WhatIsBeingTypedAfterTheAt(string text, int caret, int start, string query)
        => Assert.Equal((start, query), MentionText.Typing(text, caret));

    [Theory]
    [InlineData("hola", 4)]
    [InlineData("hola @kai ", 10)]        // finished
    [InlineData("correo@kai", 10)]        // an address, not a name
    [InlineData("hola @kai", 3)]          // the caret is before it
    [InlineData("", 0)]
    public void NothingIsBeingTyped(string text, int caret) => Assert.Null(MentionText.Typing(text, caret));

    [Fact]
    public void OffersWhoStartsWithItThenWhoHoldsItAndNeverThePlayer()
        => Assert.Equal(new[] { "kai", "Kaiser", "Makai" }, MentionText.Offer("KAI", People, "me").Select(p => p.Login));

    [Fact]
    public void WithNothingTypedTheConnectedComeFirstAndTheListIsShort()
    {
        var offered = MentionText.Offer("", People.Concat(People), "me");
        Assert.Equal(MentionText.MaxOffered, offered.Count);
        Assert.True(offered.Take(3).All(p => p.Online));
        Assert.Equal(offered.Count, offered.Select(p => p.UserId).Distinct().Count());
    }

    [Fact]
    public void ChoosingPutsTheNameWhereItWasBeingTyped()
    {
        Assert.Equal(("hola @Kaiser ", 13), MentionText.Complete("hola @ka", 8, "Kaiser"));
        Assert.Equal(("hola @Kaiser ven", 13), MentionText.Complete("hola @ka ven", 8, "Kaiser"));
    }

    [Theory]
    [InlineData("@kaiser ven", "Kaiser", true)]
    [InlineData("oye @Kaiser.", "Kaiser", true)]
    [InlineData("@kaiser", "kai", false)]
    [InlineData("a@kai", "kai", false)]
    [InlineData("@el.taita hola", "el", false)]
    [InlineData("@el.taita hola", "el.taita", true)]
    [InlineData("@kaiser y @kai", "kai", true)]
    [InlineData("kaiser", "kaiser", false)]
    [InlineData("@", "", false)]
    public void ANameCountsOnlyWhole(string body, string login, bool named) => Assert.Equal(named, MentionText.Names(body, login));

    [Fact]
    public void NoMoreThanTheServersFive()
    {
        var many = Enumerable.Range(0, 9).Select(i => new MentionCandidate("u" + i, "p" + i)).ToList();
        Assert.Equal(MentionText.MaxMentions, MentionText.Mentioned(string.Join(' ', many.Select(m => "@" + m.Login)), many).Count);
        Assert.Empty(MentionText.Mentioned("p1 p2", many));
    }
}
