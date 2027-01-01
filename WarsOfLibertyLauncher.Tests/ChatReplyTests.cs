using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>"Reply" in the three chats that are written in, and the quote over an answer.</summary>
[Collection("wpf-and-language")]
public class ChatReplyTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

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

    private static object? Call(MultiplayerTab tab, string method, params object?[] args)
        => typeof(MultiplayerTab).GetMethod(method, Private)!.Invoke(tab, args);

    private static JsonElement Json(string text) => JsonDocument.Parse(text).RootElement.Clone();

    private static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
    {
        if (root is T found) yield return found;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var inner in All<T>(child)) yield return inner;
    }

    private static List<Button> Links(DependencyObject root) => All<Button>(root).Where(b => Equals(b.Tag, ChatReply.LinkTag)).ToList();
    private static List<Button> Quotes(DependencyObject root) => All<Button>(root).Where(b => Equals(b.Tag, ChatReply.QuoteTag)).ToList();
    private static List<string> Words(DependencyObject root) => All<TextBlock>(root).Select(t => t.Text).ToList();
    private static void Press(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static string Line(string id, string who, string body, string? reply = null, string? mentions = null)
        => $"{{\"id\":\"{id}\",\"userId\":\"demo-{who}\",\"login\":\"{who}\",\"body\":\"{body}\",\"at\":1000"
           + (reply == null ? "" : $",\"reply\":{reply}") + (mentions == null ? "" : $",\"mentions\":[\"{mentions}\"]") + "}";

    private static string State(bool takes, params string[] lines)
        => $"{{\"online\":1,\"history\":[{string.Join(',', lines)}]{(takes ? ",\"chat_reply\":true" : "")}}}";

    /// <summary>In the private chat the player's own messages are by "Tú", and the bar said
    /// "Respondiendo a Tú".</summary>
    [Fact]
    public void AnsweringYourselfIsSaidInWordsThatRead() => Run(() =>
    {
        var bar = new ChatReplyBar { Said = new ChatSaid("m1", "Tú", "voy", mine: true) };
        Assert.Contains("Respondiendo a tu mensaje", Words(bar));
        bar.Said = new ChatSaid("m2", "Ana", "vale");
        Assert.Contains("Respondiendo a Ana", Words(bar));
    });

    private const string OfAna = "{\"id\":\"m1\",\"userId\":\"demo-Ana\",\"login\":\"Ana\",\"body\":\"quien juega?\"}";

    /// <summary>THE ONE THAT MATTERS: the word is on every message, the ones that follow another of the
    /// same person too, and it is "Reply" in Spanish as well.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_EveryMessageOfTheGlobalChatHasReply() => Run(() =>
    {
        var tab = new MultiplayerTab();
        Call(tab, "RenderGlobalChatState", Json(State(true, Line("m1", "Ana", "quien juega?"), Line("m2", "Ana", "nadie?"), Line("m3", "Beto", "yo", OfAna))));
        var links = Links(tab.GlobalChatPanel);
        Assert.Equal(3, links.Count);
        Assert.All(links, l => Assert.Equal("Reply", l.Content));

        Assert.Equal(Visibility.Collapsed, tab.GlobalReplyBar.Visibility);
        Press(links[1]);
        Assert.Equal("m2", tab.GlobalReplyBar.Said!.Id);
        Assert.Equal(Visibility.Visible, tab.GlobalReplyBar.Visibility);
        Assert.Contains("Respondiendo a Ana", Words(tab.GlobalReplyBar));
        Assert.Contains("nadie?", Words(tab.GlobalReplyBar));
        Press(All<Button>(tab.GlobalReplyBar).Single());
        Assert.Null(tab.GlobalReplyBar.Said);
        Assert.Equal(Visibility.Collapsed, tab.GlobalReplyBar.Visibility);
    });

    [Fact]
    public void AnOlderServerGetsNoReply() => Run(() =>
    {
        var tab = new MultiplayerTab();
        Call(tab, "RenderGlobalChatState", Json(State(false, Line("m1", "Ana", "quien juega?"))));
        Assert.Empty(Links(tab.GlobalChatPanel));
        Assert.Single(All<TextBox>(tab.GlobalChatPanel));
    });

    [Fact]
    public void AnAnswerSaysWhoItAnswersUnderItsOwnName() => Run(() =>
    {
        var tab = new MultiplayerTab();
        Call(tab, "RenderGlobalChatState", Json(State(true, Line("m1", "Ana", "quien juega?"), Line("m2", "Beto", "hola"), Line("m3", "Beto", "yo", OfAna))));
        var quote = Assert.Single(Quotes(tab.GlobalChatPanel));
        Assert.Equal(new[] { "Ana", "quien juega?" }, Words((DependencyObject)quote.Content));
        // Beto wrote just before, and is named again over the quote.
        Assert.Equal(2, Words(tab.GlobalChatPanel).Count(w => w == "Beto"));
    });

    [Fact]
    public void WhatABlockedPlayerSaidIsNotReadOverAnAnswerEither() => Run(() =>
    {
        // Zanjón is blocked in the sample.
        var tab = new MultiplayerTab();
        tab.PreviewSocial("a");
        const string ofZanjon = "{\"id\":\"m1\",\"userId\":\"demo-Zanjón\",\"login\":\"Zanjón\",\"body\":\"insulto\"}";
        Call(tab, "RenderGlobalChatState", Json(State(true, Line("m1", "Zanjón", "insulto"), Line("m2", "Beto", "calma", ofZanjon))));
        Assert.Empty(Quotes(tab.GlobalChatPanel));
        Assert.DoesNotContain("insulto", Words(tab.GlobalChatPanel));
        Assert.Contains(All<TextBox>(tab.GlobalChatPanel), t => t.Text == "calma");
    });

    [Fact]
    public void ThePlayerAnsweredIsToldInOtherWordsThanOneNamed() => Run(() =>
    {
        var cards = new List<AppToast.ToastOptions>();
        var tab = new MultiplayerTab();
        typeof(MultiplayerTab).GetField("_demoRooms", Private)!.SetValue(tab, true);
        typeof(MultiplayerTab).GetField("_showAppToast", Private)!.SetValue(tab, new Action<AppToast.ToastOptions>(cards.Add));
        var me = (string)typeof(MultiplayerTab).GetProperty("MentionViewerId", Private)!.GetValue(tab)!;
        var ofMine = $"{{\"id\":\"m1\",\"userId\":\"{me}\",\"login\":\"Yo\",\"body\":\"voy\"}}";
        Call(tab, "HandleGlobalChatLine", Json(Line("m2", "Beto", "te espero", ofMine, me)));
        Call(tab, "HandleGlobalChatLine", Json(Line("m3", "Beto", "@Yo ven", null, me)));
        // Without the mention the server took away for a block, nothing is said.
        Call(tab, "HandleGlobalChatLine", Json(Line("m4", "Beto", "eh", ofMine)));
        Assert.Equal(new[] { "Beto te respondió", "Beto te mencionó" }, cards.Select(c => c.Title));
    });

    [Fact]
    public void WhatIsAnsweredStaysWhenTheMessageCannotLeave() => Run(() =>
    {
        var tab = new MultiplayerTab();
        var socket = new LobbyWebSocket(new Uri("ws://127.0.0.1:1/"), "x");
        typeof(MultiplayerTab).GetField("_globalChatSocket", Private)!.SetValue(tab, socket);
        tab.GlobalReplyBar.Said = new ChatSaid("m1", "Ana", "quien juega?");
        tab.GlobalChatInput.Text = "yo";
        Call(tab, "SendGlobalChat");
        Assert.Equal("m1", tab.GlobalReplyBar.Said?.Id);
    });

    [Fact]
    public void TheFrameLeavesOutWhatItDoesNotHave()
    {
        static string Sent(IReadOnlyList<string>? mentions, string? reply) => JsonSerializer.Serialize(LobbyWebSocket.ChatFrame("hola", mentions, reply));
        Assert.Equal("{\"type\":\"chat\",\"body\":\"hola\"}", Sent(null, null));
        Assert.Equal("{\"type\":\"chat\",\"body\":\"hola\"}", Sent(Array.Empty<string>(), ""));
        Assert.Equal("{\"type\":\"chat\",\"body\":\"hola\",\"mentions\":[\"a\"],\"reply_to\":\"m1\"}", Sent(new[] { "a" }, "m1"));
    }

    [Fact]
    public void TheRightClickMenuStartsWithReply_WhereThereIsOne() => Run(() =>
    {
        List<string> MenuOf(TextBox line)
        {
            var menu = new ContextMenu();
            ChatText.FillMenu(menu, line, translate: true);
            return menu.Items.OfType<MenuItem>().Select(i => (string)i.Header).ToList();
        }
        ChatSaid? answered = null;
        var said = new ChatSaid("m1", "Ana", "hola");
        Assert.Equal("Reply", MenuOf(ChatText.Build("hola", 19, true, "Ana", said: said, reply: s => answered = s))[0]);
        Assert.DoesNotContain("Reply", MenuOf(ChatText.Build("hola", 19, true, "Ana", said: said)));
        Assert.DoesNotContain("Reply", MenuOf(ChatText.Build("entró", 19, false)));

        var menu = new ContextMenu();
        ChatText.FillMenu(menu, ChatText.Build("hola", 19, true, "Ana", said: said, reply: s => answered = s), translate: true);
        ((MenuItem)menu.Items[0]!).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        Assert.Same(said, answered);
    });

    /// <summary>A quote goes to its message, one the server named only after it was on screen too, and
    /// does nothing once that message has left the chat.</summary>
    [Fact]
    public void AQuoteGoesToItsMessage() => Run(() =>
    {
        var panel = new StackPanel();
        var scroller = new ScrollViewer { Content = panel, Width = 300, Height = 120 };
        var picked = ChatSelection.Attach(panel, scroller);
        var own = new ChatSaid(null, "Yo", "0");
        for (var i = 0; i < 40; i++)
        {
            var row = new StackPanel();
            row.Children.Add(ChatText.Build($"{i}", 19, true, "Yo", said: i == 0 ? own : new ChatSaid($"m{i}", "Yo", $"{i}")));
            panel.Children.Add(row);
        }
        void Lay() { scroller.Measure(new Size(300, 120)); scroller.Arrange(new Rect(0, 0, 300, 120)); scroller.UpdateLayout(); }
        Lay();
        scroller.ScrollToEnd();
        Lay();
        var end = scroller.VerticalOffset;
        Assert.True(end > 200);
        Assert.False(picked.Show(null));
        Assert.False(picked.Show("m0"));
        Assert.Equal(end, scroller.VerticalOffset);

        own.Id = "m0";
        Assert.True(picked.Show("m0"));
        Lay();
        Assert.Equal(0, scroller.VerticalOffset);
        Assert.NotNull(((StackPanel)panel.Children[0]).Background);
    });

    /// <summary>The bar that says who is answered takes room from the chat: what was last said does not
    /// go under it, and somebody reading further up is left where they were.</summary>
    [Fact]
    public void TheLastMessageStaysInSightWhenTheBoxGrows() => Run(() =>
    {
        var panel = new StackPanel();
        var scroller = new ScrollViewer { Content = panel };
        ChatSelection.Attach(panel, scroller);
        for (var i = 0; i < 40; i++) panel.Children.Add(ChatText.Build($"{i}", 19, true, "Yo"));
        void Lay(double height)
        {
            for (var i = 0; i < 2; i++) { scroller.Measure(new Size(300, height)); scroller.Arrange(new Rect(0, 0, 300, height)); scroller.UpdateLayout(); }
        }
        Lay(200);
        scroller.ScrollToEnd();
        Lay(200);
        Lay(150);
        Assert.Equal(scroller.ScrollableHeight, scroller.VerticalOffset, 1);
        scroller.ScrollToVerticalOffset(100);
        Lay(150);
        Lay(120);
        Assert.Equal(100, scroller.VerticalOffset, 1);
    });

    private static SocialWindow Conversation()
    {
        var w = new SocialWindow(new SocialHub(new PreviewSocialApi("a", DateTimeOffset.Now), PreviewSocialApi.Me, PreviewSocialApi.Presence));
        w.LoadAsync(new SocialPerson { UserId = "demo-Kaiser" }).GetAwaiter().GetResult();
        return w;
    }

    [Fact]
    public void APrivateMessageAnswersAnother() => Run(() =>
    {
        var w = Conversation();
        var links = Links(w.TalkRows);
        Assert.Equal(All<TextBox>(w.TalkRows).Count(), links.Count);
        Press(links[^1]);
        Assert.Equal("Kaiser", w.ReplyBar.Said!.Author);
        w.Entry.Text = "ya entro";
        var before = Quotes(w.TalkRows).Count;
        w.SendAsync().GetAwaiter().GetResult();
        Assert.Null(w.ReplyBar.Said);
        var quotes = Quotes(w.TalkRows);
        Assert.Equal(before + 1, quotes.Count);
        Assert.Equal(new[] { "Kaiser", "La sala es la de siempre, sin contraseña" }, Words((DependencyObject)quotes[^1].Content));
        // The next one answers nobody.
        w.Entry.Text = "listo";
        w.SendAsync().GetAwaiter().GetResult();
        Assert.Equal(before + 1, Quotes(w.TalkRows).Count);
    });

    [Fact]
    public void AnAnswerIsNotCarriedToAnotherConversation() => Run(() =>
    {
        var w = Conversation();
        Press(Links(w.TalkRows)[0]);
        Assert.NotNull(w.ReplyBar.Said);
        w.OpenAsync(new SocialPerson { UserId = "demo-Malinche" }).GetAwaiter().GetResult();
        Assert.Null(w.ReplyBar.Said);
    });
}
