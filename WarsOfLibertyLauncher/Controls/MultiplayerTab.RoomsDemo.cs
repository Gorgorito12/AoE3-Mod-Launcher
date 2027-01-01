using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The Rooms page with sample rooms in it (design 86a-86e), for the same reason its siblings exist:
/// a list with seven rooms of every kind needs seven hosts, and a list that failed to load needs a
/// server that fails. Reached by <c>--demo-rooms=86a..86e</c> and from Settings → Developer.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>True while the Rooms page shows the sample. It stops the list poll, the community
    /// fetch and the chat fold's save from replacing or recording anything, and the buttons say
    /// what they would do instead of doing it.</summary>
    private bool _demoRooms;

    private RoomListDemoData.Scenario _demoRoomsScenario;

    /// <summary>Who the player is in the sample, where nobody is signed in.</summary>
    private const string DemoViewerId = RoomListDemoData.ViewerId;

    /// <summary>The fold the sample asks for, never written to the config.</summary>
    private bool? _demoChatFolded;

    /// <summary>Fill the Rooms page with the sample and show it.</summary>
    /// <param name="scenario"><c>86a</c>..<c>86e</c>, or empty / loading / error / offline / teams / mention / mentioned / friends / mine / live / watching / watching-live / activity-loading / activity-failed.</param>
    public void ShowDemoRooms(string? scenario = null)
    {
        _demoRooms = true;
        _demoRoomsScenario = RoomListDemoData.Parse(scenario);
        _demoInvited.Clear();
        // The sample carries a PING column (HostPingColumnShown), so the columns are re-resolved.
        _roomColumnsApplied = false;
        ApplyRoomColumns();
        _activeSubtab = Subtab.Rooms;
        UpdateSubtabHighlights();
        ShowSubtabView();
        // Signed out, nothing else would show the browser: RenderRoomsTab returns before it.
        BrowserPanel.Visibility = Visibility.Visible;

        _communityStats = StatsDemoData.Community();
        _communityStats.RecentMatches = RoomListDemoData.RecentMatches(DateTime.UtcNow);
        _activityError = ActivityFailure.None;
        if (_demoRoomsScenario is RoomListDemoData.Scenario.ActivityLoading or RoomListDemoData.Scenario.ActivityFailed)
        {
            _communityStats = null;
            if (_demoRoomsScenario == RoomListDemoData.Scenario.ActivityFailed) _activityError = ActivityFailure.Failed;
            _activityRetryUtc = DateTime.UtcNow.AddSeconds(15);
        }
        _activityFetchedUtc = DateTime.UtcNow;
        RenderActivityStrip();

        _demoChatFolded = RoomListDemoData.ChatFolded(_demoRoomsScenario);
        ApplyChatFold();
        FillDemoChat();

        var now = DateTime.UtcNow;
        RoomsErrorBox.Visibility = Visibility.Collapsed;
        switch (_demoRoomsScenario)
        {
            case RoomListDemoData.Scenario.Loading:
                _lastBrowserList = null;
                ShowRoomGhosts();
                break;
            case RoomListDemoData.Scenario.Error:
            case RoomListDemoData.Scenario.Offline:
                _lastBrowserList = null;
                ShowRoomsProblem(offline: _demoRoomsScenario == RoomListDemoData.Scenario.Offline);
                // Offline, "+ Create room" is off as it is for real (SetOfflineMode).
                CreateRoomButton.IsEnabled = _demoRoomsScenario != RoomListDemoData.Scenario.Offline;
                break;
            case RoomListDemoData.Scenario.Empty:
                _lastBrowserList = new();
                RenderRoomRows(_lastBrowserList);
                break;
            default:
                _lastBrowserList = _demoRoomsScenario switch
                {
                    RoomListDemoData.Scenario.Teams => RoomListDemoData.TeamRooms(now),
                    RoomListDemoData.Scenario.Friends => RoomListDemoData.FriendRooms(now),
                    RoomListDemoData.Scenario.Mine => RoomListDemoData.WithMyRoom(now),
                    RoomListDemoData.Scenario.Live => RoomListDemoData.LiveRooms(now),
                    RoomListDemoData.Scenario.Watching => RoomListDemoData.WatchedRooms(now, playing: false),
                    RoomListDemoData.Scenario.WatchingLive => RoomListDemoData.WatchedRooms(now, playing: true),
                    _ => RoomListDemoData.Rooms(now),
                };
                RenderRoomRows(_lastBrowserList);
                break;
        }
        _roomIdsSeeded = true;
        _lastRoomsRenderedAt = DateTime.Now;
        UpdateRoomsUpdatedLabel();
        _quickCardKey = null;
        RenderQuickCard();
        QueueActivityLayout();

        DiagnosticLog.Write($"Rooms: showing DEMO rooms ({_demoRoomsScenario}) — nothing came from a server.");
    }

    /// <summary>The sample chat and the sample players beside the list.</summary>
    private void FillDemoChat()
    {
        GlobalChatPanel.Children.Clear();
        _lastGlobalChatAuthor = null;
        _lastGlobalChatDate = null;
        _globalChatRendered = true;
        _globalTakesReplies = true;
        // The players first: a chat line takes its author's badge from this list.
        _globalOnlineUsers.Clear();
        GlobalChatPresenceText.Text = "12";
        // The friends too, with something waiting. Whoever is in the list is connected, as for real.
        PreviewSocial(presence: id => PreviewSocialApi.Presence(id)
            ?? (_globalOnlineUsers.FirstOrDefault(u => u.UserId == id) is { } u ? new PlayerPresence(u.Status, null) : null));
        // With a room of their own, the menu of a player invites to it.
        _previewSocialHost = null;
        if (_demoRoomsScenario == RoomListDemoData.Scenario.Mine) FillPreviewHost(ownRoom: true);
        if (_demoRoomsScenario == RoomListDemoData.Scenario.Teams)
            foreach (var (login, rating, rank, games) in RoomListDemoData.TeamHosts)
                _globalOnlineUsers.Add(new OnlinePlayer("demo-" + login, login, null, "idle", null, null, null,
                    rank, rating, 80, "team", null, games));
        else
            foreach (var (login, rating, status) in RoomListDemoData.Online)
                _globalOnlineUsers.Add(new OnlinePlayer("demo-" + login, login, null,
                    status == "online" ? "idle" : status, rating, 80, RoomListDemoData.PlaceOf(rating)));
        RenderPlayersPanel();

        var nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        foreach (var (login, body, ago) in RoomListDemoData.Chat)
            AppendGlobalChatRow(login, body, nowMs - ago * 60_000L, null, "demo-" + login, id: body);
        if (_demoRoomsScenario == RoomListDemoData.Scenario.Mentioned)
        {
            AppendGlobalChatRow("Kaiser", "@Gorgorito12 ¿te sumas al 2v2? Nos falta uno y ya está la sala abierta", nowMs - 50_000L, null,
                "demo-Kaiser", mentionsMe: true, id: "d1");
            AppendGlobalChatRow("Kaiser", "La contraseña es la de siempre", nowMs - 40_000L, null, "demo-Kaiser", id: "d2");
        }
        if (_demoRoomsScenario == RoomListDemoData.Scenario.Reply) FillDemoReplies(nowMs);
        if (_demoRoomsScenario == RoomListDemoData.Scenario.Mention)
        {
            GlobalChatInput.Text = "Voy, aviso a @";
            GlobalChatInput.CaretIndex = GlobalChatInput.Text.Length;
            RefreshMentionList();
        }
        UpdateGlobalChatEmptyHint();
        ScrollGlobalChatToEnd();
    }

    /// <summary>Answers of every shape: short, to the player, by a long name to a long text, and one
    /// that follows another of the same person.</summary>
    private void FillDemoReplies(long nowMs)
    {
        var (asked, asker) = (RoomListDemoData.Chat[0].Body, RoomListDemoData.Chat[0].Login);
        AppendGlobalChatRow("Gorgorito12", "Yo juego, dame cinco minutos", nowMs - 55_000L, null, "demo-Gorgorito12",
            id: "r1", answers: new ChatSaid(asked, asker, asked));
        AppendGlobalChatRow(asker, "Dale, te espero", nowMs - 50_000L, null, "demo-" + asker, mentionsMe: true,
            id: "r2", answers: new ChatSaid("r1", "Gorgorito12", "Yo juego, dame cinco minutos"));
        AppendGlobalChatRow(asker, "Y ya tengo la sala abierta", nowMs - 45_000L, null, "demo-" + asker, id: "r3");
        const string longest = "ElGranCapitanDeLosTerciosDeFlandes";
        AppendGlobalChatRow(longest, "¿Cabe uno más?", nowMs - 40_000L, null, "demo-" + longest,
            id: "r4", answers: new ChatSaid("gone", longest, "Mañana hay torneo de 2v2 a las ocho y todavía faltan dos equipos, apuntaos en la pestaña de torneos"));
        AnswerInGlobalChat(new ChatSaid(RoomListDemoData.Chat[3].Body, RoomListDemoData.Chat[3].Login, RoomListDemoData.Chat[3].Body));
    }

    /// <summary>What a sample row's button would have done, said instead of done.</summary>
    private void DemoRoomsSay(string what)
    {
        DiagnosticLog.Write($"Rooms DEMO: '{what}' pressed — nothing is sent.");
        _showAppToast?.Invoke(new AppToast.ToastOptions(
            AppToast.ToastTone.Info, AppToast.ToastIcon.Info, Strings.Get("RmDemoNotice"), what, Array.Empty<AppToast.ToastAction>(),
            AutoDismissMs: 3500, Cause: ToastCause.Answer));
    }
}
