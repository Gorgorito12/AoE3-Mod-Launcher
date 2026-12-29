using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The Friends window and the room's invite list with nobody behind them
/// (<c>--preview-dialog=friends:a</c>…, <c>invite:a</c>): the sample people of <see cref="PreviewSocialApi"/>
/// with the badges, records and rooms of design 141. What a button would do in a room is only said.
/// </summary>
public partial class MultiplayerTab
{
    private const string SampleId = "demo-";

    /// <summary>Badge, rating and record of each sample player; the player at this PC is "me".</summary>
    private static readonly Dictionary<string, (RankAge Age, int Place, double Elo, int Wins, int Losses)> SampleFacts = new()
    {
        [PreviewSocialApi.Me] = (RankAge.Imperial, 5, 1612, 0, 0),
        [SampleId + "Kaiser"] = (RankAge.Imperial, 4, 1630, 8, 11),
        [SampleId + "Aluclown"] = (RankAge.Industrial, 7, 1541, 3, 3),
        [SampleId + "Cuzco"] = (RankAge.Industrial, 9, 1455, 9, 3),
        [SampleId + "Almirante"] = (RankAge.Industrial, 11, 1402, 6, 5),
        [SampleId + "Siux"] = (RankAge.Fortress, 12, 1344, 0, 0),
        [SampleId + "Bicorne"] = (RankAge.Fortress, 13, 1318, 4, 3),
        [SampleId + "Rioplatense"] = (RankAge.Fortress, 15, 1288, 2, 1),
        [SampleId + "Malinche"] = (RankAge.Fortress, 18, 1210, 7, 2),
        [SampleId + "Zanjón"] = (RankAge.Colonial, 19, 1190, 2, 1),
        [SampleId + "TercioViejo"] = (RankAge.Colonial, 20, 1176, 0, 0),
        [SampleId + "Maluma"] = (RankAge.Colonial, 22, 1102, 0, 0),
    };

    private static SocialPerson SamplePerson(string name) => new() { UserId = SampleId + name, Login = name, DisplayName = name };

    internal void PreviewFriends(string variant)
    {
        PreviewSocial(variant, PreviewSocialApi.PresenceIn(variant));
        FillPreviewHost(ownRoom: variant is "l" or "w", variant);
        OpenSocial(PreviewSocialApi.Opens(variant));
        if (variant == "m") _socialWindow?.OpenAccount();
    }

    /// <summary>Over <c>--demo-room=…</c>, whose window has the button. b = more people than fit without a search.</summary>
    internal void PreviewInviteList(string variant)
    {
        PreviewSocial();
        _globalOnlineUsers.Clear();
        var people = RoomListDemoData.Online.Select(o => (o.Login, o.Status)).Append(("Siux", "online")).Append(("Maluma", "online"));
        if (variant == "b") people = people.Concat(Enumerable.Range(1, 20).Select(i => ("Jugador" + i, "online")));
        foreach (var (login, status) in people)
            _globalOnlineUsers.Add(new OnlinePlayer(SampleId + login, login, null, status == "online" ? "idle" : status, null, null, null));
        FillPreviewHost(ownRoom: true);
        // The sample room's own buttons do nothing.
        if (_lobbyWindow != null) _lobbyWindow.OnInvitePlayers = OpenInviteList;
        OpenInviteList();
    }

    private void FillPreviewHost(bool ownRoom, string variant = "a")
    {
        var rooms = RoomListDemoData.Rooms(DateTime.UtcNow).ToDictionary(r => r.Id);
        var called = new Dictionary<string, long>();
        var asked = new RoomAlerts();
        var waited = new HashSet<string>();
        var inside = variant == "w";
        var mine = !ownRoom ? null : new OwnRoom(
            new FriendRoom(PreviewSocialPlay.OwnRoom, inside ? "WoL 2v2" : "WoL 1v1", FriendRoom.KindText(true, inside ? 4 : 2, 0), inside ? 2 : 1, inside ? 4 : 2, InGame: false, null, null, CanJoin: false, "wol"),
            Localization.Strings.Get("FrRoomFriends"), Alone: !inside);
        if (inside) called[SampleId + "Siux"] = Environment.TickCount64;
        var began = DateTime.UtcNow;
        var history = PreviewSocialPlay.History(began);
        _previewSocialHost = null;
        _previewSocialHost = SocialHost with
        {
            Mine = () => mine,
            RoomOf = id => rooms.TryGetValue(id, out var lobby) ? FriendRoom.Of(lobby, canJoin: id != PreviewSocialPlay.FullRoom, RoomListDemoData.HostPingMs(id), DateTime.UtcNow) : null,
            FactsOf = id => SampleFacts.TryGetValue(id, out var f)
                ? new PersonFacts(new ShownBadge(BadgeKind.Solo, f.Age, f.Place, null, 0), f.Elo, f.Wins, f.Losses) : new PersonFacts(),
            Me = () => new SocialPerson { UserId = PreviewSocialApi.Me, Login = "Gorgorito12", DisplayName = "Gorgorito" },
            Online = () => new[] { "Kaiser", "Aluclown", "Malinche", "Cuzco", "Rioplatense", "Siux", "Maluma" }.Select(SamplePerson).ToList(),
            Search = async words =>
            {
                await Task.Delay(400);
                return SampleFacts.Keys.Where(id => id != PreviewSocialApi.Me).Select(id => SamplePerson(id[SampleId.Length..]))
                    .Where(p => FriendsView.Matches(p, words)).Select(p => new PickCandidate(p.UserId!, p.DisplayName!, "")).ToList();
            },
            PlayedWith = () => new[] { "Kaiser", "Cuzco", "Almirante", "Malinche", "Bicorne", "Aluclown" }
                .Select(n => (SamplePerson(n), SampleFacts[SampleId + n].Wins + SampleFacts[SampleId + n].Losses)).ToList(),
            Invite = p =>
            {
                called[p.UserId] = Environment.TickCount64;
                DemoRoomsSay("Invite " + MessagesView.NameOf(p));
                _socialWindow?.RefreshPresence();
            },
            Invited = called.ContainsKey,
            SinceInvited = id => called.TryGetValue(id, out var at) ? Environment.TickCount64 - at : null,
            JoinRoom = id => DemoRoomsSay("Join " + id),
            TellMe = room =>
            {
                asked.Toggle(room.Id, room.Title, room.ModId, room.InGame ? RoomAlertKind.MatchEnds : RoomAlertKind.SeatFrees);
                _socialWindow?.RefreshPresence();
            },
            Told = asked.Has,
            OpenRoom = people =>
            {
                DemoRoomsSay("Open a room for " + (people.Count == 0 ? "friends" : string.Join(", ", people.Select(MessagesView.NameOf))));
                return Task.FromResult(false);
            },
            // The buttons are looked at with the switch of "friends connect" off, which is when there is something to ask.
            Config = variant == "u" ? new LauncherConfig { NotifyFriendOnline = false } : _config,
            TellOnline = p =>
            {
                if (!waited.Remove(p.UserId)) waited.Add(p.UserId);
                _socialWindow?.RefreshPresence();
            },
            ToldOnline = waited.Contains,
            Searching = () => false,
            History = () => history,
            AskHistory = null,
            CanRematch = _ => true,
            Rematch = (p, _) =>
            {
                DemoRoomsSay("Rematch against " + MessagesView.NameOf(p));
                return Task.CompletedTask;
            },
            Live = _ => PreviewSocialPlay.Live(variant, DateTime.UtcNow),
            MatchBadge = (id, _) => variant == "r" && id == "demo-Almirante" ? new ShownBadge(BadgeKind.Solo, RankAge.Discovery, 0, null, 0)
                : SampleFacts.TryGetValue(id, out var f) ? new ShownBadge(BadgeKind.Solo, f.Age, f.Place, null, 0) : null,
            Ended = id => PreviewSocialPlay.Ended(variant, id, began),
            LeaveRoom = () =>
            {
                mine = null;
                called.Clear();
                _socialWindow?.RefreshPresence();
            },
            RefreshRooms = null,
        };
    }
}
