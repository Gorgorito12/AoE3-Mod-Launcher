using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Exception carrying the backend's <c>{code, message, details}</c> envelope.
/// The UI layer branches on <see cref="Code"/> to surface the right
/// message (rate_limited → "slow down", mod_mismatch → diff dialog, …).
/// </summary>
public class LobbyApiException : Exception
{
    public int Status { get; }
    public string Code { get; }
    public Dictionary<string, object?>? Details { get; }

    public LobbyApiException(int status, string code, string message, Dictionary<string, object?>? details)
        : base(message)
    {
        Status = status;
        Code = code;
        Details = details;
    }
}

/// <summary>
/// HTTP client for the multiplayer lobby backend (self-hosted Node +
/// Fastify; previously a Cloudflare Worker). One instance per launcher
/// lifetime; thread-safe by virtue of <see cref="HttpClient"/>'s own
/// guarantees.
///
/// Session lifecycle:
///   * The launcher creates the client at startup with whatever token it
///     has on disk (may be null/expired). Nothing checks it with the server up front.
///   * The server never answers <c>invalid_token</c> over REST: a token it cannot verify (expired,
///     or signed with a key it no longer has) is treated as ANONYMOUS, and a route that needs a
///     user then answers 401 <c>unauthorized</c>. So a 401 to a request that CARRIED a token means
///     the session is dead, and the client raises <see cref="SessionRejected"/> beside the usual
///     <see cref="LobbyApiException"/>. A 401 the client produces itself because it has no token
///     is not a rejection and raises nothing.
///   * The session signs out on that event and the player signs in again. The Discord flow
///     needs the player to approve it, so it can never run silently; what CAN run silently is
///     trading a still-valid token for a fresh one — <see cref="RefreshSessionAsync"/>, which an
///     older server answers 404 (then nothing changes).
/// </summary>
public class LobbyApiClient : IDisposable, ISocialApi
{
    private readonly HttpClient _http;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        // SQLITE HAS NO BOOLEANS, and that is the whole reason this converter exists. Any column
        // this API hands over raw arrives as a NUMBER — 0 or 1 — and System.Text.Json will not
        // bind a number to a bool: it throws, and the throw aborts the WHOLE response, so one
        // field takes an entire page down. Launcher 1.0.13l shipped exactly that: the history
        // endpoint started selecting `rated`, the DTO declared it `bool?`, and the Profile's
        // History section sat on "Loading..." for ever.
        //
        // The backend coerces that field now, which is the fix people already on 1.0.13l get.
        // This is the OTHER half: it belongs on the shared options rather than on one property
        // so that the next column somebody exposes cannot repeat it.
        Converters = { new TolerantBoolConverter(), new TolerantNullableBoolConverter() },
    };

    private string? _sessionToken;

    public LobbyApiClient(string baseUrl, string? sessionToken = null)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
            throw new ArgumentException("Lobby base URL is required.", nameof(baseUrl));

        // The lists are JSON, a quarter of the size compressed; a server that does not compress ignores it.
        _http = new HttpClient(new HttpClientHandler { AutomaticDecompression = System.Net.DecompressionMethods.All })
        {
            BaseAddress = new Uri(baseUrl.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(30),
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("Aoe3ModLauncher/1.0 (Multiplayer)");
        // The REAL build, so the server can refuse a launcher too old for the protocol — the
        // User-Agent above is a fixed literal and has never carried the version. Same value the
        // self-updater compares itself with, letter suffix and all (v1.0.12e), so the two sides
        // order releases identically.
        _http.DefaultRequestHeaders.TryAddWithoutValidation(
            "X-Launcher-Version", LauncherUpdateService.CurrentInformationalTag);
        _sessionToken = sessionToken;
    }

    public void Dispose() => _http.Dispose();

    /// <summary>
    /// The server refused the session token this client sent: a 401 to a request that carried
    /// one. Carries THAT token, because a request can outlive a sign-in — a 401 for the token the
    /// player just replaced must not sign out the fresh session. Raised on whatever thread the
    /// request completed on, before the exception is thrown.
    /// </summary>
    public event Action<string>? SessionRejected;

    /// <summary>
    /// Whether an answer means the server refused our session. Only a 401 to a request that
    /// CARRIED a token: the 401 this client throws itself when it has none is the launcher
    /// talking, not the server.
    /// </summary>
    internal static bool IsSessionRejection(int status, bool sentToken) => status == 401 && sentToken;

    /// <summary>Update the in-memory session token after a successful login or refresh.</summary>
    public void SetSessionToken(string? token) => _sessionToken = token;

    public string? SessionToken => _sessionToken;

    /// <summary>The base URL the client was configured with. Needed to
    /// build the WS URI in <see cref="LobbyWebSocket"/>.</summary>
    public Uri BaseUri => _http.BaseAddress!;

    // ---------------------------------------------------------------
    // Auth — Discord (state-based flow, shaped like a device flow so the
    // launcher code path is unchanged from the old GitHub implementation).
    // ---------------------------------------------------------------

    public Task<DeviceFlowStart> StartDeviceFlowAsync(CancellationToken ct = default)
        => PostAsync<DeviceFlowStart>("auth/login/device", body: null, requireAuth: false, ct);

    /// <summary>
    /// Poll the backend until the sign-in flow completes or times out.
    /// Returns the completed payload (includes a JWT). Throws
    /// <see cref="LobbyApiException"/> for terminal errors (expired
    /// state, access denied).
    /// </summary>
    public async Task<DeviceFlowComplete> PollDeviceFlowAsync(
        string pollHandle,
        int intervalSeconds,
        TimeSpan timeout,
        CancellationToken ct = default)
    {
        var deadline = DateTime.UtcNow + timeout;
        // Floor at 10 s (was 5 s). The backend's per-IP poll rate limit
        // tolerates this comfortably and it halves the number of HTTP
        // requests generated during the sign-in window (typical user
        // takes 30-60 s to approve; that's 6-12 polls instead of 12-24).
        // When the server explicitly returns `slow_down`, the loop
        // below still backs off another 5 s per occurrence.
        var currentInterval = Math.Max(10, intervalSeconds);

        while (DateTime.UtcNow < deadline)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(TimeSpan.FromSeconds(currentInterval), ct);

            using var req = new HttpRequestMessage(HttpMethod.Post, "auth/login/poll")
            {
                Content = JsonContent.Create(new { poll_handle = pollHandle }, options: _jsonOptions),
            };
            using var resp = await _http.SendAsync(req, ct);

            if (resp.StatusCode == HttpStatusCode.Accepted)
            {
                // status: authorization_pending or slow_down — back off.
                if (await TryReadStatusAsync(resp, ct) == "slow_down")
                    currentInterval = Math.Min(60, currentInterval + 5);
                continue;
            }

            if (!resp.IsSuccessStatusCode)
            {
                throw await BuildExceptionAsync(resp, ct);
            }

            var stream = await resp.Content.ReadAsStreamAsync(ct);
            var complete = await JsonSerializer.DeserializeAsync<DeviceFlowComplete>(stream, _jsonOptions, ct)
                ?? throw new LobbyApiException(500, "internal", "Empty poll response.", null);
            SetSessionToken(complete.Token);
            return complete;
        }

        throw new LobbyApiException(408, "device_flow_timeout", "Discord authorisation timed out.", null);
    }

    public Task<LobbyUserSummary> GetMeAsync(CancellationToken ct = default)
        => GetAsync<LobbyUserSummary>("me", requireAuth: true, ct);

    /// <summary>
    /// Trade the current session token for a fresh one: <c>POST /auth/refresh</c>, answered with
    /// the same body as a completed sign-in. Null when the server has no such route (404/405) — an
    /// older backend, where nothing changes and the session ends at its expiry as it always did.
    /// A 401 is a rejection like any other (the token is dead) and goes through
    /// <see cref="SessionRejected"/>. Does NOT adopt the new token itself: the session decides
    /// whether it is still the one that asked (<c>MultiplayerSession.TryRefreshAsync</c>).
    /// </summary>
    public async Task<DeviceFlowComplete?> RefreshSessionAsync(CancellationToken ct = default)
    {
        try
        {
            var done = await PostAsync<DeviceFlowComplete>("auth/refresh", body: null, requireAuth: true, ct);
            if (done == null || string.IsNullOrEmpty(done.Token) || done.ExpiresAt <= 0)
                throw new LobbyApiException(500, "internal", "The refresh answered without a token.", null);
            return done;
        }
        catch (LobbyApiException ex) when (ex.Status is 404 or 405)
        {
            return null;
        }
    }

    // ---------------------------------------------------------------
    // Lobbies
    // ---------------------------------------------------------------

    /// <summary>A room as somebody outside it may see it (read-only window). 404 = gone or not yours to see.</summary>
    public Task<LobbyLiveResponse> GetLobbyLiveAsync(string lobbyId, string? code = null, CancellationToken ct = default)
        => GetAsync<LobbyLiveResponse>(
            $"lobbies/{Uri.EscapeDataString(lobbyId)}/live" + (string.IsNullOrEmpty(code) ? "" : "?code=" + Uri.EscapeDataString(code)),
            requireAuth: false, ct);

    /// <summary>A tournament room's chat, for its owner and co-organisers; 404 for anybody else.</summary>
    public Task<LobbyLiveChatResponse> GetLobbyLiveChatAsync(string lobbyId, CancellationToken ct = default)
        => GetAsync<LobbyLiveChatResponse>($"lobbies/{Uri.EscapeDataString(lobbyId)}/live/chat", requireAuth: true, ct);

    public Task<LobbyListResponse> ListLobbiesAsync(CancellationToken ct = default)
        => GetAsync<LobbyListResponse>("lobbies", requireAuth: false, ct);

    /// <summary>
    /// The Radmin address of each room's host (password rooms too, when the answer says
    /// <c>private_rooms</c>), for the rooms list's per-host ping. Null
    /// from a server that does not have the route (a 404 or 405 — an older server answers
    /// <c>/lobbies/radmin</c> as the room called "radmin"), which the list reads as "no PING
    /// column". Any other failure throws, like every other call here.
    /// </summary>
    public async Task<HostRadminResponse?> GetHostRadminIpsAsync(CancellationToken ct = default)
    {
        try
        {
            return await GetAsync<HostRadminResponse>("lobbies/radmin", requireAuth: true, ct)
                   ?? new HostRadminResponse();
        }
        catch (LobbyApiException ex) when (ex.Status is 404 or 405)
        {
            return null;
        }
    }

    /// <summary>
    /// Sends the civilizations a participant's recording names (<see cref="MatchCivsRequest"/>).
    /// Null from a server that predates the route (404/405): the launcher then simply has no way
    /// to add them, as before.
    /// </summary>
    public async Task<MatchCivsResponse?> SendMatchCivsAsync(MatchCivsRequest req, CancellationToken ct = default)
    {
        try { return await PostAsync<MatchCivsResponse>("matches/civs", req, requireAuth: true, ct); }
        catch (LobbyApiException ex) when (ex.Status is 404 or 405) { return null; }
    }

    /// <summary>
    /// Whether the server runs the quick-match queue, and how many search per mod. Null when the
    /// server predates it (404): the launcher then keeps the room-based quick match.
    /// </summary>
    public async Task<MatchmakingStatusResponse?> GetMatchmakingStatusAsync(CancellationToken ct = default)
    {
        try { return await GetAsync<MatchmakingStatusResponse>("matchmaking/status", requireAuth: false, ct); }
        catch (LobbyApiException ex) when (ex.Status is 404 or 405) { return null; }
    }

    /// <summary>Who is searching now. Empty from a server without the queue.</summary>
    public async Task<List<QueueSearcher>> GetQueueSearchersAsync(CancellationToken ct = default)
    {
        try { return (await GetAsync<QueueSearchersResponse>("matchmaking/searchers", requireAuth: false, ct))?.Searchers ?? new(); }
        catch (LobbyApiException ex) when (ex.Status is 404 or 405) { return new(); }
    }

    public Task<CreateLobbyResponse> CreateLobbyAsync(CreateLobbyRequest req, CancellationToken ct = default)
        => PostAsync<CreateLobbyResponse>("lobbies", req, requireAuth: true, ct);

    public Task<JoinLobbyResponse> JoinLobbyAsync(string lobbyId, JoinLobbyRequest req, CancellationToken ct = default)
        => PostAsync<JoinLobbyResponse>($"lobbies/{lobbyId}/join", req, requireAuth: true, ct);

    public async Task LeaveLobbyAsync(string lobbyId, CancellationToken ct = default)
    {
        await PostAsync<object>($"lobbies/{lobbyId}/leave", body: null, requireAuth: true, ct);
    }

    /// <summary>Fetch one lobby's full roster (members + avatars + ready) WITHOUT
    /// joining its WS. Public endpoint — powers the "see who's in a room" peek.</summary>
    public Task<LobbyDetail> GetLobbyByIdAsync(string lobbyId, CancellationToken ct = default)
        => GetAsync<LobbyDetail>($"lobbies/{Uri.EscapeDataString(lobbyId)}", requireAuth: false, ct);

    // ---------------------------------------------------------------
    // Matches + replays
    // ---------------------------------------------------------------

    public Task<MatchHistoryResponse> GetHistoryAsync(string userId, CancellationToken ct = default)
        => GetAsync<MatchHistoryResponse>($"matches/history/{userId}", requireAuth: false, ct);

    /// <summary>
    /// A player's rating and decided-game tally. Unauthenticated like the history call —
    /// standings are public, and the endpoint takes any user id.
    /// </summary>
    public Task<EloSnapshot> GetEloAsync(string userId, CancellationToken ct = default)
        => GetAsync<EloSnapshot>($"matches/elo/{userId}", requireAuth: false, ct);

    /// <summary>
    /// Stores which badge the signed-in player shows beside their name where no match decides
    /// it (design handoff 51c): <c>highest</c>, <c>1v1</c> or <c>team</c>. A 409
    /// <c>team_badge_locked</c> means the player has no place on the team ladder yet.
    /// </summary>
    public Task<BadgeModeResponse> SetBadgeModeAsync(string mode, CancellationToken ct = default)
        => PostAsync<BadgeModeResponse>("me/badge-mode", new BadgeModeRequest { BadgeMode = mode },
            requireAuth: true, ct);

    /// <summary>
    /// The painting behind the player's name on their profile (design 140): "auto" or the id of a war they
    /// have won. A 409 <c>profile_cover_locked</c> means that one is not won.
    /// </summary>
    public Task<ProfileCoverResponse> SetProfileCoverAsync(string cover, CancellationToken ct = default)
        => PostAsync<ProfileCoverResponse>("me/profile-cover", new ProfileCoverRequest { ProfileCover = cover },
            requireAuth: true, ct);

    /// <summary>
    /// "Show my ELO" (server migration 0034). Off takes the player off the public ladder and hides
    /// his number from everybody else; he keeps seeing it. A server without the route answers 404.
    /// </summary>
    public Task<RatingVisibilityResponse> SetRatingVisibilityAsync(bool showRating, CancellationToken ct = default)
        => PostAsync<RatingVisibilityResponse>("me/rating-visibility", new RatingVisibilityRequest { ShowRating = showRating },
            requireAuth: true, ct);

    /// <summary>
    /// The player pressed "Got it" on a refund banner (design 55n). Only ever the caller's own
    /// refunds; an empty list marks every unseen one, which is not what the banner means, so the
    /// caller always passes the ids it showed.
    /// </summary>
    public Task<RefundsSeenResponse> MarkRefundsSeenAsync(IReadOnlyList<string> refundIds, CancellationToken ct = default)
        => PostAsync<RefundsSeenResponse>("matches/refunds/seen",
            new RefundsSeenRequest { RefundIds = refundIds.ToList() }, requireAuth: true, ct);

    /// <summary>
    /// One list of a player's medals (design 121). Sent with the session when there is one: the
    /// server only adds his unseen medals, and evaluates him first, when he asks for his OWN. A
    /// server without achievements answers 404, which the caller reads as "no section".
    ///
    /// <para><c>general=1</c> asks for the lists of design 169, and an older server passes over it. With no
    /// <paramref name="modId"/> a server that has the general list answers with it, and an older one with the
    /// game he plays most.</para>
    /// </summary>
    public Task<AchievementsResponse> GetAchievementsAsync(string userId, string? modId, CancellationToken ct = default)
    {
        var path = $"users/{Uri.EscapeDataString(userId)}/achievements?general=1";
        if (!string.IsNullOrWhiteSpace(modId)) path += "&mod=" + Uri.EscapeDataString(modId!);
        return GetAsync<AchievementsResponse>(path, requireAuth: false, ct);
    }

    /// <summary>The launcher showed these medals' celebration. Only ever the caller's own rows.</summary>
    public Task<AchievementsSeenResponse> MarkAchievementsSeenAsync(IReadOnlyList<AchievementSeenItem> items,
        CancellationToken ct = default)
        => PostAsync<AchievementsSeenResponse>("me/achievements/seen",
            new AchievementsSeenRequest { Items = items.ToList() }, requireAuth: true, ct);

    /// <summary>
    /// BOTH ladders and the activity histogram, for the community strip and the Ranking
    /// subtab. Unauthenticated like the other standings calls, and re-asked at most once a
    /// minute — matching the server's own cache, so a refresh inside that window costs it
    /// nothing. A backend without the route answers 404, which the caller treats as "hide
    /// the cards", not as an error.
    ///
    /// <para>The default limit is the server's maximum: one payload feeds a three-row
    /// summary and a full table, and asking twice for two sizes would double a budget that
    /// is per IP and shared behind a Radmin NAT.</para>
    /// </summary>
    public Task<CommunityStats> GetCommunityStatsAsync(
        int limit = 50, string? modId = null, string? mode = null,
        int? recent = null,
        CancellationToken ct = default)
    {
        // `recent` is how many of the community's last matches ride along. Sent only when the
        // caller asks for a number: an older backend ignores it and answers its fixed five,
        // and the rooms strip — which shows three — never asks, so its cached payload and the
        // ranking page's are not the same request and do not fight over the server's memo.
        var path = recent is int n && n > 0
            ? $"stats/community?limit={limit}&recent={n}"
            : $"stats/community?limit={limit}";
        return GetAsync<CommunityStats>(ScopedPath(path, modId, mode), requireAuth: false, ct);
    }

    /// <summary>
    /// One page of community matches, newest first (<c>GET /matches</c>, Ranking › Matches).
    /// Unauthenticated like the other community reads; the download itself still needs a
    /// signed-in player. <paramref name="cursor"/> is the previous page's <c>next_cursor</c>,
    /// passed back verbatim; the total is only sent on the first page. The filters and the
    /// order are <see cref="MatchBrowseQuery"/>'s, which leaves every default out of the path.
    /// </summary>
    public Task<MatchBrowsePage> BrowseMatchesAsync(
        string? cursor, int limit, MatchBrowseQuery query, CancellationToken ct = default)
        => GetAsync<MatchBrowsePage>(query.ToPath(cursor, limit), requireAuth: false, ct);

    /// <summary>
    /// A statistics path with the mod scope attached, or without it.
    ///
    /// <para>Omitted rather than sent empty when no mod is chosen: an older backend ignores an
    /// unknown parameter, but a newer one would read <c>mod=</c> as a mod whose id is the empty
    /// string and answer with nothing. One helper for all four reads, so they cannot disagree
    /// about what "this mod" means — a page whose halves are scoped differently is worse than
    /// one that is not scoped at all.</para>
    /// </summary>
    /// <summary>
    /// Which mods the server has matches for.
    ///
    /// <para>The statistics picker unions this with the mods installed locally, so a mod added to
    /// the catalogue shows up as soon as anybody plays it: no install here and no code. A backend
    /// without the route answers 404, which the caller reads as "then just the installed
    /// ones".</para>
    /// </summary>
    public Task<StatsModsResponse> GetStatsModsAsync(CancellationToken ct = default)
        => GetAsync<StatsModsResponse>("stats/mods", requireAuth: false, ct);

    private static string ScopedPath(string path, string? modId, string? mode = null)
    {
        string result = path;
        if (!string.IsNullOrWhiteSpace(modId))
        {
            result += $"{(result.Contains('?') ? '&' : '?')}mod={Uri.EscapeDataString(modId!)}";
        }

        // Only ever sent when it is NOT the default. An older backend ignores a parameter it does
        // not know and a newer one defaults to the 1v1 figures, so the two agree on silence.
        if (string.Equals(mode, "team", StringComparison.Ordinal))
        {
            result += $"{(result.Contains('?') ? '&' : '?')}mode=team";
        }

        return result;
    }

    /// <summary>
    /// How each civilization is doing across the community, per mod and version.
    ///
    /// <para>A route of its own rather than a field on the community payload, and with its own
    /// rate-limit scope server-side: that payload is fetched once a minute for as long as the
    /// Rooms tab is focused, and this table is opened by almost nobody. Folding it in would make
    /// everybody pay its bytes and let it compete for the same per-IP budget — which is shared
    /// behind a Radmin NAT.</para>
    /// </summary>
    public Task<CivStatsResponse> GetCivStatsAsync(
        string? modId = null, string? mode = null, CancellationToken ct = default)
        => GetAsync<CivStatsResponse>(
            ScopedPath("stats/civs", modId, mode), requireAuth: false, ct);

    /// <summary>
    /// The month's top lists — this month so far and the last one, each with <c>leaders</c>, the
    /// top five of every highlight — for the ranking's Highlights view. A route of its own, under
    /// its own rate-limit scope, for the reason the civilization table has one: the community
    /// payload is fetched once a minute and carries only the first of each list. A backend
    /// without the route answers 404, which the caller shows as "not available on this server".
    /// </summary>
    public Task<MonthlyHighlights> GetHighlightsAsync(CancellationToken ct = default)
        => GetAsync<MonthlyHighlights>("stats/highlights", requireAuth: false, ct);

    /// <summary>
    /// One month's top lists (design 160), <c>yyyy-MM</c>. Only a month the server listed in
    /// <c>months</c> may be asked for: an older server ignores the query and answers with this
    /// month and the last one, which leaves <c>Month</c> null.
    /// </summary>
    public Task<MonthlyHighlights> GetHighlightsMonthAsync(string month, CancellationToken ct = default)
        => GetAsync<MonthlyHighlights>("stats/highlights?month=" + Uri.EscapeDataString(month), requireAuth: false, ct);

    /// <summary>
    /// Civilization against civilization. A backend without the route answers 404, which the
    /// caller has to treat as "not deployed yet" and hide, exactly like an absent field.
    /// </summary>
    public Task<MatchupsResponse> GetMatchupsAsync(
        string? modId = null, string? mode = null, CancellationToken ct = default)
        => GetAsync<MatchupsResponse>(
            ScopedPath("stats/matchups", modId, mode), requireAuth: false, ct);

    /// <summary>Which cards the community brings. 404 on a backend without the route.</summary>
    public Task<DeckStatsResponse> GetDeckStatsAsync(
        string? modId = null, CancellationToken ct = default)
        => GetAsync<DeckStatsResponse>(ScopedPath("stats/decks", modId), requireAuth: false, ct);

    /// <summary>
    /// Contribute this machine's decks. Requires auth — the server keys them to the account,
    /// which is what lets a later upload REPLACE them instead of stacking.
    /// </summary>
    public Task<object> UploadDecksAsync(DeckUploadRequest req, CancellationToken ct = default)
        => PostAsync<object>("stats/decks", req, requireAuth: true, ct);

    /// <summary>
    /// Reports a finished match, host-only. Called from
    /// <c>MultiplayerTab.OnGameExitedAsync</c> once the recording has been read, so the
    /// participants carry a real per-player result for a clean 1v1 and 0.5 — meaning "not
    /// known", not "drawn" — for everything else. The backend feeds those to Glicko.
    /// </summary>
    public Task<ReportMatchResponse> ReportMatchAsync(ReportMatchRequest req, CancellationToken ct = default)
        => PostAsync<ReportMatchResponse>("matches", req, requireAuth: true, ct);

    /// <summary>
    /// Our own reading of a match the HOST reports, sent by everyone who is not the host.
    ///
    /// <para>Evidence, not a vote: the server records it next to the host's claim and
    /// nothing about whether the match scores depends on it. See
    /// <see cref="ConfirmMatchRequest"/>.</para>
    /// </summary>
    public Task<ConfirmMatchResponse> ConfirmMatchAsync(ConfirmMatchRequest req, CancellationToken ct = default)
        => PostAsync<ConfirmMatchResponse>("matches/confirm", req, requireAuth: true, ct);

    /// <summary>
    /// Asks for a URL to upload a competitive match's recording to. Only the player who
    /// reported the match may; the answer is a presigned PUT straight to the storage bucket,
    /// whose signature covers <paramref name="sizeBytes"/> — the PUT must carry exactly that
    /// Content-Length. The upload itself is <see cref="ReplayUploadService"/>'s job, on a
    /// client that never sends this API's bearer token to the storage.
    /// </summary>
    public Task<ReplayUploadHandle> RequestReplayUploadAsync(
        string matchId, long sizeBytes, string? sha256, CancellationToken ct = default)
        => PostAsync<ReplayUploadHandle>(
            "replays/upload-url",
            new { match_id = matchId, size_bytes = sizeBytes, sha256 },
            requireAuth: true,
            ct);

    /// <summary>
    /// Tells the server the upload finished. The server checks the object is really in the
    /// bucket before it records it on the match; 404 <c>not_uploaded</c> when it is not.
    /// </summary>
    public Task<ReplayConfirmResponse> ConfirmReplayUploadAsync(string matchId, CancellationToken ct = default)
        => PostAsync<ReplayConfirmResponse>(
            "replays/confirm",
            new { match_id = matchId },
            requireAuth: true,
            ct);

    /// <summary>
    /// A short-lived link to download a match's recording, for any signed-in player. 404
    /// <c>no_replay</c> when the match has none (never uploaded, or expired after a year).
    /// </summary>
    public Task<ReplayDownloadLink> GetReplayDownloadAsync(string matchId, CancellationToken ct = default)
        => GetAsync<ReplayDownloadLink>(
            $"matches/{Uri.EscapeDataString(matchId)}/replay-url",
            requireAuth: true,
            ct);

    // ---------------------------------------------------------------
    // Internals
    // ---------------------------------------------------------------

    // ---------------------------------------------------------------
    // Tournaments and teams
    // ---------------------------------------------------------------
    //
    // The two reads are PUBLIC, like history and the community stats: a bracket is
    // something you can look at without signing in. Everything that changes something is
    // authenticated.
    //
    // A 404 here means the backend predates tournaments. Callers must render that as
    // "not available on this server" rather than as a failure — see the header of
    // TournamentSummary for why every field is nullable.

    public Task<TournamentListResponse> ListTournamentsAsync(CancellationToken ct = default)
        => GetAsync<TournamentListResponse>("tournaments", requireAuth: false, ct);

    /// <param name="inviteCode">A private tournament's code, for somebody not in it yet. The
    /// server answers 404 to a stranger without it.</param>
    public Task<TournamentDetail> GetTournamentAsync(
        string id, string? inviteCode = null, CancellationToken ct = default)
        => GetAsync<TournamentDetail>(
            $"tournaments/{Uri.EscapeDataString(id)}"
            + (string.IsNullOrEmpty(inviteCode) ? "" : $"?code={Uri.EscapeDataString(inviteCode)}"),
            requireAuth: false, ct);

    /// <summary>The private tournament an invite code opens. A 404 means no such code.</summary>
    public Task<TournamentByCode> FindTournamentByCodeAsync(string code, CancellationToken ct = default)
        => GetAsync<TournamentByCode>(
            $"tournaments/by-code/{Uri.EscapeDataString(code)}", requireAuth: false, ct);

    public Task<TournamentSummary> CreateTournamentAsync(object req, CancellationToken ct = default)
        => PostAsync<TournamentSummary>("tournaments", req, requireAuth: true, ct);

    public Task<TournamentEntryResponse> EnterTournamentAsync(
        string id, object? req = null, CancellationToken ct = default)
        => PostAsync<TournamentEntryResponse>(
            $"tournaments/{Uri.EscapeDataString(id)}/entrants", req, requireAuth: true, ct);

    public Task<object> WithdrawFromTournamentAsync(
        string id, string entrantId, CancellationToken ct = default)
        => PostAsync<object>(
            $"tournaments/{Uri.EscapeDataString(id)}/entrants/{Uri.EscapeDataString(entrantId)}/withdraw",
            body: null, requireAuth: true, ct);

    /// <summary>Open — or re-enter — the room for one bracket match.
    ///
    /// <para>Answers 200 with <c>Existing = true</c> when somebody on the match already
    /// opened it, which is how both sides pressing the same button end up in the same
    /// room. The title is composed by the SERVER; display it, never invent one.</para></summary>
    public Task<TournamentLobbyResponse> OpenTournamentMatchLobbyAsync(
        string id, string matchId, TournamentLobbyRequest req, CancellationToken ct = default)
        => PostAsync<TournamentLobbyResponse>(
            $"tournaments/{Uri.EscapeDataString(id)}/matches/{Uri.EscapeDataString(matchId)}/lobby",
            req, requireAuth: true, ct);

    // Owner-only. The server re-checks ownership on every one of these, so the launcher's
    // hiding of the buttons is a courtesy and never the enforcement.

    public Task<object> OpenTournamentRegistrationAsync(string id, CancellationToken ct = default)
        => PostAsync<object>($"tournaments/{Uri.EscapeDataString(id)}/open", null, true, ct);

    public Task<object> CloseTournamentRegistrationAsync(string id, CancellationToken ct = default)
        => PostAsync<object>($"tournaments/{Uri.EscapeDataString(id)}/close", null, true, ct);

    public Task<object> SeedTournamentAsync(string id, object? req = null, CancellationToken ct = default)
        => PostAsync<object>($"tournaments/{Uri.EscapeDataString(id)}/seed", req, true, ct);

    public Task<object> StartTournamentAsync(string id, CancellationToken ct = default)
        => PostAsync<object>($"tournaments/{Uri.EscapeDataString(id)}/start", null, true, ct);

    public Task<object> CancelTournamentAsync(string id, CancellationToken ct = default)
        => PostAsync<object>($"tournaments/{Uri.EscapeDataString(id)}/cancel", null, true, ct);

    /// <summary><c>POST /tournaments/:id/delete</c> (2026-11-11): the owner's, only a draft, cancelled
    /// or abandoned tournament with no game played.</summary>
    public Task<object> DeleteTournamentAsync(string id, CancellationToken ct = default)
        => PostAsync<object>($"tournaments/{Uri.EscapeDataString(id)}/delete", null, true, ct);

    public Task<object> SetTournamentVisibilityAsync(string id, string visibility, CancellationToken ct = default)
        => PostAsync<object>($"tournaments/{Uri.EscapeDataString(id)}/visibility",
            new Dictionary<string, object?> { ["visibility"] = visibility }, true, ct);

    public Task<object> RenewTournamentCodeAsync(string id, CancellationToken ct = default)
        => PostAsync<object>($"tournaments/{Uri.EscapeDataString(id)}/invite-code", null, true, ct);

    /// <summary><c>PATCH /tournaments/:id</c> (design 155): the date and the note. Only what the body
    /// names changes, so a null has to travel: it is how either one is cleared.</summary>
    public Task<object> EditTournamentAsync(
        string id, IReadOnlyDictionary<string, object?> changes, CancellationToken ct = default)
        => PatchAsync<object>($"tournaments/{Uri.EscapeDataString(id)}", changes, ct);

    public Task<object> AcceptEntrantAsync(string id, string entrantId, CancellationToken ct = default)
        => PostAsync<object>(
            $"tournaments/{Uri.EscapeDataString(id)}/entrants/{Uri.EscapeDataString(entrantId)}/accept",
            null, true, ct);

    public Task<object> RejectEntrantAsync(string id, string entrantId, CancellationToken ct = default)
        => PostAsync<object>(
            $"tournaments/{Uri.EscapeDataString(id)}/entrants/{Uri.EscapeDataString(entrantId)}/reject",
            null, true, ct);

    public Task<object> DisqualifyEntrantAsync(string id, string entrantId, CancellationToken ct = default)
        => PostAsync<object>(
            $"tournaments/{Uri.EscapeDataString(id)}/entrants/{Uri.EscapeDataString(entrantId)}/disqualify",
            null, true, ct);

    /// <summary>
    /// Ask the server to reopen an undecided tie for its two entrants.
    ///
    /// <para>No body: the tie is the whole request. There is no winner to name, which is the
    /// difference between this and <see cref="AwardWalkoverAsync"/> beside it - that one ends
    /// a match, this one hands it back.</para>
    /// </summary>
    public Task<object> ReplayMatchAsync(
        string id, string matchId, CancellationToken ct = default)
        => PostAsync<object>(
            $"tournaments/{Uri.EscapeDataString(id)}/matches/{Uri.EscapeDataString(matchId)}/replay",
            new { }, true, ct);

    public Task<object> AwardWalkoverAsync(
        string id, string matchId, string winnerEntrantId, CancellationToken ct = default)
        => PostAsync<object>(
            $"tournaments/{Uri.EscapeDataString(id)}/matches/{Uri.EscapeDataString(matchId)}/walkover",
            new { winner_entrant_id = winnerEntrantId }, true, ct);

    // Appointing and removing a co-organiser. The server keeps these two on
    // requireTournamentOwner while ten other routes accept a manager, so a manager pressing
    // them gets a 403 - the launcher hiding the button is a courtesy, as ever.
    //
    // A POST to /remove and not a DELETE: this client has no DELETE verb at all, and the
    // established shape for taking something away is RemoveTeamMemberAsync's.

    public Task<object> AddTournamentManagerAsync(
        string id, string userId, CancellationToken ct = default)
        => PostAsync<object>(
            $"tournaments/{Uri.EscapeDataString(id)}/managers",
            new { user_id = userId }, true, ct);

    public Task<object> RemoveTournamentManagerAsync(
        string id, string userId, CancellationToken ct = default)
        => PostAsync<object>(
            $"tournaments/{Uri.EscapeDataString(id)}/managers/{Uri.EscapeDataString(userId)}/remove",
            null, true, ct);

    /// <summary>Draft mode: fold exactly one side's worth of solo entrants into one team.</summary>
    public Task<object> MergeTournamentEntrantsAsync(
        string id, IReadOnlyList<string> entrantIds, string? displayName, CancellationToken ct = default)
        => PostAsync<object>(
            $"tournaments/{Uri.EscapeDataString(id)}/entrants/merge",
            new { entrant_ids = entrantIds, display_name = displayName }, true, ct);

    /// <summary>Players by name, for a team invitation or a line-up. A 404 means this server
    /// cannot search; the caller hides the box.</summary>
    public Task<PlayerSearchResponse> SearchPlayersAsync(string query, CancellationToken ct = default)
        => GetAsync<PlayerSearchResponse>(
            $"users/search?q={Uri.EscapeDataString(query)}", requireAuth: true, ct);

    // Teams.

    public Task<MyTeamsResponse> GetMyTeamsAsync(CancellationToken ct = default)
        => GetAsync<MyTeamsResponse>("teams/mine", requireAuth: true, ct);

    public Task<TeamSummary> GetTeamAsync(string id, CancellationToken ct = default)
        => GetAsync<TeamSummary>($"teams/{Uri.EscapeDataString(id)}", requireAuth: false, ct);

    public Task<TeamSummary> CreateTeamAsync(object req, CancellationToken ct = default)
        => PostAsync<TeamSummary>("teams", req, requireAuth: true, ct);

    public Task<object> InviteToTeamAsync(string teamId, string userId, CancellationToken ct = default)
        => PostAsync<object>(
            $"teams/{Uri.EscapeDataString(teamId)}/invites", new { user_id = userId }, true, ct);

    public Task<object> AcceptTeamInviteAsync(string inviteId, CancellationToken ct = default)
        => PostAsync<object>($"teams/invites/{Uri.EscapeDataString(inviteId)}/accept", null, true, ct);

    public Task<object> DeclineTeamInviteAsync(string inviteId, CancellationToken ct = default)
        => PostAsync<object>($"teams/invites/{Uri.EscapeDataString(inviteId)}/decline", null, true, ct);

    public Task<object> RemoveTeamMemberAsync(string teamId, string userId, CancellationToken ct = default)
        => PostAsync<object>(
            $"teams/{Uri.EscapeDataString(teamId)}/members/{Uri.EscapeDataString(userId)}/remove",
            null, true, ct);

    public Task<object> DisbandTeamAsync(string teamId, CancellationToken ct = default)
        => PostAsync<object>($"teams/{Uri.EscapeDataString(teamId)}/disband", null, true, ct);

    // ------------------------------------------------------------------ friends and messages
    // A server without friends answers GET /social with 404: the tab then draws none of it.

    public Task<SocialResponse> GetSocialAsync(CancellationToken ct = default)
        => GetAsync<SocialResponse>("social", true, ct);

    /// <summary>Only the parts that are set change; the answer is all three as they now are.</summary>
    public Task<SocialSettings> SaveSocialAsync(SocialSettings change, CancellationToken ct = default)
        => PostAsync<SocialSettings>("social/settings", change, true, ct);

    public Task<FriendResponse> AddFriendAsync(string userId, CancellationToken ct = default)
        => PostAsync<FriendResponse>($"friends/{Uri.EscapeDataString(userId)}", null, true, ct);

    public Task<FriendResponse> RemoveFriendAsync(string userId, CancellationToken ct = default)
        => DeleteAsync<FriendResponse>($"friends/{Uri.EscapeDataString(userId)}", ct);

    public Task<MessagePageResponse> GetMessagesWithAsync(string userId, long? before = null, CancellationToken ct = default)
        => GetAsync<MessagePageResponse>(
            $"messages/{Uri.EscapeDataString(userId)}" + (before is long b ? $"?before={b}" : ""), true, ct);

    public Task<SendMessageResponse> SendMessageAsync(string userId, string body, long? replyTo = null, CancellationToken ct = default)
        => PostAsync<SendMessageResponse>($"messages/{Uri.EscapeDataString(userId)}", new SendMessageRequest { Body = body, ReplyTo = replyTo }, true, ct);

    public Task<ReadMessagesResponse> ReadMessagesAsync(string userId, long upTo, CancellationToken ct = default)
        => PostAsync<ReadMessagesResponse>($"messages/{Uri.EscapeDataString(userId)}/read", new ReadMessagesRequest { UpTo = upTo }, true, ct);

    public Task<BlockResponse> BlockAsync(string userId, CancellationToken ct = default)
        => PostAsync<BlockResponse>($"blocks/{Uri.EscapeDataString(userId)}", null, true, ct);

    public Task<BlockResponse> UnblockAsync(string userId, CancellationToken ct = default)
        => DeleteAsync<BlockResponse>($"blocks/{Uri.EscapeDataString(userId)}", ct);

    /// <summary>Puts the token on the request; answers the token sent, or null when none was.</summary>
    private string? ApplyAuth(HttpRequestMessage req, bool requireAuth)
    {
        var token = _sessionToken;
        if (!string.IsNullOrEmpty(token))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            return token;
        }
        if (requireAuth)
        {
            // Throw early instead of bouncing off the backend — saves a
            // request and gives the UI a clearer signal.
            throw new LobbyApiException(401, "unauthorized", "Sign in with Discord first.", null);
        }
        return null;
    }

    private async Task<T> GetAsync<T>(string path, bool requireAuth, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, path);
        var sentToken = ApplyAuth(req, requireAuth);
        using var resp = await _http.SendAsync(req, ct);
        return await ParseResponseAsync<T>(resp, sentToken, ct);
    }

    private async Task<T> PostAsync<T>(string path, object? body, bool requireAuth, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Post, path);
        var sentToken = ApplyAuth(req, requireAuth);
        if (body != null)
            req.Content = JsonContent.Create(body, options: _jsonOptions);

        using var resp = await _http.SendAsync(req, ct);
        return await ParseResponseAsync<T>(resp, sentToken, ct);
    }

    private async Task<T> PatchAsync<T>(string path, object body, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Patch, path);
        var sentToken = ApplyAuth(req, requireAuth: true);
        req.Content = JsonContent.Create(body, body.GetType(), options: _jsonOptions);
        using var resp = await _http.SendAsync(req, ct);
        return await ParseResponseAsync<T>(resp, sentToken, ct);
    }

    private async Task<T> DeleteAsync<T>(string path, CancellationToken ct)
    {
        using var req = new HttpRequestMessage(HttpMethod.Delete, path);
        var sentToken = ApplyAuth(req, requireAuth: true);
        using var resp = await _http.SendAsync(req, ct);
        return await ParseResponseAsync<T>(resp, sentToken, ct);
    }

    private async Task<T> ParseResponseAsync<T>(HttpResponseMessage resp, string? sentToken, CancellationToken ct)
    {
        if (!resp.IsSuccessStatusCode)
        {
            var error = await BuildExceptionAsync(resp, ct);
            if (IsSessionRejection(error.Status, sentToken != null))
            {
                LogRejection(resp, error, sentToken!);
                try { SessionRejected?.Invoke(sentToken!); }
                catch (Exception ex) { DiagnosticLog.Write($"SessionRejected handler failed: {ex.Message}"); }
            }
            throw error;
        }

        // 204 / empty body — return default. Object type is fine for the
        // POST /leave style endpoint where the caller ignores the return.
        if (resp.Content.Headers.ContentLength == 0)
            return default!;

        // Parsed on the THREAD POOL. The body is already buffered, so DeserializeAsync used to run
        // synchronously on whoever awaited it - the UI thread - and a statistics page asks for six
        // payloads at once, one of them up to 600 pairs. Only the parse moves: the await still
        // returns to the caller's thread, so nothing that handles the answer changes threads, and
        // the error path above (which raises SessionRejected) never left it.
        var body = await resp.Content.ReadAsByteArrayAsync(ct);
        return await Task.Run(() => JsonSerializer.Deserialize<T>(body, _jsonOptions), ct)
            ?? throw new LobbyApiException(500, "internal", "Empty success response.", null);
    }

    /// <summary>
    /// The line a bundle needs to say WHY a session ended: which request was refused, and the
    /// token's own expiry beside both clocks — which is what tells a lifetime that ran out from a
    /// signing key that changed from a PC clock that is behind. The token itself is never written,
    /// only its fingerprint (<see cref="SessionTokenInfo"/>).
    /// </summary>
    private static void LogRejection(HttpResponseMessage resp, LobbyApiException error, string sentToken)
    {
        try
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            long? serverNow = resp.Headers.Date?.ToUnixTimeSeconds();
            var cause = SessionTokenInfo.ClassifyRejection(now, SessionTokenInfo.TryReadClaims(sentToken), serverNow);
            var request = resp.RequestMessage;
            var clocks = serverNow is long server
                ? $" Server clock {SessionTokenInfo.FormatUtc(server)}, this PC {(now - server >= 0 ? "+" : "-")}{Math.Abs(now - server)}s."
                : "";
            DiagnosticLog.Write(
                $"Session rejected by the server: {request?.Method} {request?.RequestUri?.AbsolutePath} -> " +
                $"{error.Status} {error.Code}. {SessionTokenInfo.Describe(sentToken, now)}; " +
                $"{SessionTokenInfo.Explain(cause, now, serverNow)}.{clocks}");
        }
        catch
        {
            // A diagnostic must never break the request path it describes.
        }
    }

    private async Task<LobbyApiException> BuildExceptionAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        int status = (int)resp.StatusCode;
        ApiErrorBody? err = null;
        try
        {
            var stream = await resp.Content.ReadAsStreamAsync(ct);
            err = await JsonSerializer.DeserializeAsync<ApiErrorBody>(stream, _jsonOptions, ct);
        }
        catch
        {
            // Body wasn't JSON — synthesise a generic error so the UI
            // still gets something predictable.
        }

        var code = err?.Code ?? "http_error";
        var message = err?.Message ?? $"HTTP {status}";

        // Bump well-known counters so we get a feel for how often each
        // failure mode fires across a session without needing per-call
        // logging in every caller.
        if (code == "rate_limited") MultiplayerTelemetry.Bump(MultiplayerTelemetry.RateLimited);
        else if (code == "mod_mismatch") MultiplayerTelemetry.Bump(MultiplayerTelemetry.ModMismatch);
        else if (code == "quota_degraded") MultiplayerTelemetry.Bump(MultiplayerTelemetry.QuotaDegraded);
        else if (code == "quota_exhausted") MultiplayerTelemetry.Bump(MultiplayerTelemetry.QuotaExhausted);

        return new LobbyApiException(status, code, message, err?.Details);
    }

    private async Task<string?> TryReadStatusAsync(HttpResponseMessage resp, CancellationToken ct)
    {
        try
        {
            var doc = await JsonDocument.ParseAsync(await resp.Content.ReadAsStreamAsync(ct), cancellationToken: ct);
            return doc.RootElement.TryGetProperty("status", out var s) ? s.GetString() : null;
        }
        catch
        {
            return null;
        }
    }
}
