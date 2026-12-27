using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>Private messages: the rules of the list and of a conversation, and the window over its
/// sample server.</summary>
[Collection("wpf-and-language")]
public class MessagesTests
{
    private static readonly DateTimeOffset Noon = new(DateTime.Today.AddHours(12));

    private static DirectMessage M(long id, string from, int minute, string body = "x")
        => new() { Id = id, FromId = from, ToId = from == "me" ? "a" : "me", Body = body, CreatedAt = Noon.AddMinutes(minute).ToUnixTimeMilliseconds() };

    [Fact]
    public void MessagesOfOnePersonCloseTogetherShareOneTime()
    {
        var rows = MessagesView.Rows(new[] { M(1, "a", 0), M(2, "a", 2), M(3, "a", 9), M(4, "me", 10) }, "me");
        Assert.Equal(new[] { true, false, true, true }, rows.Select(r => r.StartsGroup));
        Assert.Equal(new[] { false, true, true, true }, rows.Select(r => r.EndsGroup));
        Assert.Equal(new[] { false, false, false, true }, rows.Select(r => r.Mine));
    }

    [Fact]
    public void ADayIsAnnouncedOnceAndBreaksTheRun()
    {
        var rows = MessagesView.Rows(new[] { M(1, "a", -24 * 60), M(2, "a", -24 * 60 + 1), M(3, "a", 0) }, "me");
        Assert.Equal(new DateTime?[] { DateTime.Today.AddDays(-1), null, DateTime.Today }, rows.Select(r => r.Day));
        Assert.True(rows[1].EndsGroup && rows[2].StartsGroup);
    }

    [Fact]
    public void AMessageThatComesTwiceIsDrawnOnce()
        => Assert.Equal(new long[] { 1, 2, 3 }, MessagesView.Merge(new[] { M(2, "a", 2), M(3, "a", 3) }, new[] { M(1, "a", 1), M(3, "a", 3) }).Select(m => m.Id));

    [Fact]
    public void ANewMessageMovesItsConversationUpAndCountsOnlyWhenItIsNotBeingRead()
    {
        var list = new List<MessageConversation>
        {
            new() { UserId = "b", LastId = 5, LastAt = Noon.ToUnixTimeMilliseconds() },
            new() { UserId = "a", LastId = 1, LastAt = Noon.AddHours(-1).ToUnixTimeMilliseconds(), Unread = 1 },
        };
        var a = new SocialPerson { UserId = "a" };
        var after = MessagesView.WithMessage(list, a, M(6, "a", 5), "me", reading: false);
        Assert.Equal(new[] { "a", "b" }, after.Select(c => c.UserId));
        Assert.Equal(2, MessagesView.Unread(after));
        // The same frame again, and then the player's own answer.
        Assert.Equal(2, MessagesView.Unread(MessagesView.WithMessage(after, a, M(6, "a", 5), "me", reading: false)));
        Assert.Equal(0, MessagesView.Unread(MessagesView.WithMessage(after, a, M(7, "me", 6), "me", reading: false)));
        Assert.Single(MessagesView.WithMessage(null, a, M(6, "a", 5), "me", reading: false));
    }

    [Fact]
    public void WhatIsAlreadyInFrontOfThePlayerIsNotAnnounced()
    {
        Assert.Equal(default, MessagesView.ForMessage(reading: true));
        Assert.Equal(new MessageAlert(true, true), MessagesView.ForMessage(reading: false));
        Assert.Equal(new MessageAlert(false, true), MessagesView.ForMention(blocked: false, watchingChat: true));
        Assert.Equal(default, MessagesView.ForMention(blocked: true, watchingChat: false));
    }

    [Theory]
    [InlineData(false, false, false, "Blip")]
    [InlineData(false, false, true, "Mention")]
    [InlineData(true, false, false, "None")]
    [InlineData(true, false, true, "None")]
    // The line of somebody blocked was not drawn, and it sounded.
    [InlineData(false, true, false, "None")]
    [InlineData(false, true, true, "None")]
    public void ALineOfTheChatSoundsOnlyWhenItIsShown(bool own, bool blocked, bool namesMe, string notice)
        => Assert.Equal(notice, MessagesView.ForChatLine(own, blocked, namesMe).ToString());

    [Fact]
    public void EveryRefusalOfTheServerHasItsOwnWords()
    {
        var codes = new[] { "dm_you_blocked", "dm_you_are_off", "dm_refused", "dm_waiting", "dm_too_many_people", "dm_muted", "rate_limited", "not_found", "anything" };
        var keys = codes.Select(MessagesView.RefusalKey).ToList();
        Assert.Equal(codes.Length, keys.Distinct().Count());
        Assert.All(keys, k => Assert.NotEqual(k, Strings.Get(k)));
    }

    private static SocialWindow Open(string variant, string? with = "demo-Kaiser")
    {
        var w = new SocialWindow(new SocialHub(new PreviewSocialApi(variant, DateTimeOffset.Now), PreviewSocialApi.Me, PreviewSocialApi.Presence));
        w.LoadAsync(with == null ? null : new SocialPerson { UserId = with }).GetAwaiter().GetResult();
        return w;
    }

    private static void Run(Action body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var previous = Strings.Language;
            Strings.SetLanguage(Strings.LangEs);
            try { body(); }
            finally { Strings.SetLanguage(previous); }
        });
        Assert.Null(error);
    }

    private static int Bubbles(SocialWindow w)
        => w.TalkRows.Children.OfType<StackPanel>().Count(s => s.Children.OfType<Border>()
            .Concat(s.Children.OfType<DockPanel>().SelectMany(line => line.Children.OfType<Border>())).Any(b => Equals(b.Tag, SocialWindow.BubbleTag)));

    [Fact]
    public void SendingAddsTheMessageAndEmptiesTheBox() => Run(() =>
    {
        var w = Open("a");
        var before = Bubbles(w);
        w.Entry.Text = "  voy  ";
        Assert.True(w.SendButton.IsEnabled);
        w.SendAsync().GetAwaiter().GetResult();
        Assert.Equal(before + 1, Bubbles(w));
        Assert.Equal("", w.Entry.Text);
        Assert.False(w.SendButton.IsEnabled);
    });

    [Fact]
    public void ARefusedMessageStaysInTheBoxWithTheReason() => Run(() =>
    {
        var w = Open("g");
        w.Entry.Text = "hola";
        w.SendAsync().GetAwaiter().GetResult();
        Assert.Equal("hola", w.Entry.Text);
        Assert.Equal(Visibility.Visible, w.SendNotice.Visibility);
        Assert.Equal(Strings.Get("DmErrRefused"), w.SendNotice.Text);
    });

    [Fact]
    public void ChangingConversationKeepsWhatWasBeingWritten() => Run(() =>
    {
        var w = Open("a");
        w.Entry.Text = "a medias";
        w.OpenAsync(new SocialPerson { UserId = "demo-Malinche" }).GetAwaiter().GetResult();
        Assert.Equal("", w.Entry.Text);
        w.OpenAsync(new SocialPerson { UserId = "demo-Kaiser" }).GetAwaiter().GetResult();
        Assert.Equal("a medias", w.Entry.Text);
    });

    [Fact]
    public void EachStateShowsItsOwnPart() => Run(() =>
    {
        // Blocked: nothing to write in, and the strip offers to undo it.
        Assert.Equal((Visibility.Collapsed, Visibility.Visible), (Open("c").ComposerCard.Visibility, Open("c").StripCard.Visibility));
        Assert.Equal(Visibility.Visible, Open("e").MessagesOff.Visibility);
        Assert.Equal((Visibility.Collapsed, Visibility.Visible), (Open("a").MessagesOff.Visibility, Open("a").ComposerCard.Visibility));
        var down = Open("f", null);
        Assert.Equal((Strings.Get("FrFailedTitle"), Visibility.Collapsed, Visibility.Visible), (down.CenterTitle.Text, down.ReadyPane.Visibility, down.CenterButton.Visibility));
    });

    [Fact]
    public void ALiveMessageGoesInTheConversationItIsFor() => Run(() =>
    {
        var w = Open("a");
        var bubbles = Bubbles(w);
        w.Receive(M(900, "demo-Bicorne", 0), "demo-Bicorne");
        Assert.Equal(bubbles, Bubbles(w));
        w.Receive(M(901, "demo-Kaiser", 0), "demo-Kaiser");
        Assert.Equal(bubbles + 1, Bubbles(w));
    });
}
