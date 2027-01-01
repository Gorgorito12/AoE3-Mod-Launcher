using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WarsOfLibertyLauncher.Models.Multiplayer;

/// <summary>
/// All DTOs the launcher (de)serialises when talking to the lobby
/// backend. Property names match the JSON the backend emits exactly;
/// keeping them in one file makes it easy to spot drift between the
/// two repos.
/// </summary>

/// <summary>Result of <c>POST /auth/login/device</c>.</summary>
public class DeviceFlowStart
{
    [JsonPropertyName("user_code")]
    public string UserCode { get; set; } = "";

    [JsonPropertyName("verification_uri")]
    public string VerificationUri { get; set; } = "";

    /// <summary>Seconds between successive <c>POST /poll</c> requests.</summary>
    [JsonPropertyName("interval")]
    public int IntervalSeconds { get; set; } = 5;

    /// <summary>Zero when the server did not say; the sign-in window then names no duration.</summary>
    [JsonPropertyName("expires_in")]
    public int ExpiresInSeconds { get; set; }

    [JsonPropertyName("poll_handle")]
    public string PollHandle { get; set; } = "";
}

/// <summary>Successful <c>POST /auth/login/poll</c> result.</summary>
public class DeviceFlowComplete
{
    [JsonPropertyName("status")]
    public string Status { get; set; } = "";

    [JsonPropertyName("token")]
    public string Token { get; set; } = "";

    [JsonPropertyName("expires_at")]
    public long ExpiresAt { get; set; }

    [JsonPropertyName("user")]
    public LobbyUserSummary User { get; set; } = new();

    [JsonPropertyName("config")]
    public ServerConfig Config { get; set; } = new();
}

public class LobbyUserSummary
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    /// <summary>Discord username (snowflake-account legacy field; lowercase,
    /// unique for newer accounts). May differ from <see cref="DisplayName"/>,
    /// which is Discord's user-editable "global name".</summary>
    [JsonPropertyName("discord_username")]
    public string DiscordUsername { get; set; } = "";

    [JsonPropertyName("display_name")]
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }

    /// <summary>
    /// When the account first signed in, ISO-8601 UTC. Read for the profile header's
    /// "joined in {month}" line.
    ///
    /// <para><c>GET /me</c> has always sent this — it is <c>users.created_at</c>, present
    /// since the first migration — and no client had ever deserialized it. Null on a
    /// response that omits it, which is the only reason the header's line is optional
    /// rather than required.</para>
    /// </summary>
    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; set; }
}

public class ServerConfig
{
    [JsonPropertyName("max_concurrent_users")]
    public int MaxConcurrentUsers { get; set; } = 60;

    [JsonPropertyName("max_active_games")]
    public int MaxActiveGames { get; set; } = 8;

    [JsonPropertyName("lobby_max_players")]
    public int LobbyMaxPlayers { get; set; } = 8;

    [JsonPropertyName("chat_msgs_per_min")]
    public int ChatMsgsPerMin { get; set; } = 30;
}

public class LobbyHost
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("discord_username")]
    public string DiscordUsername { get; set; } = "";

    [JsonPropertyName("display_name")]
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }

    /// <summary>The host's rating, so the rooms table can show it beside their name.
    /// Null on a backend that predates it, and null for a player with no rating row —
    /// both mean "don't paint a number", never "1500".</summary>
    [JsonPropertyName("rating")]
    public double? Rating { get; set; }

    /// <summary>
    /// The host's Glicko deviation, and the ONLY thing that separates "1500 because they have
    /// never played" from "1500 because that is where they landed" — the rating alone cannot.
    ///
    /// <para>Nullable for the same reason the rating is: a backend that predates it says
    /// nothing, and nothing must not be read as a claim about the player. See
    /// <c>RatingDisplay.IsUnrated</c>.</para>
    /// </summary>
    [JsonPropertyName("rd")]
    public double? Rd { get; set; }

    /// <summary>
    /// The host's position on the 1v1 ladder, which the rooms row turns into the rank badge.
    /// <c>0</c> = below the entry bar (the Discovery age); <c>null</c> = a backend that predates
    /// the field or could not work it out, which draws NO badge — never read null as Discovery.
    /// The server computes it with the ladder's own WHERE and ORDER BY, so it is the number the
    /// Ranking table prints next to the same player.
    /// </summary>
    [JsonPropertyName("ladder_rank")]
    public int? LadderRank { get; set; }

    // ---- The team ladder and the badge preference (design handoff 51) ----
    // Same contracts as their 1v1 neighbours: a position of 0 = Discovery, null = unknown (an
    // older server or a failed lookup — no badge, never Discovery). The preference is
    // "highest" | "1v1" | "team"; null reads as Highest (Services/Multiplayer/RankBadgeChoice).

    [JsonPropertyName("ladder_rank_team")]
    public int? LadderRankTeam { get; set; }

    [JsonPropertyName("rating_team")]
    public double? RatingTeam { get; set; }

    [JsonPropertyName("rd_team")]
    public double? RdTeam { get; set; }

    [JsonPropertyName("badge_mode")]
    public string? BadgeMode { get; set; }

    /// <summary>Rated matches on each ladder, and whether the host is still being PLACED on it
    /// (design 55: a placement rating is written "1534?"). Null from an older backend.</summary>
    [JsonPropertyName("games_played")]
    public int? GamesPlayed { get; set; }

    [JsonPropertyName("games_played_team")]
    public int? GamesPlayedTeam { get; set; }

    [JsonPropertyName("in_placement")]
    public bool? InPlacement { get; set; }

    [JsonPropertyName("in_placement_team")]
    public bool? InPlacementTeam { get; set; }
}

/// <summary>Somebody inside a listed room, with the same public facts as its host.</summary>
public class ListedMember : LobbyHost
{
    /// <summary><c>player</c> or <c>spectator</c>.</summary>
    [JsonPropertyName("role")]
    public string Role { get; set; } = "player";

    /// <summary>1 or 2 in a team room. Null while they have not picked one, in a room without teams and
    /// from an older server.</summary>
    [JsonPropertyName("team")]
    public int? Team { get; set; }
}

public class LobbySummary
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    [JsonPropertyName("mod_combined_hash")]
    public string ModCombinedHash { get; set; } = "";

    [JsonPropertyName("max_players")]
    public int MaxPlayers { get; set; }

    /// <summary>
    /// How many of <see cref="MaxPlayers"/> are seats for watching rather than playing.
    ///
    /// <para>AoE3 has no engine-level spectator — an observer is a real player in a real map
    /// slot the map script leaves with no town centre, no settlers and no crates — so these
    /// seats are INSIDE the maximum, never added to it.</para>
    ///
    /// <para>Not nullable, and that is the right call here: the column is NOT NULL DEFAULT 0,
    /// so an older server that omits the field is describing rooms that genuinely have no
    /// observers. "Absent" and "none" are the same fact, unlike a tournament's manager list
    /// where they are not.</para>
    /// </summary>
    [JsonPropertyName("spectator_slots")]
    public int SpectatorSlots { get; set; }

    /// <summary>
    /// How many of <see cref="CurrentPlayers"/> are watching rather than playing.
    ///
    /// <para>The head count alone cannot answer "can I play here?" once a room has observer
    /// seats: four people in a five-seat room is either four players, or three and a caster,
    /// and those are opposite answers. Counted per row by the server rather than
    /// denormalised, so it cannot drift away from the roster.</para>
    ///
    /// <para>On the LIST only. The detail payload ships every member with their role and can
    /// count them; a second number saying the same thing could disagree with the first.</para>
    /// </summary>
    /// <summary>
    /// The bracket slot this room belongs to, or null for an ordinary room.
    ///
    /// <para>On the list as well as the detail because the JOIN path reads a summary: a room
    /// entered from the bracket has to be known as a tournament room before its window is
    /// drawn, not after.</para>
    /// </summary>
    [JsonPropertyName("tournament_match_id")]
    public string? TournamentMatchId { get; set; }

    /// <summary>The tournament that slot belongs to. Null against a server that predates it: the
    /// room window then keeps its plain header unless it was opened from the bracket.</summary>
    [JsonPropertyName("tournament_id")]
    public string? TournamentId { get; set; }

    /// <summary>A room the quick-match queue opened for two matched players: only they may enter,
    /// so the row shows the QUICK MATCH chip and no Join. False from a server without the queue.</summary>
    [JsonPropertyName("matchmaking")]
    public bool Matchmaking { get; set; }

    [JsonPropertyName("spectators_present")]
    public int SpectatorsPresent { get; set; }

    [JsonPropertyName("current_players")]
    public int CurrentPlayers { get; set; }

    [JsonPropertyName("is_private")]
    public bool IsPrivate { get; set; }

    /// <summary>Only the host's friends and whoever the host invites. False on an older server.</summary>
    [JsonPropertyName("friends_only")]
    public bool FriendsOnly { get; set; }

    /// <summary>
    /// Whether this room's match counts towards the ladder. Read-only from the server, which
    /// is the only side that decides it — see the note on <see cref="CreateLobbyRequest"/>.
    /// </summary>
    [JsonPropertyName("competitive")]
    public bool Competitive { get; set; }

    /// <summary>
    /// The Game Rules the host's game opens with (<c>LanAutoStartArgs</c>: 0 Standard … 7 King of
    /// the Hill). Null from a server older than the field, which must read as "not stated", never
    /// as Standard: such a room may well be a treaty only its creator knows about.
    /// </summary>
    [JsonPropertyName("game_rules")]
    public int? GameRules { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = "";

    [JsonPropertyName("created_at")]
    public string CreatedAt { get; set; } = "";

    /// <summary>When the match under way began, sent only while the room is in game. Null from
    /// an older server, and the row then says "In game" without a time.</summary>
    [JsonPropertyName("started_at")]
    public string? StartedAt { get; set; }

    [JsonPropertyName("host")]
    public LobbyHost Host { get; set; } = new();

    /// <summary>Everybody inside, in the order they came in. Null from an older server, or when it
    /// could not read them: then only the host is certain (<c>RoomPeople</c>).</summary>
    [JsonPropertyName("members")]
    public List<ListedMember>? Members { get; set; }

    /// <summary>
    /// The summary the join flow needs, built from <c>GET /lobbies/:id</c> when the room is not
    /// in the list.
    ///
    /// <para><b>Every flag the room has must cross over.</b> This was built inline with seven
    /// fields and left out <see cref="Competitive"/>, <see cref="SpectatorSlots"/> and
    /// <see cref="TournamentMatchId"/>: a player who reached a competitive or tournament room
    /// that way was treated as being in a casual one — no Record Game check, a 0.5 report, a
    /// rename pencil in a tournament room. <c>CreatedAt</c> is the one field the detail does not
    /// carry; its only reader is the "open for X" counter, which simply doesn't render.</para>
    /// </summary>
    public static LobbySummary FromDetail(LobbyDetail detail) => new()
    {
        Id = detail.Id,
        Title = detail.Title,
        ModId = detail.ModId,
        MaxPlayers = detail.MaxPlayers,
        SpectatorSlots = detail.SpectatorSlots,
        CurrentPlayers = detail.CurrentPlayers,
        IsPrivate = detail.IsPrivate,
        Competitive = detail.Competitive,
        GameRules = detail.GameRules,
        TournamentMatchId = detail.TournamentMatchId,
        TournamentId = detail.TournamentId,
        Status = detail.Status,
    };
}

public class LobbyListResponse
{
    [JsonPropertyName("lobbies")]
    public List<LobbySummary> Lobbies { get; set; } = new();
}

/// <summary><c>GET /lobbies/:id/live</c>: a room as somebody outside it may see it. Every field
/// may be missing; a player being placed, or one who keeps his rating private, has no rating.</summary>
public class LobbyLiveResponse
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("title")] public string? Title { get; set; }
    [JsonPropertyName("mod_id")] public string? ModId { get; set; }
    [JsonPropertyName("competitive")] public bool? Competitive { get; set; }
    [JsonPropertyName("max_players")] public int? MaxPlayers { get; set; }
    [JsonPropertyName("spectator_slots")] public int? SpectatorSlots { get; set; }
    [JsonPropertyName("game_rules")] public int? GameRules { get; set; }
    [JsonPropertyName("status")] public string? Status { get; set; }
    /// <summary>waiting | playing | ended.</summary>
    [JsonPropertyName("phase")] public string? Phase { get; set; }
    [JsonPropertyName("started_at")] public string? StartedAt { get; set; }
    [JsonPropertyName("tournament_id")] public string? TournamentId { get; set; }
    [JsonPropertyName("tournament_match_id")] public string? TournamentMatchId { get; set; }
    [JsonPropertyName("members")] public List<LobbyLiveMember>? Members { get; set; }
    [JsonPropertyName("result")] public LobbyLiveResult? Result { get; set; }

    /// <summary>The chance of each side when the match began (2026-12-28); it does not move after.</summary>
    [JsonPropertyName("odds")] public RoomOdds? Odds { get; set; }
    /// <summary>How the two of a ranked 1v1 did before, when they met.</summary>
    [JsonPropertyName("head_to_head")] public LobbyLiveHeadToHead? HeadToHead { get; set; }
    /// <summary>What a match of this mod and size usually lasts.</summary>
    [JsonPropertyName("usual_seconds")] public int? UsualSeconds { get; set; }
    /// <summary>Who closed their game with the match still under way.</summary>
    [JsonPropertyName("left")] public List<string>? Left { get; set; }
}

public class LobbyLiveHeadToHead
{
    [JsonPropertyName("a")] public string A { get; set; } = "";
    [JsonPropertyName("b")] public string B { get; set; } = "";
    [JsonPropertyName("a_wins")] public int AWins { get; set; }
    [JsonPropertyName("b_wins")] public int BWins { get; set; }
}

public class LobbyLiveMember
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("display_name")] public string? DisplayName { get; set; }
    [JsonPropertyName("discord_username")] public string? DiscordUsername { get; set; }
    [JsonPropertyName("avatar_url")] public string? AvatarUrl { get; set; }
    [JsonPropertyName("role")] public string? Role { get; set; }
    [JsonPropertyName("team")] public int? Team { get; set; }
    [JsonPropertyName("ready")] public bool? Ready { get; set; }
    [JsonPropertyName("rating")] public double? Rating { get; set; }
    [JsonPropertyName("games_played")] public int? GamesPlayed { get; set; }
    [JsonPropertyName("rating_team")] public double? RatingTeam { get; set; }
    [JsonPropertyName("games_played_team")] public int? GamesPlayedTeam { get; set; }
}

public class LobbyLiveResult
{
    [JsonPropertyName("match_id")] public string? MatchId { get; set; }
    [JsonPropertyName("ended_at")] public string? EndedAt { get; set; }
    [JsonPropertyName("duration_seconds")] public int? DurationSeconds { get; set; }
    [JsonPropertyName("rated")] public bool? Rated { get; set; }
    [JsonPropertyName("decided_by")] public string? DecidedBy { get; set; }
    [JsonPropertyName("players")] public List<LobbyLiveResultPlayer>? Players { get; set; }
}

public class LobbyLiveResultPlayer
{
    [JsonPropertyName("id")] public string Id { get; set; } = "";
    [JsonPropertyName("display_name")] public string? DisplayName { get; set; }
    [JsonPropertyName("avatar_url")] public string? AvatarUrl { get; set; }
    [JsonPropertyName("team")] public int? Team { get; set; }
    [JsonPropertyName("civ")] public string? Civ { get; set; }
    [JsonPropertyName("result")] public double? Result { get; set; }
}

/// <summary><c>GET /lobbies/:id/live/chat</c>: a tournament room's chat, for its organisers only.</summary>
public class LobbyLiveChatResponse
{
    [JsonPropertyName("chat")] public List<LobbyLiveChatLine>? Chat { get; set; }
}

public class LobbyLiveChatLine
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("user_id")] public string? UserId { get; set; }
    [JsonPropertyName("login")] public string? Login { get; set; }
    [JsonPropertyName("body")] public string? Body { get; set; }
    [JsonPropertyName("at")] public long? At { get; set; }
    /// <summary>What it answers: the name and the start of it.</summary>
    [JsonPropertyName("reply")] public WsChatReply? Reply { get; set; }
}

/// <summary>
/// GET /lobbies/radmin: the Radmin address of each public room's host, keyed by lobby id, for the
/// rooms list's per-host ping. Signed-in callers only; private and tournament rooms are never in it.
/// </summary>
public class HostRadminResponse
{
    [JsonPropertyName("hosts")]
    public Dictionary<string, string> Hosts { get; set; } = new();

    /// <summary>True from a server that includes rooms behind a password (2026-11-14). Absent from
    /// an older one, which publishes public rooms only.</summary>
    [JsonPropertyName("private_rooms")]
    public bool PrivateRooms { get; set; }
}

/// <summary>One member in a lobby's roster (from GET /lobbies/:id), used by the
/// "see who's in a room without joining" peek.</summary>
public class LobbyMember
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("discord_username")]
    public string DiscordUsername { get; set; } = "";

    [JsonPropertyName("display_name")]
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }

    [JsonPropertyName("is_ready")]
    public bool IsReady { get; set; }

    [JsonPropertyName("role")]
    public string Role { get; set; } = "player";

    /// <summary>Team 1 or 2 in a 2v2/3v3 room; null while the member has not picked one.</summary>
    [JsonPropertyName("team")]
    public int? Team { get; set; }
}

/// <summary>GET /lobbies/:id — a lobby's details WITH its member roster.</summary>
public class LobbyDetail
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    [JsonPropertyName("max_players")]
    public int MaxPlayers { get; set; }

    /// <summary>
    /// How many of <see cref="MaxPlayers"/> are seats for watching rather than playing.
    ///
    /// <para>AoE3 has no engine-level spectator — an observer is a real player in a real map
    /// slot the map script leaves with no town centre, no settlers and no crates — so these
    /// seats are INSIDE the maximum, never added to it.</para>
    ///
    /// <para>Not nullable, and that is the right call here: the column is NOT NULL DEFAULT 0,
    /// so an older server that omits the field is describing rooms that genuinely have no
    /// observers. "Absent" and "none" are the same fact, unlike a tournament's manager list
    /// where they are not.</para>
    /// </summary>
    [JsonPropertyName("spectator_slots")]
    public int SpectatorSlots { get; set; }

    [JsonPropertyName("current_players")]
    public int CurrentPlayers { get; set; }

    [JsonPropertyName("is_private")]
    public bool IsPrivate { get; set; }

    [JsonPropertyName("competitive")]
    public bool Competitive { get; set; }

    /// <summary>
    /// The Game Rules the host's game opens with (<c>LanAutoStartArgs</c>: 0 Standard … 7 King of
    /// the Hill). Null from a server older than the field, which must read as "not stated", never
    /// as Standard: such a room may well be a treaty only its creator knows about.
    /// </summary>
    [JsonPropertyName("game_rules")]
    public int? GameRules { get; set; }

    /// <summary>
    /// The bracket slot this room belongs to, or null for an ordinary room.
    ///
    /// <para><b>It changes what the room IS, not just what it is labelled.</b> A room carrying
    /// this admits only the entrants of that one tie \u2014 the server checks
    /// <c>isEntrantMember</c> before anything else, with no exemption for the tournament's own
    /// owner \u2014 so an invite button, a shareable code, a password and a row of open seats are
    /// five controls for things nobody can do.</para>
    ///
    /// <para>Nullable, and absent means absent: a server too old to send it is describing
    /// rooms that genuinely have no bracket behind them.</para>
    /// </summary>
    [JsonPropertyName("tournament_match_id")]
    public string? TournamentMatchId { get; set; }

    [JsonPropertyName("tournament_id")]
    public string? TournamentId { get; set; }

    [JsonPropertyName("status")]
    public string Status { get; set; } = "";

    [JsonPropertyName("host_user_id")]
    public string HostUserId { get; set; } = "";

    [JsonPropertyName("members")]
    public List<LobbyMember> Members { get; set; } = new();
}

public class CreateLobbyRequest
{
    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    [JsonPropertyName("mod_combined_hash")]
    public string ModCombinedHash { get; set; } = "";

    [JsonPropertyName("max_players")]
    public int MaxPlayers { get; set; } = 8;

    /// <summary>
    /// Seats to reserve for watchers, taken OUT of <see cref="MaxPlayers"/>.
    ///
    /// <para>A request, not a decision. The server clamps it — at most two, and never enough
    /// to leave fewer than two people playing — and the 201 echoes the effective value, which
    /// is how this side learns it was cut down without holding a copy of the rule.</para>
    /// </summary>
    [JsonPropertyName("spectator_slots")]
    public int SpectatorSlots { get; set; }

    [JsonPropertyName("password")]
    public string? Password { get; set; }

    /// <summary>Only the host's friends and whoever the host invites. An older server ignores it
    /// and echoes nothing, which is why the room says what the answer says.</summary>
    [JsonPropertyName("friends_only")]
    public bool FriendsOnly { get; set; }

    /// <summary>
    /// Ask for a competitive room. <b>A request, not a decision:</b> every mod shares the ladder
    /// by default, but the server can still refuse (a size no format names, or a mod its operator
    /// left off <c>RANKED_MOD_IDS</c>) and creates a casual room instead, so what the room actually is comes
    /// back on <see cref="CreateLobbyResponse.Competitive"/> and nowhere else. The launcher must
    /// never work out which mods are ranked — that policy lives on the server, and the day the
    /// list changes a local copy would be quietly wrong.
    /// </summary>
    [JsonPropertyName("competitive")]
    public bool Competitive { get; set; }

    /// <summary>
    /// The Game Rules the host wants if the room ends up casual. A request, like
    /// <see cref="Competitive"/>: the server makes a ranked room Standard and echoes what it
    /// stored on <see cref="CreateLobbyResponse.GameRules"/>.
    /// </summary>
    [JsonPropertyName("game_rules")]
    public int GameRules { get; set; }
}

public class CreateLobbyResponse
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("status")]
    public string Status { get; set; } = "";

    /// <summary>What the room actually is, after the server's clamp. Trust this, not the request.</summary>
    [JsonPropertyName("competitive")]
    public bool Competitive { get; set; }

    /// <summary>
    /// How many observer seats the room actually got, after the server's clamp — which caps
    /// them and refuses to leave fewer than two people playing. Trust this, not the request,
    /// for the same reason as <see cref="Competitive"/>.
    /// </summary>
    [JsonPropertyName("spectator_slots")]
    public int SpectatorSlots { get; set; }

    /// <summary>The Game Rules the room actually got; null from a server older than the field.</summary>
    [JsonPropertyName("game_rules")]
    public int? GameRules { get; set; }

    /// <summary>Whether the room only lets the host's friends in, as the server stored it; null from
    /// a server without friends, which made an ordinary room.</summary>
    [JsonPropertyName("friends_only")]
    public bool? FriendsOnly { get; set; }
}

public class JoinLobbyRequest
{
    [JsonPropertyName("mod_combined_hash")]
    public string ModCombinedHash { get; set; } = "";

    [JsonPropertyName("password")]
    public string? Password { get; set; }

    /// <summary>
    /// Ask for one of the room's watching seats instead of a playing one.
    ///
    /// <para>The server REFUSES when none is free rather than seating the asker as a player:
    /// somebody quietly given a player seat starts the game with a town centre, in a match
    /// that is now uneven and that nobody notices is uneven until it is over.</para>
    /// </summary>
    [JsonPropertyName("as_spectator")]
    public bool AsSpectator { get; set; }
}

public class JoinLobbyResponse
{
    [JsonPropertyName("lobby_id")]
    public string LobbyId { get; set; } = "";

    [JsonPropertyName("join_token")]
    public string JoinToken { get; set; } = "";

    [JsonPropertyName("ws_url")]
    public string WsUrl { get; set; } = "";
}

/// <summary>
/// One player of a finished match, as returned inside a history row.
///
/// <para>Mirrors the shape <see cref="LobbyHost"/> already uses for a room's host, because
/// the backend sends the two the same way — one convention for "a named person", not a
/// second one invented for history.</para>
/// </summary>
public class MatchHistoryParticipant
{
    [JsonPropertyName("user_id")]
    public string UserId { get; set; } = "";

    [JsonPropertyName("discord_username")]
    public string DiscordUsername { get; set; } = "";

    [JsonPropertyName("display_name")]
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }

    [JsonPropertyName("team")]
    public int Team { get; set; }

    /// <summary>
    /// The civilization this player used, by the name their mod calls it — resolved on the
    /// reporting machine by <c>CivNameResolver</c>, never a raw index.
    ///
    /// <para>Null is ordinary and means several different things: the match was reported before
    /// this existed, the mod ships no loose civ list, or the recording could not be joined to
    /// the room's roster. Every surface has to render without it.</para>
    /// </summary>
    [JsonPropertyName("civ")]
    public string? Civ { get; set; }

    /// <summary>
    /// The HOME CITY this player brought — "Beijing" — taken from the recording's
    /// <c>hcfilename</c> on the reporting machine.
    ///
    /// <para><b>The city and never the deck.</b> The recording carries no deck id, no deck name
    /// and no marker of which deck was active, and a city's decks can share a game mode, so
    /// which one was played is not knowable from here. The cards are further still: they sit in
    /// a file on that player's own machine and nobody else's launcher can read them.</para>
    ///
    /// <para>Null is ordinary — a match reported before this existed, or one whose recording was
    /// never joined to the room's roster — and every surface has to render without it.</para>
    /// </summary>
    [JsonPropertyName("home_city")]
    public string? HomeCity { get; set; }

    /// <summary>1.0 won, 0.0 lost, 0.5 the outcome could not be read — which is what MOST
    /// stored rows carry, and is never a draw. Classified through
    /// <c>MatchOutcomeView.Classify</c> so this file's meaning of the number and the result
    /// card's cannot drift apart.</summary>
    [JsonPropertyName("result")]
    public double Result { get; set; }

    [JsonPropertyName("rating_before")]
    public double? RatingBefore { get; set; }

    [JsonPropertyName("rating_after")]
    public double? RatingAfter { get; set; }

    // ---- Placement privacy (the lobby backend's src/elo/placementPrivacy.ts) ----
    // This participant's CURRENT placement on the match's ladder. While it is true the server sends
    // his before/after to nobody but himself, and the row writes "in placement 3/10" where his
    // change would be. Absent from an older server: then nothing is hidden by this, and the
    // counts-based reading in RatingDisplay still applies wherever the counts travel.

    [JsonPropertyName("in_placement")]
    public bool? InPlacement { get; set; }

    [JsonPropertyName("placement_played")]
    public int? PlacementPlayed { get; set; }

    [JsonPropertyName("placement_required")]
    public int? PlacementRequired { get; set; }
}

/// <summary>One line of match history as returned by GET /matches/history/:userId.</summary>
public class MatchHistoryRow
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    [JsonPropertyName("map_name")]
    public string? MapName { get; set; }

    /// <summary>
    /// The POOL the map was drawn from ("ESOC Maps"), not the map itself — the recording carries
    /// both and only one of them was ever stored. A civ's record on the competitive pool and its
    /// record across whatever anyone picks are different questions.
    /// </summary>
    [JsonPropertyName("map_pool")]
    public string? MapPool { get; set; }

    [JsonPropertyName("duration_seconds")]
    public int DurationSeconds { get; set; }

    /// <summary>How many players took part in the match. Computed server-side
    /// as COUNT(match_participants) for this match. 0 on an old backend that
    /// doesn't emit the field → the UI hides the "N players" chip.</summary>
    [JsonPropertyName("player_count")]
    public int PlayerCount { get; set; }

    [JsonPropertyName("started_at")]
    public string StartedAt { get; set; } = "";

    [JsonPropertyName("ended_at")]
    public string EndedAt { get; set; } = "";

    /// <summary>The rules it was played with, so a rematch has the same. Null from a server older than
    /// 2026-12-28.</summary>
    [JsonPropertyName("game_rules")]
    public int? GameRules { get; set; }

    /// <summary>
    /// The old local-disk upload's key. Always null now — the server keeps recordings in a
    /// bucket and says so through <see cref="HasReplay"/>. Kept only so the wire shape is
    /// unchanged; nothing reads it.
    /// </summary>
    [JsonPropertyName("replay_object_key")]
    public string? ReplayObjectKey { get; set; }

    /// <summary>
    /// True when a competitive recording of this match is in the storage bucket, which is what
    /// shows the "Download recording" button. Null from a server older than the field.
    /// </summary>
    [JsonPropertyName("has_replay")]
    public bool? HasReplay { get; set; }

    [JsonPropertyName("team")]
    public int Team { get; set; }

    [JsonPropertyName("civ")]
    public string? Civ { get; set; }

    [JsonPropertyName("score")]
    public int Score { get; set; }

    [JsonPropertyName("result")]
    public double Result { get; set; }

    [JsonPropertyName("rating_before")]
    public double? RatingBefore { get; set; }

    [JsonPropertyName("rating_after")]
    public double? RatingAfter { get; set; }

    /// <summary>Everyone who played, with their own win/loss — so a history row can name the
    /// opponent instead of only counting heads.
    ///
    /// <para>EMPTY on a backend that predates the field, exactly like <see cref="PlayerCount"/>
    /// before it: the row then renders as it always did, keeping the "N players" chip that the
    /// names otherwise replace.</para></summary>
    [JsonPropertyName("participants")]
    public List<MatchHistoryParticipant> Participants { get; set; } = new();

    /// <summary>
    /// Whether the server scored this match. <b>Null means an older row or an older
    /// backend — "we don't know" — and must not be read as "it counted".</b>
    /// </summary>
    [JsonPropertyName("rated")]
    public bool? Rated { get; set; }

    /// <summary>
    /// Why it did not score, verbatim from the server, or null when it did (or when the
    /// row predates the field).
    ///
    /// <para>The launcher deliberately does NOT work this out for itself — the policy of
    /// what counts lives on the server, and the one time a copy of it lived here too the
    /// two drifted. It maps to an explanation through
    /// <see cref="Services.Multiplayer.MatchOutcomeView.UnratedNoteKey"/>, the same
    /// mapping the end-of-match card uses, so the two surfaces cannot give a player
    /// different answers about the same match.</para>
    /// </summary>
    [JsonPropertyName("unrated_reason")]
    public string? UnratedReason { get; set; }

    /// <summary>
    /// Whether the ROOM was a competitive one — see the field of the same name on
    /// <see cref="CommunityMatch"/>. <b>Null is "we don't know", never "casual"</b>: it is
    /// joined from <c>lobbies</c>, so an old row whose lobby is gone has no answer.
    /// </summary>
    [JsonPropertyName("competitive")]
    public bool? Competitive { get; set; }

    // ---- Rating v3 (design 55k) ----

    /// <summary><c>default</c> (1v1) or <c>team</c>.</summary>
    [JsonPropertyName("rating_mode")]
    public string? RatingMode { get; set; }

    /// <summary>How much of the rating change this match was worth: 1.0 normally, 0.2-0.9 when
    /// the anti-farm rule discounted a repeated win over the same rival. Null when not rated.</summary>
    [JsonPropertyName("elo_factor")]
    public double? EloFactor { get; set; }

    /// <summary>The wins-in-a-row behind that factor. Null for a tournament game.</summary>
    [JsonPropertyName("farm_streak")]
    public int? FarmStreak { get; set; }

    /// <summary>The bracket it was played for; null for an ordinary room.</summary>
    [JsonPropertyName("tournament")]
    public MatchTournamentRef? Tournament { get; set; }

    /// <summary>The sides as the recording had them (lists of user ids), for 2v2/3v3.</summary>
    [JsonPropertyName("ingame_teams")]
    public List<List<string>>? IngameTeams { get; set; }

    /// <summary>The teams chosen in the room, Team 1 first; null when the room did not use them.</summary>
    [JsonPropertyName("room_teams")]
    public List<List<string>>? RoomTeams { get; set; }

    /// <summary>Which placement match this was for the player (1-based); null after placement.</summary>
    [JsonPropertyName("placement_index")]
    public int? PlacementIndex { get; set; }

    /// <summary>This match finished the player's placement.</summary>
    [JsonPropertyName("placement_completed")]
    public bool? PlacementCompleted { get; set; }
}

public class MatchHistoryResponse
{
    [JsonPropertyName("matches")]
    public List<MatchHistoryRow> Matches { get; set; } = new();
}

/// <summary>A player participating in a finished match.</summary>
public class MatchParticipantReport
{
    [JsonPropertyName("user_id")]
    public string UserId { get; set; } = "";

    [JsonPropertyName("team")]
    public int Team { get; set; }

    [JsonPropertyName("civ")]
    public string? Civ { get; set; }

    /// <summary>
    /// The home city this player brought, resolved here from the recording. See the field of the
    /// same name on <see cref="MatchHistoryParticipant"/> for why it is the city and never the
    /// deck.
    /// </summary>
    [JsonPropertyName("home_city")]
    public string? HomeCity { get; set; }

    [JsonPropertyName("score")]
    public int Score { get; set; }

    /// <summary>1.0 = win, 0.5 = draw, 0.0 = loss.</summary>
    [JsonPropertyName("result")]
    public double Result { get; set; }
}

/// <summary>Body of <c>POST /matches</c>.</summary>
public class ReportMatchRequest
{
    [JsonPropertyName("lobby_id")]
    public string? LobbyId { get; set; }

    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    [JsonPropertyName("mod_combined_hash")]
    public string ModCombinedHash { get; set; } = "";

    [JsonPropertyName("map_name")]
    public string? MapName { get; set; }

    /// <summary>
    /// The POOL the map was drawn from ("ESOC Maps"), not the map itself — the recording carries
    /// both and only one of them was ever stored. A civ's record on the competitive pool and its
    /// record across whatever anyone picks are different questions.
    /// </summary>
    [JsonPropertyName("map_pool")]
    public string? MapPool { get; set; }

    [JsonPropertyName("started_at")]
    public string StartedAt { get; set; } = "";

    [JsonPropertyName("ended_at")]
    public string EndedAt { get; set; } = "";

    [JsonPropertyName("duration_seconds")]
    public int DurationSeconds { get; set; }

    [JsonPropertyName("participants")]
    public List<MatchParticipantReport> Participants { get; set; } = new();

    /// <summary>
    /// SHA-256 of the recording this result was read from, when there was one.
    ///
    /// <para>The server keeps it under a unique index, so one recording can score at
    /// most one match. Everything that picks the right <c>.age3Yrec</c> runs on the
    /// machine of the person who benefits from the answer, which makes it good against
    /// accidents and worth nothing against intent; this is the half that lives
    /// somewhere the player cannot edit.</para>
    ///
    /// <para>Null when the game was not recorded — the common case — and the server
    /// treats a missing hash as "no recording", not as a duplicate.</para>
    /// </summary>
    [JsonPropertyName("replay_sha256")]
    public string? ReplaySha256 { get; set; }

    /// <summary>
    /// The match's own fingerprint, read out of the recording: the map seed and the host
    /// clock beside it.
    ///
    /// <para>The seed is what makes every machine generate the same map, so both players
    /// of one game carry it and two different games do not — which is how the server can
    /// tell whether the two of them read the SAME match without comparing a single name.
    /// (Comparing AoE3 profile names was the obvious idea and was rejected: they are
    /// often nothing like the Discord account and are awkward to change.)</para>
    ///
    /// <para>It also identifies the GAME rather than the FILE, so re-packing a recording
    /// no longer gets past the duplicate check.</para>
    ///
    /// <para>Null when there was no recording, and never sent as 0 — see the send sites.
    /// The host clock is carried but nothing is allowed to DEPEND on it until a
    /// two-machine test confirms both sides record the same value.</para>
    /// </summary>
    [JsonPropertyName("game_seed")]
    public long? GameSeed { get; set; }

    [JsonPropertyName("game_host_time")]
    public long? GameHostTime { get; set; }
}

/// <summary>
/// Our own reading of a match somebody else reported, for <c>POST /matches/confirm</c>.
///
/// <para>Reporting stays host-only — every client reaches the end of the match, and N
/// reporters would insert N copies of it. This is the smaller, separate thing: the other
/// player's launcher already reads its own recording and works out its own result, and
/// until now threw it away. It is <b>evidence only</b> and gates nothing; the server
/// stores it beside the host's claim so that in a few weeks there is a real answer to
/// "do the two readings ever disagree, and how often does the second one even arrive".</para>
///
/// <para>Keyed by lobby rather than by match on purpose: the guest usually leaves the game
/// BEFORE the host, so this often arrives while the match row does not exist yet.</para>
/// </summary>
public class ConfirmMatchRequest
{
    [JsonPropertyName("lobby_id")]
    public string LobbyId { get; set; } = "";

    /// <summary>
    /// OUR score, as our own recording tells it: 1 won, 0 lost, 0.5 could not be read.
    ///
    /// <para>0.5 is sent rather than withheld, deliberately. How often a player cannot
    /// read their own recording is precisely the number that decides whether agreement
    /// could ever be required — staying quiet about it would leave the evidence counting
    /// only the cases that went well.</para>
    /// </summary>
    [JsonPropertyName("result")]
    public double Result { get; set; } = 0.5;

    [JsonPropertyName("replay_sha256")]
    public string? ReplaySha256 { get; set; }

    /// <summary>
    /// Which civilization each account played, as OUR recording tells it — user id to the
    /// mod's display name — and the home city each brought.
    ///
    /// <para>This is what made the statistics fill up. The host's first-pass report was the
    /// only thing that ever carried a civilization, and the recording is usually not on disk
    /// yet when that report goes out: the result was corrected later by this confirmation,
    /// but the civilization never was, so 43 of the 44 matches on the live server had none.
    /// The server fills GAPS only — a civilization the host did report is never overwritten
    /// by a guest's reading. Omitted, not sent empty, when the recording gave nothing.</para>
    /// </summary>
    [JsonPropertyName("civs")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? Civs { get; set; }

    [JsonPropertyName("home_cities")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? HomeCities { get; set; }

    /// <summary>
    /// The match's own fingerprint, read out of the recording: the map seed and the host
    /// clock beside it.
    ///
    /// <para>The seed is what makes every machine generate the same map, so both players
    /// of one game carry it and two different games do not — which is how the server can
    /// tell whether the two of them read the SAME match without comparing a single name.
    /// (Comparing AoE3 profile names was the obvious idea and was rejected: they are
    /// often nothing like the Discord account and are awkward to change.)</para>
    ///
    /// <para>It also identifies the GAME rather than the FILE, so re-packing a recording
    /// no longer gets past the duplicate check.</para>
    ///
    /// <para>Null when there was no recording, and never sent as 0 — see the send sites.
    /// The host clock is carried but nothing is allowed to DEPEND on it until a
    /// two-machine test confirms both sides record the same value.</para>
    /// </summary>
    [JsonPropertyName("game_seed")]
    public long? GameSeed { get; set; }

    [JsonPropertyName("game_host_time")]
    public long? GameHostTime { get; set; }
}

/// <summary>Answer to <c>POST /matches/confirm</c>. <c>Matched</c> is false when the host
/// has not reported yet, which is normal — the report ties it when it arrives.</summary>
public class ConfirmMatchResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("matched")]
    public bool Matched { get; set; }
}

/// <summary>
/// <c>POST /matches/civs</c>: the civilizations and home cities a participant's recording names,
/// and nothing else — no result, no seed. It exists for the HOST, whose report usually goes out
/// before the recording is on disk and who may not confirm his own report; the server only fills
/// gaps with it. An older server answers 404 and nothing changes.
/// </summary>
public class MatchCivsRequest
{
    [JsonPropertyName("lobby_id")]
    public string LobbyId { get; set; } = "";

    [JsonPropertyName("civs")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? Civs { get; set; }

    [JsonPropertyName("home_cities")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? HomeCities { get; set; }
}

/// <summary>Answer to <c>POST /matches/civs</c>: <c>Matched</c> false when the lobby has no stored
/// match yet; <c>Filled</c> how many gaps it filled.</summary>
public class MatchCivsResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("matched")]
    public bool Matched { get; set; }

    [JsonPropertyName("filled")]
    public int Filled { get; set; }
}

/// <summary>
/// A match that had been stored WITHOUT a result was decided afterwards, from a recording one
/// of its two players read after the report had already gone out.
///
/// <para>It arrives on the always-on global socket rather than the room's, because by the time
/// it exists the room has been closed for minutes: the correction has nowhere else to land.</para>
/// </summary>
public sealed record MatchRatedNotice(
    string MatchId,
    string ModId,
    string? MapName,
    double? Result,
    double? RatingBefore,
    double? RatingAfter,
    /// <summary>Set when the news is that the match did NOT move anybody's rating:
    /// <c>game_crashed</c> when the loser's verified crash voided it, <c>season_closed</c> when
    /// its result arrived after its rating season had ended (the result stands, the rating does
    /// not). Null for an ordinary rating.</summary>
    string? UnratedReason = null,
    /// <summary>Rating v3: the anti-farm factor, the streak behind it, and the placement facts.</summary>
    double? EloFactor = null,
    int? FarmStreak = null,
    string? RatingMode = null,
    int? PlacementPlayed = null,
    int? PlacementRequired = null,
    bool? PlacementCompleted = null,
    int? EnteredRank = null);

public class ReportMatchResponse
{
    [JsonPropertyName("match_id")]
    public string MatchId { get; set; } = "";

    /// <summary>
    /// Whether the server actually moved anyone's rating. Defaults to false, which is
    /// what an older backend that says nothing effectively means — and false is the safe
    /// direction: it shows no rating claim rather than inventing one.
    /// </summary>
    [JsonPropertyName("rated")]
    public bool Rated { get; set; }

    /// <summary>
    /// Why it did not, when it did not. The launcher NEVER works this out for itself:
    /// what counts is the server's policy (which mods have a ladder, what a plausible
    /// match looks like), and keeping a second copy here is exactly how the card came to
    /// promise "it counted towards no one's rating" about matches the backend was busy
    /// rating. See <c>MatchOutcomeView.UnratedNoteKey</c> for the strings.
    /// </summary>
    [JsonPropertyName("unrated_reason")]
    public string? UnratedReason { get; set; }

    [JsonPropertyName("rating_changes")]
    public List<RatingChange> RatingChanges { get; set; } = new();

    // ---- Rating v3 (design 55j) ----

    [JsonPropertyName("elo_factor")]
    public double? EloFactor { get; set; }

    [JsonPropertyName("farm_streak")]
    public int? FarmStreak { get; set; }

    [JsonPropertyName("rating_mode")]
    public string? RatingMode { get; set; }

    [JsonPropertyName("tournament")]
    public bool? Tournament { get; set; }

    /// <summary>For <c>teams_mismatch</c>: the sides the game had, as lists of user ids.</summary>
    [JsonPropertyName("ingame_teams")]
    public List<List<string>>? IngameTeams { get; set; }

    [JsonPropertyName("room_teams")]
    public List<List<string>>? RoomTeams { get; set; }
}

/// <summary>
/// A player's standing, from <c>GET /matches/elo/:userId</c>. Everything here lives on the
/// server — the launcher stores none of it.
///
/// <para><b><see cref="Wins"/> and <see cref="Losses"/> count DECIDED games only</b>, so they
/// do not add up to <see cref="GamesPlayed"/>: a match whose outcome could not be read is
/// recorded as 0.5 and is neither. That gap is the normal case, not an anomaly — see
/// <c>MultiplayerTab.FormatWinrate</c> for why the rate must divide by the two rather than by
/// the total. Both are 0 against a backend that predates them, which reads the same as "no
/// decided games yet" and hides the line either way.</para>
/// </summary>
public class EloSnapshot
{
    [JsonPropertyName("rating")]
    public double Rating { get; set; }

    /// <summary>Glicko deviation — high means the rating is still provisional.</summary>
    [JsonPropertyName("rd")]
    public double Rd { get; set; }

    [JsonPropertyName("games_played")]
    public int GamesPlayed { get; set; }

    [JsonPropertyName("wins")]
    public int Wins { get; set; }

    [JsonPropertyName("losses")]
    public int Losses { get; set; }

    /// <summary>The player's place on the 1v1 ladder, for the rank badge on the account block.
    /// 0 = not on the ladder (Discovery); null = an older backend, or the lookup failed — no
    /// badge, never Discovery.</summary>
    [JsonPropertyName("ladder_rank")]
    public int? LadderRank { get; set; }

    /// <summary>How many players are on that ladder: the ages are cut by a SHARE of it, so the
    /// badge cannot be drawn from the position alone. Null = unknown.</summary>
    [JsonPropertyName("ladder_size")]
    public int? LadderSize { get; set; }

    // ---- The team ladder and the badge preference (design handoff 51) ----
    // Same contracts as their 1v1 neighbours: a position of 0 = Discovery, null = unknown (an
    // older server or a failed lookup — no badge, never Discovery). The preference is
    // "highest" | "1v1" | "team"; null reads as Highest (Services/Multiplayer/RankBadgeChoice).

    [JsonPropertyName("ladder_rank_team")]
    public int? LadderRankTeam { get; set; }

    [JsonPropertyName("ladder_size_team")]
    public int? LadderSizeTeam { get; set; }

    [JsonPropertyName("rating_team")]
    public double? RatingTeam { get; set; }

    [JsonPropertyName("rd_team")]
    public double? RdTeam { get; set; }

    [JsonPropertyName("games_played_team")]
    public int? GamesPlayedTeam { get; set; }

    /// <summary>Settable: the profile's selector writes the new choice here at once and the
    /// POST follows (optimistic), so every surface that reads the standing repaints with it.</summary>
    [JsonPropertyName("badge_mode")]
    public string? BadgeMode { get; set; }

    /// <summary>
    /// Whether this player keeps his rating private (server migration 0034). Null from an older
    /// server — which is what keeps the "Show my ELO" setting hidden there, since it could not
    /// store the choice. Settable for the same optimistic repaint as <see cref="BadgeMode"/>.
    /// </summary>
    [JsonPropertyName("rating_private")]
    public bool? RatingPrivate { get; set; }

    // ---- Rating v3 (design 55d-55f, 55n) ----

    [JsonPropertyName("placement_required")]
    public PlacementRequirement? PlacementRequired { get; set; }

    /// <summary>The standing on each ladder. Null on an older backend.</summary>
    [JsonPropertyName("ladders")]
    public LadderStandings? Ladders { get; set; }

    /// <summary>Points given back for opponents banned for cheating. Only for the player himself.</summary>
    [JsonPropertyName("refunds")]
    public List<RefundNotice>? Refunds { get; set; }

    // ---- The profile's cover (design 140, server migration 0039) ----

    private string? _profileCoverShown;

    /// <summary>The war or the mod (<c>mod:&lt;id&gt;</c>) whose picture stands behind this player's name, or
    /// null for the usual one. Not sent at all by an older server, nor to others when it is a painting and the
    /// player keeps their rating private (it would name one of their medals): <see cref="ProfileCoverSent"/>
    /// tells the two apart.</summary>
    [JsonPropertyName("profile_cover_shown")]
    public string? ProfileCoverShown
    {
        get => _profileCoverShown;
        set { _profileCoverShown = value; ProfileCoverSent = true; }
    }

    [JsonIgnore]
    public bool ProfileCoverSent { get; private set; }

    /// <summary>What the player chose: "auto" (the last war they won), a war's id or a mod's. Only for
    /// themselves; null from an older server, which could not store it.</summary>
    [JsonPropertyName("profile_cover")]
    public string? ProfileCover { get; set; }

    /// <summary>The wars he has won, the latest first. Only for himself.</summary>
    [JsonPropertyName("profile_covers_won")]
    public List<string>? ProfileCoversWon { get; set; }

    /// <summary>The server takes a mod's picture as a cover. Only for the player themselves; null from one
    /// that would refuse it.</summary>
    [JsonPropertyName("profile_cover_mods")]
    public bool? ProfileCoverMods { get; set; }
}

/// <summary>Body of <c>POST /me/profile-cover</c> (design 140).</summary>
public class ProfileCoverRequest
{
    [JsonPropertyName("profile_cover")]
    public string ProfileCover { get; set; } = "auto";
}

/// <summary>What the server stored, and the painting it means today.</summary>
public class ProfileCoverResponse
{
    [JsonPropertyName("profile_cover")]
    public string? ProfileCover { get; set; }

    [JsonPropertyName("profile_cover_shown")]
    public string? ProfileCoverShown { get; set; }
}

/// <summary>Body of <c>POST /me/badge-mode</c> (design handoff 51c).</summary>
public class BadgeModeRequest
{
    [JsonPropertyName("badge_mode")]
    public string BadgeMode { get; set; } = "highest";
}

/// <summary>What the server stored.</summary>
public class BadgeModeResponse
{
    [JsonPropertyName("badge_mode")]
    public string? BadgeMode { get; set; }
}

/// <summary><c>POST /me/rating-visibility</c> (server migration 0034).</summary>
public class RatingVisibilityRequest
{
    [JsonPropertyName("show_rating")]
    public bool ShowRating { get; set; }
}

public class RatingVisibilityResponse
{
    [JsonPropertyName("show_rating")]
    public bool ShowRating { get; set; }
}

public class RatingChange
{
    [JsonPropertyName("user_id")]
    public string UserId { get; set; } = "";

    /// <summary>
    /// This player's score for the match: 1 won, 0 lost, 0.5 "nobody could tell".
    ///
    /// <para>Carried alongside the ratings because the ratings alone cannot tell the
    /// GUEST what happened to them. The host derives the verdict from the recording on
    /// their own disk; the guest has no recording, so without this their end-of-match
    /// card could only say "no result" even when they had won. Null on a backend that
    /// predates it, which reads as unknown.</para>
    /// </summary>
    [JsonPropertyName("result")]
    public double? Result { get; set; }

    [JsonPropertyName("rating_before")]
    public double? RatingBefore { get; set; }

    [JsonPropertyName("rating_after")]
    public double? RatingAfter { get; set; }

    // ---- Rating v3 (design 55j) ----

    [JsonPropertyName("rd_before")]
    public double? RdBefore { get; set; }

    [JsonPropertyName("rd_after")]
    public double? RdAfter { get; set; }

    /// <summary>Rated matches toward placement, including this one (capped at the requirement).</summary>
    [JsonPropertyName("placement_played")]
    public int? PlacementPlayed { get; set; }

    [JsonPropertyName("placement_required")]
    public int? PlacementRequired { get; set; }

    /// <summary>This match finished the player's placement.</summary>
    [JsonPropertyName("placement_completed")]
    public bool? PlacementCompleted { get; set; }

    /// <summary>The rank he enters the table at, when placement just finished.</summary>
    [JsonPropertyName("entered_rank")]
    public int? EnteredRank { get; set; }

    /// <summary>His side's chance of winning, 1-99, from the ratings before the match (migration
    /// 0035) — what the result card explains the points with. Sent to its owner only, and never
    /// while another participant's rating is hidden; null from an older server or match.</summary>
    [JsonPropertyName("win_expected")]
    public int? WinExpected { get; set; }
}

/// <summary>
/// Everything the community strip needs, from <c>GET /stats/community</c>.
///
/// <para>One endpoint for two cards on purpose: they appear on the same click, and the
/// request budget is per IP — shared by everyone behind the same Radmin network — so two
/// routes would cost exactly twice as much for nothing. Every field is optional in
/// practice: a backend that predates this answers 404 and both cards simply stay hidden.
/// </para>
/// </summary>
/// <summary>
/// One civilization's record in one mod at one VERSION — a row of <c>GET /stats/civs</c>.
///
/// <para>The version matters and is why this is not grouped by mod alone: a balance figure that
/// averages 1.2.0e with 1.2.0f stops meaning anything at exactly the moment a modder changes
/// something, which is the moment it exists for.</para>
/// </summary>
public class CivStatEntry
{
    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    /// <summary>The mod's combined fingerprint — the exact build these matches were played on.</summary>
    [JsonPropertyName("mod_version")]
    public string ModVersion { get; set; } = "";

    [JsonPropertyName("civ")]
    public string Civ { get; set; } = "";

    /// <summary>Matches it was played in, INCLUDING the ones whose outcome could not be read.</summary>
    [JsonPropertyName("played")]
    public int Played { get; set; }

    [JsonPropertyName("wins")]
    public int Wins { get; set; }

    [JsonPropertyName("losses")]
    public int Losses { get; set; }

    /// <summary>Mean match length in seconds, or null when the server did not say.</summary>
    [JsonPropertyName("avg_seconds")]
    public int? AvgSeconds { get; set; }
}

/// <summary><c>GET /stats/civs</c> — how each civilization is doing, per mod and version.</summary>
public class CivStatsResponse
{
    [JsonPropertyName("generated_at")]
    public string GeneratedAt { get; set; } = "";

    /// <summary>
    /// How many rated matches contributed a civilization at all. Printed above the table: with
    /// civilizations only reported from one build onwards, a near-zero here is the honest state
    /// for a while and a blank table would read as broken instead of as new.
    /// </summary>
    /// <summary>Rated 1v1s of this mod, all time — the denominator for the figure below, on
    /// exactly the same terms. Nullable: an older backend sends only the numerator, and the
    /// launcher then states it without a fraction rather than pairing it with a count from
    /// another endpoint measured over another window.</summary>
    [JsonPropertyName("rated_matches")]
    public int? RatedMatches { get; set; }

    /// <summary>Which ladder these rows are about: <c>default</c> or <c>team</c>. Null on an
    /// older backend, which only ever counted 1v1 here.</summary>
    [JsonPropertyName("mode")]
    public string? Mode { get; set; }

    /// <summary>Which mod this payload was asked for. Null means every mod.</summary>
    [JsonPropertyName("mod")]
    public string? Mod { get; set; }

    [JsonPropertyName("rated_matches_with_civ")]
    public int RatedMatchesWithCiv { get; set; }

    [JsonPropertyName("civs")]
    public List<CivStatEntry> Civs { get; set; } = new();
}

/// <summary>One card, and how many people carry it for that civilization.</summary>
public class DeckCardEntry
{
    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    [JsonPropertyName("civ")]
    public string Civ { get; set; } = "";

    /// <summary>
    /// The card's INTERNAL name, not its display name. The server stores it that way because
    /// the id space is per mod; naming it for the reader is this side's job, through
    /// <c>CardNameResolver</c>, which falls back to this string when it cannot.
    /// </summary>
    [JsonPropertyName("card")]
    public string Card { get; set; } = "";

    [JsonPropertyName("players")]
    public int Players { get; set; }
}

/// <summary>
/// The community card table. Null on any backend without <c>/stats/decks</c>, which the tab
/// reads as "not landed yet" and hides — never as a community that carries nothing.
/// </summary>
public class DeckStatsResponse
{
    [JsonPropertyName("generated_at")]
    public string GeneratedAt { get; set; } = "";

    /// <summary>
    /// How many people have contributed decks at all. Printed above the table: this is
    /// opt-in, so a small number here is the honest state rather than a broken feature, and
    /// it is what stops a table built from three players reading as the community's taste.
    /// </summary>
    [JsonPropertyName("contributors")]
    public int Contributors { get; set; }

    /// <summary>Which mod this payload was asked for, echoed back. Null means every mod,
    /// which is what an older backend always answers.</summary>
    [JsonPropertyName("mod")]
    public string? Mod { get; set; }

    [JsonPropertyName("cards")]
    public List<DeckCardEntry> Cards { get; set; } = new();
}

/// <summary>One civilization's cards, as this machine reports them.</summary>
public class DeckUploadEntry
{
    [JsonPropertyName("civ")]
    public string Civ { get; set; } = "";

    [JsonPropertyName("cards")]
    public List<string> Cards { get; set; } = new();
}

/// <summary>
/// A player contributing their own decks. Sent only while
/// <c>LauncherConfig.ShareDeckStats</c> is on; see that property for what this does and does
/// not carry.
/// </summary>
public class DeckUploadRequest
{
    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    [JsonPropertyName("decks")]
    public List<DeckUploadEntry> Decks { get; set; } = new();
}

/// <summary>
/// One civilization against another, in rated 1v1s.
///
/// <para>The record is from <see cref="CivA"/>'s side — the server lists each pair once, under
/// the alphabetically first of the two, so a table that wants to show it the other way round has
/// to swap the record as well as the names.</para>
/// </summary>
public class MatchupEntry
{
    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    /// <summary>The exact build, so two versions of a mod are never averaged together.</summary>
    [JsonPropertyName("mod_version")]
    public string ModVersion { get; set; } = "";

    [JsonPropertyName("civ_a")]
    public string CivA { get; set; } = "";

    [JsonPropertyName("civ_b")]
    public string CivB { get; set; } = "";

    /// <summary>Every match between the two, draws included.</summary>
    [JsonPropertyName("played")]
    public int Played { get; set; }

    [JsonPropertyName("wins_a")]
    public int WinsA { get; set; }

    [JsonPropertyName("losses_a")]
    public int LossesA { get; set; }
}

/// <summary>
/// The matchup table. Null on any backend that does not serve <c>/stats/matchups</c> yet, which
/// the tab reads as "this feature has not landed" and hides — never as an empty league.
/// </summary>
public class MatchupsResponse
{
    [JsonPropertyName("generated_at")]
    public string GeneratedAt { get; set; } = "";

    /// <summary>Which ladder these pairs came from: <c>default</c> or <c>team</c>. Null on a
    /// backend that predates the distinction, which only ever served 1v1.</summary>
    [JsonPropertyName("mode")]
    public string? Mode { get; set; }

    [JsonPropertyName("matchups")]
    public List<MatchupEntry> Matchups { get; set; } = new();

    /// <summary>
    /// Civilizations played TOGETHER, on the same side.
    ///
    /// <para>Only ever populated in team mode: in a 1v1 nobody has an ally. Deliberately the same
    /// row shape as the opposing pairs, because "played with" and "played against" are only
    /// comparable if they are counted the same way.</para>
    /// </summary>
    [JsonPropertyName("allies")]
    public List<MatchupEntry>? Allies { get; set; }
}

/// <summary>
/// The mods the server has matches for.
///
/// <para>This is what lets a newly catalogued mod appear in the statistics picker without a line
/// of code: the answer is whatever <c>matches.mod_id</c> holds, so a mod starts being offered the
/// moment somebody plays one game of it, installed here or not.</para>
/// </summary>
public class StatsModsResponse
{
    [JsonPropertyName("generated_at")]
    public string GeneratedAt { get; set; } = "";

    [JsonPropertyName("window_days")]
    public int WindowDays { get; set; }

    [JsonPropertyName("mods")]
    public List<StatsModEntry> Mods { get; set; } = new();
}

public class StatsModEntry
{
    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    [JsonPropertyName("matches")]
    public int Matches { get; set; }

    [JsonPropertyName("rated")]
    public int Rated { get; set; }

    /// <summary>How many of them were team games. Zero means the 1v1/Teams switch would only
    /// ever lead to an empty page for this mod, so it is not offered at all.</summary>
    [JsonPropertyName("team")]
    public int Team { get; set; }
}

public class CommunityStats
{
    [JsonPropertyName("generated_at")]
    public string GeneratedAt { get; set; } = "";

    /// <summary>Decided games the server required before ranking anyone.</summary>
    [JsonPropertyName("min_decided")]
    public int MinDecided { get; set; }

    [JsonPropertyName("leaderboard")]
    public List<LeaderboardRow> Leaderboard { get; set; } = new();

    /// <summary>
    /// The TEAM ladder — 2v2 and 3v3 share it, and it is separate from the 1v1 one above.
    ///
    /// <para><b>Nullable, and the null is the point.</b> A backend that predates the team
    /// ladder simply omits the field, and that is "this server has no team ladder", not "the
    /// team ladder is empty" — the same distinction <see cref="Totals"/> makes, and for the
    /// same reason: drawing an empty table under a live heading reports something false.</para>
    /// </summary>
    [JsonPropertyName("leaderboard_team")]
    public List<LeaderboardRow>? LeaderboardTeam { get; set; }

    /// <summary>
    /// How many players are on each ladder in total, which is NOT the length of the lists
    /// above: those are capped at the page size, so once the league passes 50 the list
    /// length would quietly start reporting the page as the size of the league.
    ///
    /// <para>Read by the profile's "rank N of M". 0 on a backend that predates the fields,
    /// and the profile then shows the rank alone rather than inventing a denominator.</para>
    /// </summary>
    [JsonPropertyName("ranked_players")]
    public int RankedPlayers { get; set; }

    [JsonPropertyName("ranked_players_team")]
    public int RankedPlayersTeam { get; set; }

    /// <summary>Placed players hidden from the table for inactivity (2026-11-18), and after how
    /// many days. Null from a server that still lists them with the INACTIVE tag.</summary>
    [JsonPropertyName("inactive_hidden")] public int? InactiveHidden { get; set; }
    [JsonPropertyName("inactive_hidden_team")] public int? InactiveHiddenTeam { get; set; }
    [JsonPropertyName("inactive_days")] public int? InactiveDays { get; set; }
    [JsonPropertyName("inactive_days_team")] public int? InactiveDaysTeam { get; set; }

    [JsonPropertyName("activity")]
    public ActivityBuckets? Activity { get; set; }

    /// <summary>How much has been going on lately. Null on a backend that predates the
    /// field, and the card is then not drawn at all — never zeroes, which would report a
    /// dead community rather than an unanswered question.</summary>
    /// <summary>Which mod this payload was asked for, echoed back. Null means every mod,
    /// which is what an older backend always answers and what this endpoint did before the
    /// page grew a mod scope.</summary>
    [JsonPropertyName("mod")]
    public string? Mod { get; set; }

    /// <summary>Which ladder: <c>default</c> or <c>team</c>. Null on an older backend, which
    /// counted both together without saying so.</summary>
    [JsonPropertyName("mode")]
    public string? Mode { get; set; }

    [JsonPropertyName("totals")]
    public CommunityTotals? Totals { get; set; }

    /// <summary>The last few matches ANYONE played. Empty on an older backend, and the
    /// card then falls back to the viewer's own history exactly as before.</summary>
    [JsonPropertyName("recent_matches")]
    public List<CommunityMatch> RecentMatches { get; set; } = new();


    // ---- Rating v3 (design 55a-55c, 55l) ----

    /// <summary>Rated matches each ladder needs before a player is ranked. Null = older backend.</summary>
    [JsonPropertyName("placement_required")]
    public PlacementRequirement? PlacementRequired { get; set; }

    /// <summary>The players still being placed, listed after the ranked rows of the same table.
    /// Null on an older backend, which ranked them alongside everybody else.</summary>
    [JsonPropertyName("leaderboard_placement")]
    public List<PlacementRow>? LeaderboardPlacement { get; set; }

    [JsonPropertyName("leaderboard_team_placement")]
    public List<PlacementRow>? LeaderboardTeamPlacement { get; set; }

    [JsonPropertyName("placement_players")]
    public int? PlacementPlayers { get; set; }

    [JsonPropertyName("placement_players_team")]
    public int? PlacementPlayersTeam { get; set; }

    /// <summary>This month so far and the previous one. Null = not available.</summary>
    [JsonPropertyName("monthly_highlights")]
    public MonthlyHighlights? MonthlyHighlights { get; set; }
}

/// <summary>
/// The community's recent numbers.
///
/// <para>Each window travels WITH its figure rather than being assumed here: the server
/// owns how far back it looked, and a card that hardcoded "30 days" would start lying the
/// day that constant changed.</para>
/// </summary>
/// <summary>One map and how many matches were played on it.</summary>
public class MapCount
{
    [JsonPropertyName("map")]
    public string Map { get; set; } = "";

    [JsonPropertyName("matches")]
    public int Matches { get; set; }
}

/// <summary>One team format, named by how many people were in it.</summary>
public class FormatCount
{
    /// <summary>Participants in the match: 4 is a 2v2, 6 a 3v3.</summary>
    [JsonPropertyName("players")]
    public int Players { get; set; }

    [JsonPropertyName("matches")]
    public int Matches { get; set; }
}

/// <summary>One day of the activity window, and how many matches it held.</summary>
public class DayCount
{
    /// <summary>ISO date, server-side and UTC.</summary>
    [JsonPropertyName("day")]
    public string Day { get; set; } = "";

    [JsonPropertyName("matches")]
    public int Matches { get; set; }
}

public class CommunityTotals
{
    /// <summary>Days behind <see cref="Matches"/>.</summary>
    [JsonPropertyName("window_days")]
    public int WindowDays { get; set; }

    /// <summary>
    /// Matches reported inside that window — ALL of them, rated or not.
    ///
    /// <para>This is not the count of rated games and never was: the server's query carries no
    /// <c>rated</c> predicate. The launcher printed it under the words "rated matches" for one
    /// build, which is the reason <see cref="Rated"/> exists.</para>
    /// </summary>
    [JsonPropertyName("matches")]
    public int Matches { get; set; }

    /// <summary>
    /// The subset of <see cref="Matches"/> that actually moved a rating.
    ///
    /// <para>Nullable, like every field added to this payload: an older backend does not send
    /// it and the launcher then says "N matches" without claiming how many counted, rather
    /// than printing a zero it cannot support.</para>
    /// </summary>
    [JsonPropertyName("rated")]
    public int? Rated { get; set; }

    /// <summary>Why most of the rest did not count, and how many that reason covers. One
    /// reason is worth more than a number: "16 did not count" invites a bug report, "16 did
    /// not count, mostly no_decided_result" is something somebody can act on.</summary>
    [JsonPropertyName("unrated_top_reason")]
    public string? UnratedTopReason { get; set; }

    [JsonPropertyName("unrated_top_reason_matches")]
    public int? UnratedTopReasonMatches { get; set; }

    /// <summary>The window day by day, only the days that had matches. A community this size
    /// cannot see a trend in one total.</summary>
    [JsonPropertyName("matches_per_day")]
    public List<DayCount>? MatchesPerDay { get; set; }

    /// <summary>
    /// How the team games split between 2v2 and 3v3, as participant counts.
    ///
    /// <para>Empty outside team mode, where the question does not arise. Nothing stores a format:
    /// the server derives it by counting participants per match, so a row of four is a 2v2 and a
    /// row of six a 3v3. An eight-player match never carries the team rating mode at all, because
    /// the server refuses to rate it, so 4v4 cannot appear here.</para>
    /// </summary>
    [JsonPropertyName("team_formats")]
    public List<FormatCount>? TeamFormats { get; set; }

    /// <summary>Days behind <see cref="Players"/> — shorter than the match window, since
    /// this answers "is anyone around" rather than "when do people play".</summary>
    [JsonPropertyName("players_window_days")]
    public int PlayersWindowDays { get; set; }

    /// <summary>Players seen inside that shorter window.</summary>
    [JsonPropertyName("players")]
    public int Players { get; set; }

    /// <summary>
    /// The most-played maps with their match counts, newest server only.
    ///
    /// <para><b>Null on any backend that does not send it</b>, which every deployed one does
    /// today — and the UI hides the whole card rather than drawing an empty one. That is the
    /// same degradation every field added here follows: a card of zeroes reads as a bug, an
    /// absent card reads as a feature that has not arrived.</para>
    /// </summary>
    [JsonPropertyName("top_maps")]
    public List<MapCount>? TopMaps { get; set; }

    /// <summary>The most-played map, or null when no match in the window named one.
    /// Null and not "" — the row is drawn only when there is a map to name.</summary>
    [JsonPropertyName("top_map")]
    public string? TopMap { get; set; }

    [JsonPropertyName("top_map_matches")]
    public int TopMapMatches { get; set; }
}

/// <summary>
/// One finished match, from anyone — the community's activity rather than the viewer's.
///
/// <para>Carries the same <see cref="MatchHistoryParticipant"/> list the History rows do,
/// assembled by the same helper on the server, so "who played and who won" is read one way
/// on this side too.</para>
/// </summary>
public class CommunityMatch
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("mod_id")]
    public string ModId { get; set; } = "";

    [JsonPropertyName("map_name")]
    public string? MapName { get; set; }

    // No map_pool here on purpose: a community row's line 2 already carries the mod, the map and
    // the length, and it trims from the right — another segment would push out one that says
    // more. The pool is stored, and read from the history row, which has room for it.

    [JsonPropertyName("duration_seconds")]
    public int DurationSeconds { get; set; }

    /// <summary>When the server RECORDED it, not when the client says it started — the
    /// one of the two timestamps that cannot be moved by a wrong clock.</summary>
    [JsonPropertyName("reported_at")]
    public string ReportedAt { get; set; } = "";

    /// <summary>
    /// Whether the ROOM this was played in was a competitive one — which is a different
    /// question from whether it scored. A competitive match can end unrated because nobody
    /// could read a recording, and <see cref="Rated"/> beside it is what answers that.
    ///
    /// <para><b>Null means we don't know, and must never read as "casual".</b> It is joined
    /// from <c>lobbies</c> (the flag lives there so a client can never claim it), and a match
    /// whose lobby row is gone — or a backend that predates the field — yields nothing.</para>
    /// </summary>
    [JsonPropertyName("competitive")]
    public bool? Competitive { get; set; }

    /// <summary>Whether the server scored it. Same three-state rule as the history row's:
    /// null is "we don't know", not "it counted".</summary>
    [JsonPropertyName("rated")]
    public bool? Rated { get; set; }

    [JsonPropertyName("unrated_reason")]
    public string? UnratedReason { get; set; }

    /// <summary>
    /// The bracket this game was played for, or null for an ordinary match — the same shape
    /// the History row carries. Null as well from a server older than the field, which is why
    /// a row without it simply reads as it always did.
    /// </summary>
    [JsonPropertyName("tournament")]
    public MatchTournamentRef? Tournament { get; set; }

    [JsonPropertyName("participants")]
    public List<MatchHistoryParticipant> Participants { get; set; } = new();

    /// <summary>
    /// Whether the competitive recording of this match is in the bucket and still inside its
    /// year (server-side <c>replayView</c>). Null on a backend older than the field, which
    /// draws no button at all.
    /// </summary>
    [JsonPropertyName("has_replay")]
    public bool? HasReplay { get; set; }

    /// <summary>
    /// When the recording expires (UTC, ISO 8601), or null when nothing was ever uploaded.
    /// <see cref="HasReplay"/> false with a date here is how a match reads "expired" rather
    /// than "never recorded" — see <c>ReplayBrowse.Decide</c>.
    /// </summary>
    [JsonPropertyName("replay_expires_at")]
    public string? ReplayExpiresAt { get; set; }

    /// <summary>The recording's size in bytes, for the button's tooltip; null when unknown.</summary>
    [JsonPropertyName("replay_size_bytes")]
    public long? ReplaySizeBytes { get; set; }
}

/// <summary>
/// One page of <c>GET /matches</c>: every community match, newest first, behind a keyset
/// cursor (Ranking › Matches, handoff 63).
/// </summary>
public class MatchBrowsePage
{
    [JsonPropertyName("items")]
    public List<CommunityMatch> Items { get; set; } = new();

    /// <summary>Opaque; handed back verbatim for the next page. Null on the last one.</summary>
    [JsonPropertyName("next_cursor")]
    public string? NextCursor { get; set; }

    /// <summary>How many matches the whole list holds; sent on the FIRST page only.</summary>
    [JsonPropertyName("total")]
    public int? Total { get; set; }

    /// <summary>
    /// The filters this server applies beyond the search, the replay chip and the mod
    /// (<c>sort</c>, <c>days</c>, <c>kind</c>, <c>decided</c>). Null from an older server, which
    /// would ignore those parameters and answer with the whole list — so the view hides them.
    /// </summary>
    [JsonPropertyName("filters")]
    public List<string>? Filters { get; set; }
}

/// <summary>One row of the ladder.</summary>
public class LeaderboardRow
{
    /// <summary>
    /// Position, decided by the server's own ordering.
    ///
    /// <para>Never recomputed here. If the launcher renumbered after filtering its copy,
    /// the fourth player would be shown as the third, and two people looking at the same
    /// table would read different numbers.</para>
    /// </summary>
    [JsonPropertyName("rank")]
    public int Rank { get; set; }

    [JsonPropertyName("user_id")]
    public string UserId { get; set; } = "";

    [JsonPropertyName("discord_username")]
    public string DiscordUsername { get; set; } = "";

    [JsonPropertyName("display_name")]
    public string DisplayName { get; set; } = "";

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }

    [JsonPropertyName("rating")]
    public double Rating { get; set; }

    [JsonPropertyName("rd")]
    public double Rd { get; set; }

    [JsonPropertyName("games_played")]
    public int GamesPlayed { get; set; }

    /// <summary>Decided wins and losses of this mode, all time — what older launchers read.
    /// The table no longer prints a record: the player's own is on the Profile's mode cards.</summary>
    [JsonPropertyName("wins")]
    public int Wins { get; set; }

    [JsonPropertyName("losses")]
    public int Losses { get; set; }

    /// <summary>
    /// The civilizations this player has picked most, up to three, most played first — over
    /// every rated match of this ladder's mode, not the 30-day window: with the civilization
    /// only reported since 1.0.14 a window would leave the column empty for months.
    ///
    /// <para>Null when the backend predates the field, and the column is then not drawn at
    /// all; an empty list means the server looked and found nothing, which draws an empty
    /// cell under a heading that exists. The two are different claims.</para>
    /// </summary>
    [JsonPropertyName("top_civs")]
    public List<PlayerTopCiv>? TopCivs { get; set; }

    /// <summary>
    /// The player's place on the OTHER ladder (design handoff 51a), so a badge's tooltip can
    /// name the other badge: a 1v1 row carries its team position, a team row its 1v1 one. Null
    /// when the server did not say.
    /// </summary>
    [JsonPropertyName("ladder_rank_team")]
    public int? LadderRankTeam { get; set; }

    [JsonPropertyName("ladder_rank")]
    public int? LadderRank { get; set; }

    /// <summary>
    /// The highest rating this player has held on this ladder since finishing placement — the
    /// table's PEAK column. Null until placement is over, and null from a server that does not
    /// send it yet: the column is then not drawn at all (<c>CommunityStatsView.ShowsRatingPeak</c>),
    /// never filled with a number nobody earned.
    ///
    /// <para><b>Contract proposed to the lobby backend (2026-10-28):</b> every row of
    /// <c>leaderboard</c> and <c>leaderboard_team</c> in <c>GET /stats/community</c> carries
    /// <c>rating_peak</c> and <c>rating_peak_at</c>, computed by the same rule as the profile
    /// standing's <c>peakAndLow</c> (ratings after the N-th rated match of the mode, plus the
    /// refunds since then), never under <c>rating</c>, for the whole page in one query. The table's
    /// PEAK and the Profile's "Peak" then always agree.</para>
    /// </summary>
    [JsonPropertyName("rating_peak")]
    public double? RatingPeak { get; set; }

    /// <summary>When <see cref="RatingPeak"/> was first reached (ISO 8601), or null.</summary>
    [JsonPropertyName("rating_peak_at")]
    public string? RatingPeakAt { get; set; }

    // ---- Rating v3 (design 55a) ----

    /// <summary>Decided RATED matches of this ladder.</summary>
    [JsonPropertyName("rated_wins")]
    public int? RatedWins { get; set; }

    [JsonPropertyName("rated_losses")]
    public int? RatedLosses { get; set; }

    /// <summary>Thirty days without a rated match on this ladder. He keeps his place.</summary>
    [JsonPropertyName("inactive")]
    public bool? Inactive { get; set; }

    [JsonPropertyName("last_rated_at")]
    public string? LastRatedAt { get; set; }

    /// <summary>Wins in a row right now on this ladder (design 55a: the 🔥 pill from 3). 0 after a
    /// loss or fourteen days without a rated match; absent (0) on an older backend.</summary>
    [JsonPropertyName("streak")]
    public int Streak { get; set; }
}

/// <summary>One of a player's most-played civilizations, as the ladder reports it.</summary>
public class PlayerTopCiv
{
    /// <summary>The mod's own display name for the civilization — the same string the match
    /// report carried, so it keys the flag the way the statistics tables do.</summary>
    [JsonPropertyName("civ")]
    public string Civ { get; set; } = "";

    [JsonPropertyName("played")]
    public int Played { get; set; }
}

/// <summary>
/// When rooms get opened, bucketed by hour.
///
/// <para>The buckets are in the timezone the payload names, which is UTC — the server has
/// no idea where a given player lives. <c>CommunityStatsView.ToLocalHours</c> is what turns
/// them into the viewer's own day. And the source is rooms OPENED, not matches played, so
/// the card's wording has to say that.</para>
/// </summary>
public class ActivityBuckets
{
    [JsonPropertyName("source")]
    public string Source { get; set; } = "";

    [JsonPropertyName("window_days")]
    public int WindowDays { get; set; }

    [JsonPropertyName("timezone")]
    public string Timezone { get; set; } = "UTC";

    /// <summary>Rooms in the whole window. The card hides itself when this is too small
    /// to call anything a peak — see <c>CommunityStatsView.MinSampleRooms</c>.</summary>
    [JsonPropertyName("total")]
    public int Total { get; set; }

    [JsonPropertyName("hours")]
    public List<ActivityHour> Hours { get; set; } = new();
}

public class ActivityHour
{
    [JsonPropertyName("hour")]
    public int Hour { get; set; }

    [JsonPropertyName("count")]
    public int Count { get; set; }
}

/// <summary>
/// Result of <c>POST /replays/upload-url</c>. <see cref="UploadUrl"/> is an absolute,
/// presigned https URL on the storage bucket; anything else (the old backend answered a
/// relative path on itself) is refused by <see cref="Services.Multiplayer.ReplayUploadService"/>.
/// </summary>
public class ReplayUploadHandle
{
    [JsonPropertyName("upload_url")]
    public string UploadUrl { get; set; } = "";

    [JsonPropertyName("method")]
    public string Method { get; set; } = "PUT";

    [JsonPropertyName("max_bytes")]
    public long MaxBytes { get; set; }

    [JsonPropertyName("expires_in")]
    public int ExpiresInSeconds { get; set; }
}

/// <summary>Result of <c>POST /replays/confirm</c>.</summary>
public class ReplayConfirmResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; set; }

    [JsonPropertyName("size_bytes")]
    public long SizeBytes { get; set; }
}

/// <summary>
/// Result of <c>GET /matches/{id}/replay-url</c>: a presigned GET on the storage bucket, valid
/// for <see cref="ExpiresInSeconds"/>, and the name the server suggests saving it under.
/// </summary>
public class ReplayDownloadLink
{
    [JsonPropertyName("url")]
    public string Url { get; set; } = "";

    [JsonPropertyName("expires_in")]
    public int ExpiresInSeconds { get; set; }

    [JsonPropertyName("file_name")]
    public string FileName { get; set; } = "";

    [JsonPropertyName("size_bytes")]
    public long SizeBytes { get; set; }
}

/// <summary>One chat line as broadcast over the room WebSocket.</summary>
public class WsChatLine
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("userId")]
    public string UserId { get; set; } = "";

    [JsonPropertyName("login")]
    public string Login { get; set; } = "";

    [JsonPropertyName("body")]
    public string Body { get; set; } = "";

    /// <summary>Milliseconds since the Unix epoch.</summary>
    [JsonPropertyName("at")]
    public long AtMs { get; set; }

    /// <summary>The message it answers; null for none, and from an older server.</summary>
    [JsonPropertyName("reply")]
    public WsChatReply? Reply { get; set; }
}

/// <summary>What an answer quotes, written by the server from the line it kept.</summary>
public class WsChatReply
{
    [JsonPropertyName("id")] public string? Id { get; set; }
    [JsonPropertyName("userId")] public string? UserId { get; set; }
    [JsonPropertyName("login")] public string? Login { get; set; }
    [JsonPropertyName("body")] public string? Body { get; set; }
}

/// <summary>Per-member entry inside <see cref="WsRoomState.Members"/>.</summary>
public class WsRoomMemberFlags
{
    [JsonPropertyName("ready")]
    public bool Ready { get; set; }

    /// <summary>Display login (Discord username) at the time the member
    /// joined. Empty when the server didn't have it cached (rare; only
    /// legacy lobbies that pre-date the member-with-login schema). The
    /// JSON key stays the generic "login" so the room WS protocol is
    /// provider-agnostic.</summary>
    [JsonPropertyName("login")]
    public string Login { get; set; } = "";

    /// <summary>The member's Radmin VPN IP (26.x.x.x), reported via
    /// <c>set_radmin_ip</c> once they're actually on the VPN. Lets every peer
    /// ICMP-ping every other peer for the in-game per-player ping column. Null
    /// until reported. camelCase JSON key — it rides inside the room-state
    /// member object alongside ready/login (which are also bare names), unlike
    /// the snake_case top-level frames.</summary>
    [JsonPropertyName("radminIp")]
    public string? RadminIp { get; set; }

    /// <summary>The member's AoE3 profile name, reported via <c>set_ingame_name</c>. It is what
    /// joins a slot in the recording to a Discord account, which is what lets a team game be
    /// stored with real teams. Null until reported, and null from a backend that predates it —
    /// the team map then refuses and the match is reported with no teams, as it always was.
    /// camelCase key, riding inside the room-state member object like the two above.</summary>
    [JsonPropertyName("ingameName")]
    public string? InGameName { get; set; }

    /// <summary>Whether the member's game enters the LAN game by itself (<c>set_lan_auto</c>).
    /// Null until announced and from a backend that predates it: then the roster shows no mark.</summary>
    [JsonPropertyName("lanAuto")]
    public bool? LanAuto { get; set; }

    /// <summary>Whether that game also puts the member on his own team (<c>set_lan_auto</c> with
    /// <c>team</c>). Null until announced, and from a launcher whose helper does not know how: the
    /// room then reminds the player to pick it by hand.</summary>
    [JsonPropertyName("lanTeam")]
    public bool? LanTeam { get; set; }

    /// <summary>The member's launcher takes the frames of design 162, so he can be asked to swap
    /// teams and the room can change around him. Absent from an older launcher.</summary>
    [JsonPropertyName("room_edit")]
    public bool? RoomEdit { get; set; }

    /// <summary>The member's Discord avatar URL, so the roster can paint their real
    /// photo. Null for legacy rooms that don't send it → the roster falls back to a
    /// monogram. camelCase key, rides inside the room-state member object.</summary>
    [JsonPropertyName("avatarUrl")]
    public string? AvatarUrl { get; set; }

    /// <summary>
    /// The member's Glicko rating and deviation, read on join so the roster can show
    /// everyone's ELO — asking <c>/matches/elo</c> once per player would not fit in
    /// 20 requests a minute shared across everyone behind the same Radmin NAT.
    ///
    /// <para><b>Nullable on purpose, both of them.</b> A plain <c>double</c> would
    /// arrive as 0.0 from a backend that doesn't send these, which is indistinguishable
    /// from a real value. Null means the server said nothing, and the roster then shows
    /// nothing — the server also leaves them out for a player with no rating row, so the
    /// 1500 it hands new players never travels and can never be painted as earned.</para>
    ///
    /// <para><see cref="Rd"/> matters as much as the rating: it is what decides whether
    /// the number means anything yet. See <c>RatingDisplay.ShouldShow</c>.</para>
    /// </summary>
    [JsonPropertyName("rating")]
    public double? Rating { get; set; }

    [JsonPropertyName("rd")]
    public double? Rd { get; set; }

    /// <summary>The member's 1v1 ladder position for the roster's rank badge. Same contract as
    /// <see cref="LobbyHost.LadderRank"/>: 0 = Discovery, null = unknown (no badge). camelCase,
    /// riding inside the room-state member object like its neighbours.</summary>
    [JsonPropertyName("ladderRank")]
    public int? LadderRank { get; set; }

    // ---- The team ladder and the badge preference (design handoff 51) ----
    // Same contracts as their 1v1 neighbours: a position of 0 = Discovery, null = unknown (an
    // older server or a failed lookup — no badge, never Discovery). The preference is
    // "highest" | "1v1" | "team"; null reads as Highest (Services/Multiplayer/RankBadgeChoice).

    [JsonPropertyName("ladderRankTeam")]
    public int? LadderRankTeam { get; set; }

    [JsonPropertyName("ratingTeam")]
    public double? RatingTeam { get; set; }

    [JsonPropertyName("rdTeam")]
    public double? RdTeam { get; set; }

    [JsonPropertyName("badgeMode")]
    public string? BadgeMode { get; set; }


    // ---- Rating v3: placement and room teams (design 55g/55h) ----

    [JsonPropertyName("gamesPlayed")]
    public int? GamesPlayed { get; set; }

    [JsonPropertyName("gamesPlayedTeam")]
    public int? GamesPlayedTeam { get; set; }

    [JsonPropertyName("inPlacement")]
    public bool? InPlacement { get; set; }

    [JsonPropertyName("inPlacementTeam")]
    public bool? InPlacementTeam { get; set; }

    /// <summary>'player' | 'spectator'. Spectators never have a team.</summary>
    [JsonPropertyName("role")]
    public string? Role { get; set; }

    /// <summary>Team 1 or 2 in a 2v2/3v3 room; null while not picked.</summary>
    [JsonPropertyName("team")]
    public int? Team { get; set; }
}

/// <summary>Initial snapshot sent by the DO when our hello succeeds.</summary>
public class WsRoomState
{
    [JsonPropertyName("lobby_id")]
    public string LobbyId { get; set; } = "";

    [JsonPropertyName("host_user_id")]
    public string? HostUserId { get; set; }

    [JsonPropertyName("members")]
    public Dictionary<string, WsRoomMemberFlags> Members { get; set; } = new();

    [JsonPropertyName("chat")]
    public List<WsChatLine> Chat { get; set; } = new();

    /// <summary>The server takes answers in this chat. Absent from an older one: no "Reply".</summary>
    [JsonPropertyName("chat_reply")]
    public bool? ChatReply { get; set; }

    /// <summary>The room's win probability, from the server. Null on an older backend.</summary>
    [JsonPropertyName("odds")]
    public RoomOdds? Odds { get; set; }

    /// <summary>
    /// True in a TOURNAMENT room: the server seated every player on his entrant's side and
    /// refuses any change (<c>tournament_side_locked</c>). The team picker locks on THIS, never
    /// on merely being a tournament room — against a server older than the lock, sides are
    /// still chosen by hand, and a locked picker would leave the room unable to start.
    /// </summary>
    [JsonPropertyName("teams_locked")]
    public bool? TeamsLocked { get; set; }

    /// <summary>
    /// The room's Game Rules, sent with every room_state: how a member who reconnects, and a host
    /// promoted after the creator left, learn them. Null from an older server.
    /// </summary>
    [JsonPropertyName("game_rules")]
    public int? GameRules { get; set; }

    // ---- The rest of the room's shape (design 162), in the names room_settings_changed uses. Null
    // from an older server, where none of it can change while the room is open.

    /// <summary>The server takes the frames of design 162: shuffling, editing and swapping teams,
    /// and changing the room. Without it the window keeps the controls it had.</summary>
    [JsonPropertyName("room_edit")]
    public bool? RoomEdit { get; set; }

    /// <summary>And those of design 172: playing or observing without leaving the room.</summary>
    [JsonPropertyName("room_roles")]
    public bool? RoomRoles { get; set; }

    [JsonPropertyName("title")]
    public string? Title { get; set; }

    /// <summary>Every seat, the observers' included.</summary>
    [JsonPropertyName("max_players")]
    public int? MaxPlayers { get; set; }

    [JsonPropertyName("spectator_slots")]
    public int? SpectatorSlots { get; set; }

    [JsonPropertyName("competitive")]
    public bool? Competitive { get; set; }

    [JsonPropertyName("friends_only")]
    public bool? FriendsOnly { get; set; }

    [JsonPropertyName("is_private")]
    public bool? IsPrivate { get; set; }
}

/// <summary>
/// <c>room_settings_changed</c>: the host changed the room while everybody was inside. It carries the
/// whole shape, so nothing has to be worked out from <see cref="Changed"/>, which only says what the
/// chat and the notice should talk about.
/// </summary>
public class WsRoomSettings
{
    [JsonPropertyName("title")]
    public string Title { get; set; } = "";

    [JsonPropertyName("max_players")]
    public int MaxPlayers { get; set; }

    [JsonPropertyName("spectator_slots")]
    public int SpectatorSlots { get; set; }

    [JsonPropertyName("competitive")]
    public bool Competitive { get; set; }

    [JsonPropertyName("game_rules")]
    public int GameRules { get; set; }

    [JsonPropertyName("friends_only")]
    public bool FriendsOnly { get; set; }

    [JsonPropertyName("is_private")]
    public bool IsPrivate { get; set; }

    /// <summary>The request's own field names. Empty: nothing changed, and only whoever asked is told.</summary>
    [JsonPropertyName("changed")]
    public List<string> Changed { get; set; } = new();

    /// <summary>The kind, the seats or the rules changed: everybody has to say "ready" again.</summary>
    [JsonPropertyName("ready_cleared")]
    public bool ReadyCleared { get; set; }

    /// <summary>Every player's team after the change; null for one without a team.</summary>
    [JsonPropertyName("teams")]
    public Dictionary<string, int?>? Teams { get; set; }

    [JsonPropertyName("by")]
    public string? By { get; set; }
}

/// <summary><c>teams_set</c>: several teams changed at once, and why.</summary>
public class WsTeamsSet
{
    [JsonPropertyName("teams")]
    public Dictionary<string, int?> Teams { get; set; } = new();

    [JsonPropertyName("by")]
    public string? By { get; set; }

    /// <summary>"shuffle", "edit" or "swap".</summary>
    [JsonPropertyName("how")]
    public string? How { get; set; }

    /// <summary>Who <see cref="By"/> swapped with.</summary>
    [JsonPropertyName("with")]
    public string? With { get; set; }

    /// <summary>A shuffle that left the teams as they were: there was no fairer way.</summary>
    [JsonPropertyName("same")]
    public bool Same { get; set; }

    /// <summary>Team "1" and "2"'s chances, whole percents. Absent while anybody's rating is hidden.</summary>
    [JsonPropertyName("odds")]
    public Dictionary<string, int>? Odds { get; set; }
}

// (Pre-n2n: this file used to carry WsPeerEndpoint / WsPeerAnnounce /
//  WsPeerRelay DTOs the launcher serialised over the room WS to
//  coordinate STUN-based hole-punching with each peer. With n2n the
//  edges find each other through the supernode by community name —
//  there is no per-peer launcher-side signaling left to model.)

/// <summary>Standard error envelope returned by every endpoint on failure.</summary>
public class ApiErrorBody
{
    [JsonPropertyName("code")]
    public string Code { get; set; } = "";

    [JsonPropertyName("message")]
    public string Message { get; set; } = "";

    [JsonPropertyName("details")]
    public Dictionary<string, object?>? Details { get; set; }
}

// ---------------------------------------------------------------------------
// Tournaments and teams
// ---------------------------------------------------------------------------
//
// EVERY field below that the server might not send is NULLABLE, and that is the rule
// rather than caution: a launcher talking to a backend that predates this feature must be
// able to tell "the server said nothing" from "the server said zero". A card of zeroes
// reads as a bug; an absent card reads as a feature that has not arrived. Same reasoning
// as LobbyHost.Rd and CommunityStats.LeaderboardTeam above.
//
// A 404 from /tournaments means this server has no tournaments. That is a state to render,
// not an error to report.

/// <summary>One tournament as the public list shows it.</summary>
public class TournamentSummary
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("mod_id")]
    public string? ModId { get; set; }

    /// <summary>Who runs it, by name. Null against a server that predates the field.</summary>
    [JsonPropertyName("owner_name")]
    public string? OwnerName { get; set; }

    /// <summary>The most entrants this server takes. Null against one that predates 32 and 64.</summary>
    [JsonPropertyName("max_capacity")]
    public int? MaxCapacity { get; set; }

    /// <summary>Who created it. The client compares this with its own id to decide whether
    /// to show the owner controls — the server sends the IDENTITY and the client derives
    /// the verdict, exactly as it does with <c>room_state.host_user_id</c>.</summary>
    [JsonPropertyName("owner_user_id")]
    public string? OwnerUserId { get; set; }

    /// <summary>"1v1", "2v2" or "3v3".</summary>
    [JsonPropertyName("format")]
    public string? Format { get; set; }

    /// <summary>"solo", "registered", "adhoc" or "draft".</summary>
    [JsonPropertyName("team_source")]
    public string? TeamSource { get; set; }

    /// <summary>"open" or "approval".</summary>
    [JsonPropertyName("entry_mode")]
    public string? EntryMode { get; set; }

    /// <summary>draft / registration / ready / running / finished / cancelled / abandoned.
    /// Never re-derive this: the server owns it.</summary>
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    /// <summary>Places, counted in ENTRANTS. Eight slots of 3v3 is twenty-four people.</summary>
    [JsonPropertyName("capacity")]
    public int? Capacity { get; set; }

    [JsonPropertyName("confirmed_count")]
    public int? ConfirmedCount { get; set; }

    /// <summary>Everyone still holding a place, confirmed or waiting.</summary>
    [JsonPropertyName("entrant_count")]
    public int? EntrantCount { get; set; }

    /// <summary>
    /// How many are waiting on the owner's decision, in approval mode.
    ///
    /// <para>A separate count from <see cref="EntrantCount"/> and not derivable from it:
    /// that one lumps pending, confirmed and waitlisted together, so it cannot answer "does
    /// this tournament need something from me". Without this the only way to find out is to
    /// open every tournament you own.</para>
    /// </summary>
    [JsonPropertyName("pending_count")]
    public int? PendingCount { get; set; }

    /// <summary>
    /// How many players each entrant fields (1, 2 or 3). Null from a server older than the
    /// field — and that absence is also what tells the launcher the server would IGNORE a
    /// registered captain's choice of who plays, so the choice is only offered when present.
    /// </summary>
    [JsonPropertyName("roster_size")]
    public int? RosterSize { get; set; }

    /// <summary>Whether a game of it was played (2026-11-11). One with a game is never deleted.
    /// Null against a server that predates deleting, which then offers no Delete.</summary>
    [JsonPropertyName("has_games")]
    public bool? HasGames { get; set; }

    /// <summary>"public" or "private" (2026-11-13). Null from an older server, which had only
    /// public ones — read through <see cref="IsPrivate"/>.</summary>
    [JsonPropertyName("visibility")]
    public string? Visibility { get; set; }

    /// <summary>A private tournament's invite code. Sent only to its owner and co-organisers,
    /// and in the answer that creates it.</summary>
    [JsonPropertyName("invite_code")]
    public string? InviteCode { get; set; }

    [JsonIgnore]
    public bool IsPrivate => string.Equals(Visibility, "private", StringComparison.OrdinalIgnoreCase);

    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; set; }

    [JsonPropertyName("last_activity_at")]
    public string? LastActivityAt { get; set; }

    /// <summary>When its organiser means to start it, UTC (design 155). It starts nothing by itself.
    /// Null: no date, or a server that keeps none (<see cref="TournamentListResponse.Schedule"/>).</summary>
    [JsonPropertyName("starts_at")]
    public string? StartsAt { get; set; }

    /// <summary>When it ended, UTC. Null while it goes on and from an older server.</summary>
    [JsonPropertyName("finished_at")]
    public string? FinishedAt { get; set; }

    /// <summary>Who won it, on a row of the list. Null while it goes on and from an older server.</summary>
    [JsonPropertyName("winner_name")]
    public string? WinnerName { get; set; }
}

/// <summary>Answer to <c>GET /tournaments</c>. <c>Drafts</c> holds the caller's own
/// unopened tournaments, which the public list deliberately hides — without them the
/// person who just created one could not find it again.</summary>
/// <summary>A tournament the signed-in player has an entry in, and what it wants from them.</summary>
public class MyTournamentEntry
{
    [JsonPropertyName("tournament_id")]
    public string TournamentId { get; set; } = "";

    /// <summary>"play" (your match is ready), "join" (your rival opened the room), or null.</summary>
    [JsonPropertyName("alert")]
    public string? Alert { get; set; }

    /// <summary>The round of the match the alert is about (design 155). Null from an older server.</summary>
    [JsonPropertyName("round")]
    public int? Round { get; set; }

    /// <summary>How many rounds that bracket has, so the round can be named.</summary>
    [JsonPropertyName("rounds_total")]
    public int? RoundsTotal { get; set; }
}

public class TournamentListResponse
{
    /// <summary>Null against a server that predates it: the list then knows only the tournament on
    /// screen, and puts the rest under Other tournaments.</summary>
    [JsonPropertyName("my_entries")]
    public List<MyTournamentEntry>? MyEntries { get; set; }

    /// <summary>The most entrants this server takes. Null against one that predates 32 and 64.</summary>
    [JsonPropertyName("max_capacity")]
    public int? MaxCapacity { get; set; }

    [JsonPropertyName("tournaments")]
    public List<TournamentSummary>? Tournaments { get; set; }

    [JsonPropertyName("drafts")]
    public List<TournamentSummary>? Drafts { get; set; }

    /// <summary>
    /// The ended tournaments only the caller still sees (2026-11-11): their own cancelled ones
    /// with no game (for the week before the server deletes them) and old finished ones they
    /// took part in. Null against a server that predates it - which is also how the launcher
    /// knows that server cannot delete a tournament.
    /// </summary>
    [JsonPropertyName("mine")]
    public List<TournamentSummary>? Mine { get; set; }

    /// <summary>True when the server understands private tournaments and invite codes. Null from
    /// an older one, which would turn a private request into a public tournament in silence.</summary>
    [JsonPropertyName("private_tournaments")]
    public bool? PrivateTournaments { get; set; }

    /// <summary>True when the server answers the read-only room view, so Supervise may open it.</summary>
    [JsonPropertyName("live_view")]
    public bool? LiveView { get; set; }

    /// <summary>True when the owner may change a tournament's visibility and renew its code.</summary>
    [JsonPropertyName("visibility_editable")]
    public bool? VisibilityEditable { get; set; }

    /// <summary>True when the server keeps a tournament's date and note (design 155). An older one
    /// drops both without a word, so neither is offered there.</summary>
    [JsonPropertyName("schedule")]
    public bool? Schedule { get; set; }
}

/// <summary>What <c>GET /tournaments/by-code/:code</c> answers: the tournament a code opens.</summary>
public class TournamentByCode
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }
}

/// <summary>One side of a bracket match: a player in a 1v1, a whole team in a 3v3.</summary>
public class TournamentEntrant
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    /// <summary>"solo" or "team".</summary>
    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("display_name")]
    public string? DisplayName { get; set; }

    /// <summary>Who registered it, and the only person who may open its rooms.</summary>
    [JsonPropertyName("captain_user_id")]
    public string? CaptainUserId { get; set; }

    [JsonPropertyName("seed")]
    public int? Seed { get; set; }

    /// <summary>pending / confirmed / waitlist / rejected / withdrawn / disqualified.</summary>
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    /// <summary>The line-up FROZEN at registration. Not the team's current roster: a saved
    /// team can drop somebody the next day and the bracket still plays the people it
    /// accepted.</summary>
    [JsonPropertyName("member_ids")]
    public List<string>? MemberIds { get; set; }

    /// <summary>
    /// The same frozen line-up WITH names, for drawing it.
    ///
    /// <para>Ids answer "am I in this"; they cannot answer "who is in this". A bracket slot
    /// in a 3v3 holds a whole team, and a team name alone does not tell somebody whether
    /// they are playing in it, so the card shows the three people. That needs names.</para>
    ///
    /// <para>Nullable, like every tournament field: a backend older than this sends
    /// <c>member_ids</c> and nothing else, and the card then falls back to a count rather
    /// than to a row of empty pills.</para>
    /// </summary>
    [JsonPropertyName("members")]
    public List<TournamentEntrantMember>? Members { get; set; }

    /// <summary>The level he played at, once his run is over (2026-11-18); null from an older server.</summary>
    [JsonPropertyName("performance")]
    public EntrantPerformance? Performance { get; set; }
}

/// <summary>An entrant's tournament performance, or why it is hidden.</summary>
public class EntrantPerformance
{
    [JsonPropertyName("rating")] public int? Rating { get; set; }
    /// <summary>"above" / "below" when the score was perfect or zero (capped at the rivals' mean ± 400).</summary>
    [JsonPropertyName("capped")] public string? Capped { get; set; }
    [JsonPropertyName("games")] public int Games { get; set; }
    [JsonPropertyName("best_win")] public EntrantBestWin? BestWin { get; set; }
    /// <summary>"placement" / "private": a rival's hidden rating would come back through the figure.</summary>
    [JsonPropertyName("hidden")] public string? Hidden { get; set; }
}

public class EntrantBestWin
{
    [JsonPropertyName("name")] public string Name { get; set; } = "";
    [JsonPropertyName("rating")] public int Rating { get; set; }
}

/// <summary>One player of a frozen line-up, with the name to draw for them.</summary>
public class TournamentEntrantMember
{
    [JsonPropertyName("user_id")]
    public string UserId { get; set; } = "";

    [JsonPropertyName("display_name")]
    public string? DisplayName { get; set; }

    /// <summary>The Discord picture, a ready URL (2026-11-11). Null: the initial is drawn.</summary>
    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }

    /// <summary>Place on the 1v1 ladder, sent for a 1v1 tournament. Absent while being placed.</summary>
    [JsonPropertyName("ladder_rank")]
    public int? LadderRank { get; set; }

    /// <summary>Place on the team ladder, sent for a 2v2/3v3 tournament. Absent while being placed.</summary>
    [JsonPropertyName("ladder_rank_team")]
    public int? LadderRankTeam { get; set; }

    /// <summary>The ELO that goes with whichever place was sent: the badge is cut by it. Null from a
    /// server older than 2026-12-21.</summary>
    [JsonPropertyName("ladder_rating")]
    public double? LadderRating { get; set; }
}

/// <summary>The room currently bound to a bracket match, when there is one.</summary>
public class TournamentMatchLobby
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("host_user_id")]
    public string? HostUserId { get; set; }

    [JsonPropertyName("status")]
    public string? Status { get; set; }
}

/// <summary>One slot of the bracket.</summary>
public class TournamentMatch
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    /// <summary>1 is the first round.</summary>
    [JsonPropertyName("round")]
    public int Round { get; set; }

    /// <summary>0-based within the round.</summary>
    [JsonPropertyName("position")]
    public int Position { get; set; }

    [JsonPropertyName("entrant1_id")]
    public string? Entrant1Id { get; set; }

    [JsonPropertyName("entrant2_id")]
    public string? Entrant2Id { get; set; }

    [JsonPropertyName("winner_entrant_id")]
    public string? WinnerEntrantId { get; set; }

    /// <summary>pending / done / bye.</summary>
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    /// <summary>played / walkover / dq / bye. Null while pending — and the difference
    /// between "somebody won this" and "nobody played this".</summary>
    [JsonPropertyName("outcome")]
    public string? Outcome { get; set; }

    /// <summary>The match it was decided by, in the community's list. Null for a tie nobody played, and
    /// from a server older than the field.</summary>
    [JsonPropertyName("match_id")]
    public string? MatchId { get; set; }

    [JsonPropertyName("next_match_id")]
    public string? NextMatchId { get; set; }

    [JsonPropertyName("next_slot")]
    public int? NextSlot { get; set; }

    [JsonPropertyName("lobby")]
    public TournamentMatchLobby? Lobby { get; set; }

    /// <summary>
    /// Why a match that WAS played has not moved the bracket, or null. Null as well from a
    /// server older than the field.
    /// </summary>
    [JsonPropertyName("pending_report")]
    public TournamentPendingReport? PendingReport { get; set; }
}

/// <summary>
/// A played bracket match the server did not advance, and why.
/// </summary>
public class TournamentPendingReport
{
    /// <summary>
    /// <c>awaiting_confirmation</c> (a team result the other side has not confirmed yet),
    /// <c>teams_mismatch</c> (played with other sides than the bracket's), <c>undecided</c>
    /// (no readable result) or <c>lineups_do_not_match</c> (not the two line-ups).
    /// </summary>
    [JsonPropertyName("state")]
    public string? State { get; set; }

    [JsonPropertyName("match_id")]
    public string? MatchId { get; set; }
}

/// <summary>Answer to <c>GET /tournaments/{id}</c>.</summary>
public class TournamentDetail : TournamentSummary
{
    [JsonPropertyName("bracket_size")]
    public int? BracketSize { get; set; }

    /// <summary>Null until the bracket is drawn.</summary>
    [JsonPropertyName("rounds_total")]
    public int? RoundsTotal { get; set; }

    [JsonPropertyName("winner_entrant_id")]
    public string? WinnerEntrantId { get; set; }

    /// <summary>What the organiser tells the players, as they wrote it (design 155), or null.</summary>
    [JsonPropertyName("note")]
    public string? Note { get; set; }

    /// <summary>True when the players' places and ELO are those of the day it ended. One that
    /// finished before the server kept them carries today's, and must not claim otherwise.</summary>
    [JsonPropertyName("final_badges")]
    public bool? FinalBadges { get; set; }

    /// <summary>The organiser's Discord picture (2026-11-11), or null.</summary>
    [JsonPropertyName("owner_avatar_url")]
    public string? OwnerAvatarUrl { get; set; }

    /// <summary>
    /// Who else the owner lets run this tournament. Ids, for asking "may I".
    ///
    /// <para>NULL means the server predates co-organisers, which is not the same as an
    /// empty list meaning there are none — the distinction this whole section's header
    /// insists on. Detail only: the list payload does not carry it, so the "mine" tag on a
    /// list card stays the owner's, which is what that tag says.</para>
    /// </summary>
    [JsonPropertyName("manager_user_ids")]
    public List<string>? ManagerUserIds { get; set; }

    /// <summary>
    /// The same people WITH names, for drawing them. Ids cannot be drawn — the same pairing
    /// <see cref="TournamentEntrant.MemberIds"/> and <c>Members</c> make for a roster.
    /// </summary>
    [JsonPropertyName("managers")]
    public List<TournamentEntrantMember>? Managers { get; set; }

    [JsonPropertyName("entrants")]
    public List<TournamentEntrant>? Entrants { get; set; }

    [JsonPropertyName("matches")]
    public List<TournamentMatch>? Matches { get; set; }
}

/// <summary>Answer to <c>POST /tournaments/{id}/entrants</c>.</summary>
public class TournamentEntryResponse
{
    [JsonPropertyName("entrant_id")]
    public string? EntrantId { get; set; }

    /// <summary>"confirmed", "waitlist" or "pending". The EFFECTIVE value: the launcher
    /// must not work out for itself whether a place was free.</summary>
    [JsonPropertyName("status")]
    public string? Status { get; set; }

    [JsonPropertyName("roster_size")]
    public int? RosterSize { get; set; }

    /// <summary>Who was entered, as the server froze it. Null from an older server.</summary>
    [JsonPropertyName("members")]
    public List<string>? Members { get; set; }
}

/// <summary>Body of <c>POST /tournaments/{id}/matches/{mid}/lobby</c>.</summary>
public class TournamentLobbyRequest
{
    [JsonPropertyName("mod_combined_hash")]
    public string ModCombinedHash { get; set; } = "";
}

/// <summary>The room for a bracket match. Shaped like <see cref="CreateLobbyResponse"/> so
/// the launcher reuses its create-room path unchanged.</summary>
public class TournamentLobbyResponse : CreateLobbyResponse
{
    [JsonPropertyName("tournament_match_id")]
    public string? TournamentMatchId { get; set; }

    [JsonPropertyName("host_user_id")]
    public string? HostUserId { get; set; }

    /// <summary>True when somebody on this match had already opened the room and this is
    /// theirs. The launcher joins instead of creating.</summary>
    [JsonPropertyName("existing")]
    public bool Existing { get; set; }
}

/// <summary>A persistent team.</summary>
public class TeamSummary
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("tag")]
    public string? Tag { get; set; }

    [JsonPropertyName("owner_user_id")]
    public string? OwnerUserId { get; set; }

    /// <summary>A disbanded team stays readable: brackets it already played still have to
    /// render its name.</summary>
    [JsonPropertyName("disbanded")]
    public bool? Disbanded { get; set; }

    [JsonPropertyName("members")]
    public List<TeamMember>? Members { get; set; }
}

public class TeamMember
{
    [JsonPropertyName("user_id")]
    public string UserId { get; set; } = "";

    /// <summary>"captain" or "player".</summary>
    [JsonPropertyName("role")]
    public string? Role { get; set; }

    [JsonPropertyName("display_name")]
    public string? DisplayName { get; set; }

    [JsonPropertyName("discord_username")]
    public string? DiscordUsername { get; set; }

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }
}

/// <summary>An offer of a place in a team, waiting for an answer.</summary>
public class TeamInvite
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("team_id")]
    public string? TeamId { get; set; }

    [JsonPropertyName("team_name")]
    public string? TeamName { get; set; }

    [JsonPropertyName("team_tag")]
    public string? TeamTag { get; set; }

    [JsonPropertyName("invited_by")]
    public string? InvitedBy { get; set; }

    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; set; }
}

/// <summary>Answer to <c>GET /users/search</c>: players found by name, for a team invitation
/// or a line-up. A 404 means the server cannot search, and the picker hides its search box.</summary>
public class PlayerSearchResponse
{
    [JsonPropertyName("users")]
    public List<PlayerSearchResult>? Users { get; set; }
}

public class PlayerSearchResult
{
    [JsonPropertyName("user_id")]
    public string UserId { get; set; } = "";

    [JsonPropertyName("display_name")]
    public string? DisplayName { get; set; }

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }
}

/// <summary>Answer to <c>GET /teams/mine</c>.</summary>
public class MyTeamsResponse
{
    [JsonPropertyName("teams")]
    public List<TeamSummary>? Teams { get; set; }

    /// <summary>Invitations waiting for ME. They persist, which is the whole reason a team
    /// invitation is a row and not just a socket frame: being invited while offline is the
    /// normal case, and an invitation that evaporated would not be one.</summary>
    [JsonPropertyName("invites")]
    public List<TeamInvite>? Invites { get; set; }

    /// <summary>Pending invitations this player sent. Null against a server that predates it,
    /// and then the block is simply not drawn.</summary>
    [JsonPropertyName("sent_invites")]
    public List<TeamSentInvite>? SentInvites { get; set; }
}

/// <summary>Pushed on the GLOBAL socket when something in a tournament moves.
///
/// <para>It rides that socket and not the room's for the same reason
/// <see cref="MatchRatedNotice"/> does: by the time a bracket advances the room has been
/// closed for minutes, so there is nowhere else for it to land.</para></summary>
/// <summary>An invitation this player sent and nobody answered yet.</summary>
public class TeamSentInvite
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = "";

    [JsonPropertyName("team_id")]
    public string? TeamId { get; set; }

    [JsonPropertyName("invited_user_id")]
    public string? InvitedUserId { get; set; }

    [JsonPropertyName("invited_name")]
    public string? InvitedName { get; set; }

    [JsonPropertyName("created_at")]
    public string? CreatedAt { get; set; }
}

public class TournamentUpdateNotice
{
    /// <summary>match_ready / room_opened / match_done / entry_accepted / entry_promoted.</summary>
    [JsonPropertyName("kind")]
    public string? Kind { get; set; }

    [JsonPropertyName("tournament_id")]
    public string? TournamentId { get; set; }

    [JsonPropertyName("tournament_name")]
    public string? TournamentName { get; set; }

    [JsonPropertyName("tournament_match_id")]
    public string? TournamentMatchId { get; set; }

    [JsonPropertyName("round")]
    public int? Round { get; set; }

    [JsonPropertyName("rounds_total")]
    public int? RoundsTotal { get; set; }

    [JsonPropertyName("lobby_id")]
    public string? LobbyId { get; set; }

    /// <summary>Null when the question does not apply — an accepted entry has no winner.</summary>
    [JsonPropertyName("you_won")]
    public bool? YouWon { get; set; }

    /// <summary>Who the player has in front of them, in <c>match_ready</c> and <c>room_opened</c>
    /// (design 155). Null from an older server: the notice then keeps its general words.</summary>
    [JsonPropertyName("rival")]
    public TournamentRival? Rival { get; set; }

    /// <summary>False when the room was opened by somebody of the player's own team.</summary>
    [JsonPropertyName("opened_by_rival")]
    public bool? OpenedByRival { get; set; }
}

/// <summary>The other side of a match, as its notice says it.</summary>
public class TournamentRival
{
    [JsonPropertyName("entrant_id")]
    public string? EntrantId { get; set; }

    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("is_team")]
    public bool? IsTeam { get; set; }

    /// <summary>Its seed, which gives a team its colour.</summary>
    [JsonPropertyName("seed")]
    public int? Seed { get; set; }

    /// <summary>The player, in a 1v1.</summary>
    [JsonPropertyName("user_id")]
    public string? UserId { get; set; }

    [JsonPropertyName("avatar_url")]
    public string? AvatarUrl { get; set; }

    /// <summary>Their place and ELO, in a 1v1 and only once placed.</summary>
    [JsonPropertyName("ladder_rank")]
    public int? LadderRank { get; set; }

    [JsonPropertyName("ladder_rating")]
    public double? LadderRating { get; set; }
}

/// <summary>Pushed on the global socket when somebody offers you a place in their team.
/// Only a doorbell: the invitation itself is stored and waiting in the tab.</summary>
public class TeamInviteNotice
{
    [JsonPropertyName("invite_id")]
    public string? InviteId { get; set; }

    [JsonPropertyName("team_id")]
    public string? TeamId { get; set; }

    [JsonPropertyName("team_name")]
    public string? TeamName { get; set; }

    [JsonPropertyName("from_user_id")]
    public string? FromUserId { get; set; }
}
