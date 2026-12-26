using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Friends and messages against the server: where the client asks, and what the tab does with the
/// frames that come back (cards, counts, the chat without somebody blocked).
/// </summary>
[Collection("wpf-and-language")]
public class FriendsLiveTests
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

    // ------------------------------------------------------------------- the client

    /// <summary>A server that answers every request with <c>{}</c> and writes down what it was asked.</summary>
    private static (string Url, List<string> Asked, Task Server, CancellationTokenSource Stop) Recorder()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var asked = new List<string>();
        var stop = new CancellationTokenSource();
        var server = Task.Run(async () =>
        {
            try
            {
                while (!stop.IsCancellationRequested)
                {
                    using var client = await listener.AcceptTcpClientAsync(stop.Token);
                    using var stream = client.GetStream();
                    var buffer = new byte[16384];
                    var read = 0;
                    int headerEnd;
                    while ((headerEnd = Encoding.ASCII.GetString(buffer, 0, read).IndexOf("\r\n\r\n", StringComparison.Ordinal)) < 0)
                    {
                        var n = await stream.ReadAsync(buffer.AsMemory(read), stop.Token);
                        if (n == 0) break;
                        read += n;
                    }
                    var head = Encoding.ASCII.GetString(buffer, 0, Math.Max(headerEnd, 0));
                    var headers = head.Split("\r\n");
                    var length = headers
                        .Where(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                        .Select(l => int.Parse(l["Content-Length:".Length..].Trim())).FirstOrDefault();
                    // A JSON body of unknown length comes in chunks, ended by an empty one.
                    var chunked = headers.Any(l => l.StartsWith("Transfer-Encoding:", StringComparison.OrdinalIgnoreCase)
                                                   && l.Contains("chunked", StringComparison.OrdinalIgnoreCase));
                    bool Complete() => chunked
                        ? Encoding.ASCII.GetString(buffer, headerEnd + 4, read - headerEnd - 4).EndsWith("0\r\n\r\n", StringComparison.Ordinal)
                        : read >= headerEnd + 4 + length;
                    while (!Complete())
                    {
                        var n = await stream.ReadAsync(buffer.AsMemory(read), stop.Token);
                        if (n == 0) break;
                        read += n;
                    }
                    var body = chunked ? Dechunk(Encoding.UTF8.GetString(buffer, headerEnd + 4, read - headerEnd - 4))
                                       : Encoding.UTF8.GetString(buffer, headerEnd + 4, length);
                    var line = head.Split("\r\n")[0];   // "POST /friends/u1 HTTP/1.1"
                    lock (asked) asked.Add(string.Join(' ', line.Split(' ')[..2]) + (body.Length > 0 ? " " + body : ""));
                    const string answer = "{}";
                    var response = "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\n"
                        + $"Content-Length: {answer.Length}\r\nConnection: close\r\n\r\n" + answer;
                    await stream.WriteAsync(Encoding.UTF8.GetBytes(response), stop.Token);
                }
            }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
            finally { listener.Stop(); }
        });
        return ($"http://127.0.0.1:{port}", asked, server, stop);
    }

    private static string Dechunk(string raw)
    {
        var body = new StringBuilder();
        var at = 0;
        while (true)
        {
            var end = raw.IndexOf("\r\n", at, StringComparison.Ordinal);
            var size = Convert.ToInt32(raw[at..end], 16);
            if (size == 0) return body.ToString();
            body.Append(raw, end + 2, size);
            at = end + 2 + size + 2;
        }
    }

    [Fact]
    public async Task THE_ONE_THAT_MATTERS_TheClientAsksForFriendsAndMessagesWhereTheServerListens()
    {
        var (url, asked, server, stop) = Recorder();
        try
        {
            ISocialApi api = new LobbyApiClient(url, sessionToken: "token-A");
            await api.GetSocialAsync();
            await api.SaveSocialAsync(new SocialSettings { InvitesFrom = SocialSettings.Friends });
            await api.AddFriendAsync("u 1");
            await api.RemoveFriendAsync("u1");
            await api.GetMessagesWithAsync("u1");
            await api.GetMessagesWithAsync("u1", before: 5);
            await api.SendMessageAsync("u1", "hola");
            await api.ReadMessagesAsync("u1", 7);
            await api.BlockAsync("u1");
            await api.UnblockAsync("u1");
            Assert.Equal(new[]
            {
                "GET /social",
                "POST /social/settings {\"invites_from\":\"friends\"}",
                "POST /friends/u%201",
                "DELETE /friends/u1",
                "GET /messages/u1",
                "GET /messages/u1?before=5",
                "POST /messages/u1 {\"body\":\"hola\"}",
                "POST /messages/u1/read {\"up_to\":7}",
                "POST /blocks/u1",
                "DELETE /blocks/u1",
            }, asked);
        }
        finally
        {
            stop.Cancel();
            try { await server; } catch { }
        }
    }

    [Theory]
    [InlineData("friend_refused", "FrErrRefused")]
    [InlineData("friend_wait", "FrErrWait")]
    [InlineData("friend_limit", "FrErrTooMany")]
    [InlineData("friend_pending_limit", "FrErrTooManyPending")]
    [InlineData("friend_daily_limit", "FrErrTooManyToday")]
    [InlineData("not_found", "DmErrNotFound")]
    public void EveryRefusalOfTheServerHasItsOwnWords(string code, string key)
        => Assert.Equal(key, FriendsView.RefusalKey(code));

    [Fact]
    public void TheHelloAsksForMessagesAndFriends()
    {
        // The server sends their frames only to a launcher that names them.
        Assert.Contains("direct_messages", LobbyWebSocket.HelloFeatures);
        Assert.Contains("friends", LobbyWebSocket.HelloFeatures);
    }

    // ------------------------------------------------------------------- the tab

    private static void Run(Action<MultiplayerTab, List<AppToast.ToastOptions>> body)
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var sounds = SoundService.Enabled;
            SoundService.Enabled = false;   // the cards are the point here, not the speakers
            try
            {
                var tab = new MultiplayerTab();
                var cards = new List<AppToast.ToastOptions>();
                Set(tab, "_showAppToast", new Action<AppToast.ToastOptions>(cards.Add));
                body(tab, cards);
            }
            finally { SoundService.Enabled = sounds; }
        });
        Assert.Null(error);
    }

    private static void Set(object target, string field, object? value)
        => typeof(MultiplayerTab).GetField(field, Private)!.SetValue(target, value);

    private static T Get<T>(object target, string field) => (T)typeof(MultiplayerTab).GetField(field, Private)!.GetValue(target)!;

    private static object? Call(MultiplayerTab tab, string method, params object?[] args)
        => typeof(MultiplayerTab).GetMethod(method, Private)!.Invoke(tab, args);

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    private static string Person(string name) => $"{{\"user_id\":\"demo-{name}\",\"login\":\"{name}\",\"display_name\":\"{name}\"}}";

    private static JsonElement Message(string from, long id, string body)
        => Json($"{{\"type\":\"direct_message\",\"from\":{Person(from)},\"message\":{{\"id\":{id},\"from_id\":\"demo-{from}\",\"to_id\":\"me\",\"body\":\"{body}\",\"created_at\":1}}}}");

    private static JsonElement Update(string who, string state)
        => Json($"{{\"type\":\"friend_update\",\"user\":{Person(who)},\"state\":\"{state}\"}}");

    [Fact]
    public void AMessageRaisesACardAndCountsUnlessItsWriterIsBlocked() => Run((tab, cards) =>
    {
        var hub = tab.PreviewSocial("a");
        var unread = hub.Unread;
        Call(tab, "HandleDirectMessageFrame", Message("Kaiser", 900, "¿Otra?"));
        Assert.Equal(unread + 1, hub.Unread);
        var card = Assert.Single(cards);
        Assert.Equal(Strings.Format("DmCardTitle", "Kaiser"), card.Title);
        Assert.Equal("¿Otra?", card.Body);
        Assert.Equal("Kaiser", card.Person?.Name);
        // Answered on the card itself, and a second message goes into the same card.
        Assert.NotNull(card.Reply);
        Assert.Equal("dm-demo-Kaiser", card.Key);

        // Zanjón is blocked in the sample: whatever crosses the block says nothing.
        Call(tab, "HandleDirectMessageFrame", Message("Zanjón", 901, "hola"));
        Assert.Equal(unread + 1, hub.Unread);
        Assert.Single(cards);
    });

    [Fact]
    public void EveryWayFromTheWindowIntoARoomIsConnected() => Run((tab, _) =>
    {
        // "Enter" was drawn beside a friend's room and did nothing: nobody had connected it.
        var host = tab.SocialHost;
        Assert.NotNull(host.JoinRoom);
        Assert.NotNull(host.Invite);
        Assert.NotNull(host.OpenRoom);
        Assert.NotNull(host.LeaveRoom);
        Assert.NotNull(host.RefreshRooms);
        Assert.NotNull(host.OpenProfile);
    });

    [Fact]
    public void ARatingStillBeingPlacedIsNotShownToAFriend() => Run((tab, _) =>
    {
        var online = Get<List<MultiplayerTab.OnlinePlayer>>(tab, "_globalOnlineUsers");
        online.Add(new MultiplayerTab.OnlinePlayer("demo-Kaiser", "Kaiser", null, "idle", 1630, 60, 4, GamesPlayed: 40, InPlacement: false));
        online.Add(new MultiplayerTab.OnlinePlayer("demo-Siux", "Siux", null, "idle", 1650, 200, null, GamesPlayed: 2, InPlacement: true));
        Assert.Equal(1630, tab.SocialHost.FactsOf("demo-Kaiser").Elo);
        Assert.Null(tab.SocialHost.FactsOf("demo-Siux").Elo);
        // Of somebody nobody has data of, nothing is made up.
        Assert.Equal(new PersonFacts(), tab.SocialHost.FactsOf("demo-Nadie"));
    });

    [Fact]
    public void BeingAskedAndBeingAcceptedAreAnnouncedAndAnEndingIsNot() => Run((tab, cards) =>
    {
        var hub = tab.PreviewSocial("a");
        Call(tab, "HandleFriendUpdateFrame", Update("Nuevo", "incoming"));
        Assert.Equal(FriendState.Incoming, hub.StateOf("demo-Nuevo"));
        var asked = Assert.Single(cards);
        Assert.Equal(Strings.Format("FrCardRequest", "Nuevo"), asked.Title);
        // Both answers are given on the card, which then says what became of it.
        Assert.Equal(2, asked.Actions.Count);
        Assert.All(asked.Actions, a => Assert.NotNull(a.Settle));

        // Almirante had been asked by the player.
        Call(tab, "HandleFriendUpdateFrame", Update("Almirante", "friends"));
        Assert.True(hub.IsFriend("demo-Almirante"));
        Assert.Equal(Strings.Format("FrCardAccepted", "Almirante"), cards.Last().Title);

        // Kaiser ends it: the list changes, and nobody is told.
        Call(tab, "HandleFriendUpdateFrame", Update("Kaiser", "none"));
        Assert.False(hub.IsFriend("demo-Kaiser"));
        Assert.Equal(2, cards.Count);
    });

    [Fact]
    public void AFriendWhoConnectsIsAnnouncedButNotOneWhoWasThere() => Run((tab, cards) =>
    {
        tab.PreviewSocial("a");
        static JsonElement Online(params (string Name, string? Lobby)[] people) => Json("{\"onlineUsers\":[" + string.Join(",",
            people.Select(p => $"{{\"userId\":\"demo-{p.Name}\",\"login\":\"{p.Name}\",\"status\":\"in_room\"" + (p.Lobby is { } l ? $",\"lobbyId\":\"{l}\"" : "") + "}")) + "]}");

        Call(tab, "ParseOnlineUsers", Online(("Kaiser", "R9"), ("Extraño", null)));
        Assert.Empty(cards);   // the first list only says who is already here
        var kaiser = Get<System.Collections.IEnumerable>(tab, "_globalOnlineUsers").Cast<object>()
            .Single(u => (string)u.GetType().GetProperty("UserId")!.GetValue(u)! == "demo-Kaiser");
        Assert.Equal("R9", kaiser.GetType().GetProperty("LobbyId")!.GetValue(kaiser));

        Call(tab, "ParseOnlineUsers", Online(("Kaiser", "R9"), ("Extraño", null), ("Malinche", null), ("Otro", null)));
        Assert.Equal(Strings.Format("FrCardOnline", "Malinche"), Assert.Single(cards).Title);
    });

    [Fact]
    public void ALineNobodySeesIsNotCountedAsUnread() => Run((tab, _) =>
    {
        // Zanjón is blocked in the sample. With the chat folded, what they wrote added one to its number.
        tab.PreviewSocial("a");
        Set(tab, "_demoChatFolded", true);
        void Arrives(string name) => Call(tab, "HandleGlobalChatLine",
            Json($"{{\"login\":\"{name}\",\"body\":\"hola\",\"at\":1,\"userId\":\"demo-{name}\"}}"));
        Arrives("Kaiser");
        Assert.Equal(1, Get<int>(tab, "_chatUnread"));
        Arrives("Zanjón");
        Assert.Equal(1, Get<int>(tab, "_chatUnread"));
    });

    [Fact]
    public void ABlockedPlayersChatLinesGoAndComeBackWithTheBlock() => Run((tab, cards) =>
    {
        Set(tab, "_globalChatRendered", true);
        void Say(string name, string body) => Call(tab, "AppendGlobalChatLine",
            Json($"{{\"login\":\"{name}\",\"body\":\"{body}\",\"at\":1,\"userId\":\"demo-{name}\"}}"), false);
        List<string> Lines() => Texts(tab.GlobalChatPanel).ToList();

        Say("Kaiser", "uno");
        Say("Zanjón", "dos");
        Say("Malinche", "tres");
        Assert.Contains("dos", Lines());

        // Zanjón is blocked in the sample: once the friends are read, the line goes.
        var hub = tab.PreviewSocial("a");
        Assert.DoesNotContain("dos", Lines());
        Assert.Contains("uno", Lines());
        Assert.Contains("tres", Lines());
        Say("Zanjón", "cuatro");
        Assert.DoesNotContain("cuatro", Lines());

        var zanjon = hub.Blocked.Single(p => p.UserId == "demo-Zanjón");
        hub.UnblockAsync(zanjon).GetAwaiter().GetResult();
        Assert.Contains("dos", Lines());
        Assert.Contains("cuatro", Lines());
    });

    private static IEnumerable<string> Texts(DependencyObject root)
    {
        if (root is TextBox box) yield return box.Text;
        if (root is TextBlock block) yield return block.Text;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var text in Texts(child)) yield return text;
    }

    [Fact]
    public void ARefusedInviteAndAClosedRoomSayWhy() => Run((tab, cards) =>
    {
        Call(tab, "HandleInviteError", "invite_refused");
        Assert.Equal(Strings.Get("MpInviteErrGeneric"), Assert.Single(cards).Title);
        Assert.Equal(Strings.Get("MpInviteErrRefused"), cards[0].Body);
        var join = (string)Call(tab, "JoinErrorText", new LobbyApiException(403, "friends_only", "Friends only.", null))!;
        Assert.Equal(Strings.Get("MpJoinErrFriendsOnly"), join);
    });

    /// <summary>The server answers the invitations in turn and a refusal does not say whose it was.</summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ARefusedInviteNamesWhoeverWasInvitedAndNotAnother() => Run((tab, cards) =>
    {
        var waiting = Get<List<(string UserId, string Login, DateTime At)>>(tab, "_invitesOnTheWay");
        waiting.Add(("demo-Viejo", "Viejo", DateTime.UtcNow.AddMinutes(-1)));   // never answered: forgotten
        waiting.Add(("demo-Kaiser", "Kaiser", DateTime.UtcNow));
        waiting.Add(("demo-Malinche", "Malinche", DateTime.UtcNow));
        waiting.Add(("demo-Cuzco", "Cuzco", DateTime.UtcNow));

        Call(tab, "HandleInviteSentFrame", Json("{\"login\":\"Malinche\"}"));
        Assert.Equal("demo-Malinche", cards[0].Person?.Id);
        Call(tab, "HandleInviteError", "invite_target_offline");
        Assert.Equal(Strings.Format("MpInviteFailedTitle", "Kaiser"), cards[1].Title);
        Call(tab, "HandleInviteError", "invite_refused");
        Assert.Equal(Strings.Format("MpInviteFailedTitle", "Cuzco"), cards[2].Title);
        Assert.Empty(waiting);
        // One more than was asked: nobody is blamed.
        Call(tab, "HandleInviteError", "invite_refused");
        Assert.Null(cards[3].Person);
    });

    [Fact]
    public void AnInvitationOpensARoomForFriendsToWhoeverGotIt() => Run((tab, cards) =>
    {
        tab.PreviewSocial("a");
        Call(tab, "HandleInviteFrame", Json("{\"type\":\"invite\",\"lobbyId\":\"R5\",\"roomName\":\"2v2\",\"from\":{\"userId\":\"demo-Extraño\",\"login\":\"Extraño\"}}"));
        Assert.Contains("R5", Get<HashSet<string>>(tab, "_invitedRooms"));
    });

    /// <summary>The frame carries the Discord account's name; a friend is known by the one of the Friends
    /// window, so the same evening's notices said two names for one person.</summary>
    [Fact]
    public void AFriendsInvitationNamesThemAsTheFriendsWindowDoes() => Run((tab, cards) =>
    {
        tab.PreviewSocial("a");
        Call(tab, "HandleInviteFrame", Json("{\"type\":\"invite\",\"lobbyId\":\"R5\",\"roomName\":\"2v2\",\"from\":{\"userId\":\"demo-Kaiser\",\"login\":\"kaiser_1871\"}}"));
        Assert.Equal(Strings.Format("MpInviteToastTitle", "Kaiser"), cards[^1].Title);
        Call(tab, "HandleInviteFrame", Json("{\"type\":\"invite\",\"lobbyId\":\"R6\",\"roomName\":\"2v2\",\"from\":{\"userId\":\"nobody\",\"login\":\"nobody_1\"}}"));
        Assert.Equal(Strings.Format("MpInviteToastTitle", "nobody_1"), cards[^1].Title);
    });

    /// <summary>
    /// The real tab never said friends existed, so "Friends only" was offered in the previews and
    /// never to a player (found against the local server, 2026-12-23).
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheTabsCreateRoomOffersFriendsOnlyWhenTheServerKeepsFriends() => Run((tab, cards) =>
    {
        var profile = new ModProfile { Id = "wol", DisplayName = "WoL" };
        Set(tab, "_session", new MultiplayerSession(new LauncherConfig()));
        Set(tab, "_computeModFingerprint", new Func<ModProfile, Task<string>>(_ => Task.FromResult("0123456789abcdef")));
        bool Offers()
        {
            var dialog = (CreateLobbyDialog)Call(tab, "NewCreateLobbyDialog", new List<ModProfile> { profile }, profile)!;
            try
            {
                return dialog.AccessRow.Buttons.Any(b =>
                    System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "Segment:" + nameof(RoomAccess.Friends));
            }
            finally { dialog.Close(); }
        }

        Assert.False(Offers());   // a server without friends has no such room
        tab.PreviewSocial("a");
        Assert.True(Offers());
    });

    /// <summary>
    /// A row drawn while the room was closed to the player stayed closed after the host's invitation
    /// or once the friends were read, until the next list came (found against the local server).
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_ARoomForFriendsOpensInTheListTheMomentItOpensToThePlayer() => Run((tab, cards) =>
    {
        LobbySummary Room(string id, string host) => new()
        {
            Id = id, Title = "Sala " + id, ModId = "wol", MaxPlayers = 4, CurrentPlayers = 1, Status = "open", FriendsOnly = true,
            Host = new LobbyHost { Id = host, DiscordUsername = host, DisplayName = host },
        };
        Set(tab, "_lastBrowserList", new List<LobbySummary> { Room("R7", "demo-Extraño"), Room("R8", "demo-Kaiser") });
        bool Offered(string id) => Buttons(tab.RoomsListPanel).Any(b =>
            System.Windows.Automation.AutomationProperties.GetAutomationId(b) == "RoomAction:" + id);
        Call(tab, "RerenderRoomsFromCache");
        Assert.False(Offered("R7"));
        Assert.False(Offered("R8"));

        // Kaiser is a friend in the sample: reading the friends opens his room.
        tab.PreviewSocial("a");
        Assert.True(Offered("R8"));
        Assert.False(Offered("R7"));

        // The stranger invites the player.
        Call(tab, "HandleInviteFrame", Json("{\"type\":\"invite\",\"lobbyId\":\"R7\",\"roomName\":\"Sala R7\",\"from\":{\"userId\":\"demo-Extraño\",\"login\":\"Extraño\"}}"));
        Assert.True(Offered("R7"));
    });

    private static IEnumerable<Button> Buttons(DependencyObject root)
    {
        if (root is Button button) yield return button;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var b in Buttons(child)) yield return b;
    }

    [Fact]
    public void InvitationsTurnedOffOnThisPcBecomeNobodyOnTheServerOnce() => Run((tab, cards) =>
    {
        var config = new LauncherConfig { ReceiveInvites = false };
        Set(tab, "_config", config);
        var hub = tab.PreviewSocial("a");
        Assert.Equal(SocialSettings.All, hub.Settings.InvitesFrom);
        ((Task)Call(tab, "MoveInviteOptOutAsync", hub)!).GetAwaiter().GetResult();
        Assert.Equal(SocialSettings.None, hub.Settings.InvitesFrom);
        // The switch is on again, so this is done once and stops dropping what the server allows.
        Assert.True(config.ReceiveInvites);
    });
}
