using System;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>What a selection in a chat copies and translates.</summary>
public class ChatCopyTextTests
{
    private static readonly string Nl = Environment.NewLine;

    [Fact]
    public void OnePersonsMessagesAreCopiedWithoutTheirName()
        => Assert.Equal($"done{Nl}you can play now",
            ChatCopyText.ForCopy(new ChatPiece[] { new("gorgorito_12", "done"), new("gorgorito_12", "you can play now") }));

    [Fact]
    public void AConversationSaysWhoWroteWhat()
        => Assert.Equal($"gorgorito_12: done{Nl}nathanr06: ok",
            ChatCopyText.ForCopy(new ChatPiece[] { new("gorgorito_12", "done"), new("nathanr06", "ok") }));

    /// <summary>The launcher's own lines have no author: they never make it a conversation, and nobody
    /// needs them translated.</summary>
    [Fact]
    public void TheLaunchersOwnLinesAreCopiedAsTheyAreAndNotTranslated()
    {
        var pieces = new ChatPiece[] { new("a", "hola"), new(null, "Rival joined"), new("a", "listo") };
        Assert.Equal($"hola{Nl}Rival joined{Nl}listo", ChatCopyText.ForCopy(pieces));
        Assert.Equal("hola\nlisto", ChatCopyText.ForTranslation(pieces));
        Assert.Equal("one\ntwo", ChatCopyText.ForTranslation(new ChatPiece[] { new("a", "one"), new("b", "two") }));
        Assert.Equal("", ChatCopyText.ForCopy(Array.Empty<ChatPiece>()));
    }

    [Theory]
    [InlineData("you can play", 5, 5, "can")]
    // Past the last letter, before the space, and at the very end.
    [InlineData("you can play", 3, 3, "you")]
    [InlineData("you can play", 12, 12, "play")]
    [InlineData("you can play", 0, 0, "you")]
    [InlineData("you can play", 5, 9, "can play")]
    [InlineData("¿estás listo?", 3, 3, "estás")]
    [InlineData("@nathan_06, ok", 4, 4, "nathan_06")]
    [InlineData(" x", 0, 0, " ")]
    [InlineData("", 0, 0, "")]
    public void ADoubleClickTakesTheWholeWord(string text, int from, int to, string word)
    {
        var (start, end) = ChatCopyText.WholeWords(text, from, to);
        Assert.Equal(word, text[start..end]);
    }

    [Fact]
    public void AnEmojiIsNeverCutInTwo()
    {
        const string text = "a👍🏽b";
        Assert.Equal(1, ChatCopyText.NextCharacter(text, 0));
        Assert.Equal(5, ChatCopyText.NextCharacter(text, 1));
        Assert.Equal(1, ChatCopyText.PreviousCharacter(text, 5));
        Assert.Equal(6, ChatCopyText.NextCharacter(text, 6));
        Assert.Equal(0, ChatCopyText.PreviousCharacter(text, 0));
    }
}
