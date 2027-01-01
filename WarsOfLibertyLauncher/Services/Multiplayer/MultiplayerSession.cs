using System;
using System.Threading;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Top-level state machine for the multiplayer feature. One instance per
/// launcher run. Coordinates the subsystems that the UI shouldn't have
/// to glue together itself:
///
///   * <see cref="LobbyApiClient"/> — REST to the backend (meta layer:
///     auth, lobbies, chat, ELO, match history).
///   * <see cref="LobbyWebSocket"/> — per-room realtime channel.
///
/// The actual game-traffic transport is OUT of scope for the launcher.
/// The community uses Radmin VPN to put every player on the same virtual
/// LAN, and AoE3's stock LAN multiplayer code finds peers over that
/// network — no hooks, no virtual NICs, no per-room signaling here.
///
/// The UI binds to <see cref="StateChanged"/> and queries the public
/// properties; it never reaches into the underlying services directly.
///
/// State persists across launcher runs via <see cref="LauncherConfig"/>:
/// the session token, expiry and cached user are written back through
/// <see cref="LauncherConfig.Save"/> whenever they change.
/// </summary>
public sealed class MultiplayerSession : IAsyncDisposable
{
    public enum SessionStatus
    {
        /// <summary>No saved session, or saved one is expired.</summary>
        SignedOut,
        /// <summary>Device flow in progress (waiting for the user to approve in browser).</summary>
        SigningIn,
        /// <summary>We have a valid token and the cached user.</summary>
        SignedIn,
    }

    public enum LobbyStatus
    {
        /// <summary>Not in a lobby.</summary>
        Idle,
        /// <summary>Joining a lobby (REST in flight).</summary>
        Joining,
        /// <summary>In a lobby; WS open.</summary>
        InLobby,
        /// <summary>In a lobby that has transitioned to in_game.</summary>
        InGame,
        /// <summary>Leaving — REST POST /leave in flight.</summary>
        Leaving,
    }

    private readonly LauncherConfig _config;
    public LobbyApiClient Api { get; }

    /// <summary>Raised whenever any public property changes.</summary>
    /// <remarks>
    /// Can fire on the room socket's PUMP thread (a <c>game_started</c> frame), not only on the
    /// caller's — subscribers marshal, as <c>MultiplayerTab.OnSessionStateChanged</c> does.
    /// </remarks>
    public event EventHandler? StateChanged;

    public SessionStatus Status { get; private set; } = SessionStatus.SignedOut;
    public LobbyStatus Lobby { get; private set; } = LobbyStatus.Idle;
    public LobbyUserSummary? CurrentUser { get; private set; }

    /// <summary>A sample account for the testbed. Does nothing outside the harness.</summary>
    internal void PreviewSignIn(LobbyUserSummary user)
    {
        if (HarnessMode.Active) CurrentUser = user;
    }
    public string? CurrentLobbyId { get; private set; }
    public string? CurrentLobbyTitle { get; private set; }
    public LobbyWebSocket? RoomSocket { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>
    /// Adopt a room name pushed by the server (the <c>room_renamed</c> frame,
    /// after a host rename). The server owns the name — this is the ONLY way it
    /// changes mid-room, so clients can never drift apart. Normalises blank to
    /// null, matching how create/join seed it.
    /// </summary>
    public void SetCurrentLobbyTitle(string? title)
    {
        CurrentLobbyTitle = string.IsNullOrWhiteSpace(title) ? null : title;
        Raise();
    }

    /// <summary>
    /// The cached session JWT, or null when signed out. Exposed so the
    /// global-chat WebSocket (lifecycle owned by <c>MultiplayerTab</c>,
    /// since it's gated on tab visibility) can authenticate its <c>hello</c>
    /// frame with the same token the room socket uses.
    /// </summary>
    public string? SessionToken => _config.Multiplayer.SessionToken.NullIfEmpty();

    /// <summary>
    /// True once the user has both signed in AND entered a lobby. The
    /// launcher's "Start Game" button is gated by this so we never
    /// spawn AoE3 from outside a lobby context (the match-report POST
    /// at the end needs the lobby id). The actual game-network
    /// connectivity is the user's responsibility (Radmin VPN) — the
    /// launcher just orchestrates the meta layer. (Pre-Radmin: this
    /// used to be called IsP2pBridgeReady when an in-process n2n
    /// bridge had to come up before launch; renamed because the gate
    /// is now purely "are we in a lobby?".)
    /// </summary>
    public bool IsInLobby => Lobby != LobbyStatus.Idle;

    public MultiplayerSession(LauncherConfig config)
    {
        _config = config;
        var lobbyUrl = HarnessMode.LobbyUrl ?? _config.Multiplayer.LobbyBaseUrl;
        if (HarnessMode.LobbyUrl != null) DiagnosticLog.Write($"HARNESS lobby url: {lobbyUrl}");
        Api = new LobbyApiClient(lobbyUrl, _config.Multiplayer.SessionToken.NullIfEmpty());
        // Passed on only for the token this session still holds: a request sent before a
        // re-sign-in can come back 401 after it, and must not sign the fresh session out.
        // Deciding what a rejection means (sign out now, or after the match) needs the tab's
        // match phase, which this class does not know.
        Api.SessionRejected += token =>
        {
            if (IsCurrentSession(token)) SessionRejected?.Invoke(this, EventArgs.Empty);
            else
                // Logged, because "the guard fired" and "no rejection happened" looked identical.
                DiagnosticLog.Write(
                    $"Multiplayer session: ignored a rejection of token #{SessionTokenInfo.Fingerprint(token)} — " +
                    $"the session now holds #{SessionTokenInfo.Fingerprint(_config.Multiplayer.SessionToken)} " +
                    $"(status {Status}).");
        };

        // Resume a saved session if the token still has time on it.
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var saved = _config.Multiplayer.SessionToken;
        if (!string.IsNullOrEmpty(saved)
            && _config.Multiplayer.SessionExpiresAt > nowUnix + 60)
        {
            CurrentUser = _config.Multiplayer.CachedUser;
            Status = SessionStatus.SignedIn;
            DiagnosticLog.Write($"Multiplayer session: resumed — {SessionTokenInfo.Describe(saved, nowUnix)}.");
        }
        else if (!string.IsNullOrEmpty(saved))
        {
            DiagnosticLog.Write(
                $"Multiplayer session: not resumed — {SessionTokenInfo.Describe(saved, nowUnix)} " +
                $"(stored: {SessionTokenInfo.DescribeExpiry(nowUnix, _config.Multiplayer.SessionExpiresAt)}).");
        }
        else
        {
            DiagnosticLog.Write("Multiplayer session: none saved.");
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (RoomSocket != null)
        {
            await RoomSocket.DisposeAsync();
            RoomSocket = null;
        }
        Api.Dispose();
    }

    // -------- Auth ------------------------------------------------------

    public async Task<DeviceFlowStart> StartSignInAsync(CancellationToken ct = default)
    {
        Status = SessionStatus.SigningIn;
        LastError = null;
        Raise();
        try
        {
            return await Api.StartDeviceFlowAsync(ct);
        }
        catch
        {
            // It used to stay SigningIn for good when this request failed — nothing put it back.
            RestoreAfterFailedSignIn("the sign-in could not start");
            throw;
        }
    }

    public async Task<DeviceFlowComplete> CompleteSignInAsync(
        DeviceFlowStart start,
        CancellationToken ct = default)
    {
        try
        {
            var done = await Api.PollDeviceFlowAsync(
                start.PollHandle,
                start.IntervalSeconds,
                TimeSpan.FromSeconds(start.ExpiresInSeconds > 0 ? Math.Max(60, start.ExpiresInSeconds) : 900),
                ct);

            _config.Multiplayer.SessionToken = done.Token;
            _config.Multiplayer.SessionExpiresAt = done.ExpiresAt;
            _config.Multiplayer.CachedUser = done.User;
            _config.Save();

            CurrentUser = done.User;
            Status = SessionStatus.SignedIn;
            MultiplayerTelemetry.Bump(MultiplayerTelemetry.SignInSucceeded);
            DiagnosticLog.Write(
                $"Multiplayer session: signed in as '{done.User?.DiscordUsername}' — " +
                $"{SessionTokenInfo.Describe(done.Token, DateTimeOffset.UtcNow.ToUnixTimeSeconds())}.");
            Raise();
            return done;
        }
        catch
        {
            RestoreAfterFailedSignIn("the sign-in did not complete");
            throw;
        }
    }

    /// <summary>
    /// A sign-in that did not finish leaves the session as it found it. It used to land on
    /// SignedOut whatever was there before — so cancelling a sign-in started to RENEW a session
    /// (the launcher offers that before a room when the token is about to expire) signed the
    /// player out of a session that still had hours on it, while the token stayed on disk and came
    /// back on the next launch. A still-valid token means signed in; anything else, signed out.
    /// </summary>
    private void RestoreAfterFailedSignIn(string why)
    {
        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        var token = _config.Multiplayer.SessionToken;
        if (!string.IsNullOrEmpty(token) && _config.Multiplayer.SessionExpiresAt > nowUnix + 60)
        {
            CurrentUser = _config.Multiplayer.CachedUser;
            Status = SessionStatus.SignedIn;
            Api.SetSessionToken(token);
            DiagnosticLog.Write(
                $"Multiplayer session: {why}; keeping the session that was signed in " +
                $"({SessionTokenInfo.Describe(token, nowUnix)}).");
        }
        else
        {
            Status = SessionStatus.SignedOut;
        }
        Raise();
    }

    // -------- Renewal ---------------------------------------------------

    /// <summary>When the session token expires, in Unix seconds (0 = none).</summary>
    public long SessionExpiresAt => _config.Multiplayer.SessionExpiresAt;

    /// <summary>
    /// The session token was renewed. Carries the new token, for sockets that will present it at
    /// their next hello (the global chat; the room socket is handled here). Raised on the thread the
    /// renewal completed on.
    /// </summary>
    public event EventHandler<string>? SessionRefreshed;

    private Task<bool>? _refreshInFlight;
    private long _lastRefreshAttemptUnix;
    private long _refreshUnsupportedUntilUnix;

    /// <summary>
    /// Renews the session token when <see cref="SessionRefreshPolicy"/> says it is due. True when a
    /// new token was adopted. One renewal at a time: a second caller gets the one in flight.
    /// </summary>
    /// <param name="why">For the log — "periodic check", "before entering a room"…</param>
    public Task<bool> TryRefreshAsync(string why, CancellationToken ct = default)
    {
        if (_refreshInFlight is { IsCompleted: false } running) return running;
        var token = _config.Multiplayer.SessionToken;
        if (Status != SessionStatus.SignedIn || string.IsNullOrEmpty(token)) return Task.FromResult(false);

        var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        if (!SessionRefreshPolicy.IsDue(
                nowUnix, _config.Multiplayer.SessionExpiresAt, _lastRefreshAttemptUnix, _refreshUnsupportedUntilUnix))
            return Task.FromResult(false);

        _lastRefreshAttemptUnix = nowUnix;
        return _refreshInFlight = RefreshCoreAsync(why, token, ct);
    }

    private async Task<bool> RefreshCoreAsync(string why, string sentToken, CancellationToken ct)
    {
        try
        {
            var done = await Api.RefreshSessionAsync(ct);
            var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (done == null)
            {
                _refreshUnsupportedUntilUnix = nowUnix + (long)SessionRefreshPolicy.RetryUnsupportedAfter.TotalSeconds;
                DiagnosticLog.Write(
                    $"Multiplayer session: the server has no /auth/refresh yet (an older backend) — the session " +
                    $"ends as it always has: {SessionTokenInfo.DescribeExpiry(nowUnix, _config.Multiplayer.SessionExpiresAt)}.");
                return false;
            }

            // The player may have signed out, or in again, while this was in flight. A token for a
            // session that is no longer this one must not replace the one that is.
            if (!IsCurrentSession(sentToken))
            {
                DiagnosticLog.Write(
                    $"Multiplayer session: dropped a renewal of token #{SessionTokenInfo.Fingerprint(sentToken)} — " +
                    "the session changed while it was in flight.");
                return false;
            }

            _config.Multiplayer.SessionToken = done.Token;
            _config.Multiplayer.SessionExpiresAt = done.ExpiresAt;
            if (done.User != null && !string.IsNullOrEmpty(done.User.Id))
            {
                _config.Multiplayer.CachedUser = done.User;
                CurrentUser = done.User;
            }
            _config.Save();
            Api.SetSessionToken(done.Token);
            // A host's room socket hellos with the session token; a guest's rides a single-use
            // join token that renewing does not touch.
            RoomSocket?.UpdateCredential(done.Token);

            DiagnosticLog.Write(
                $"Multiplayer session: renewed ({why}) — #{SessionTokenInfo.Fingerprint(sentToken)} → " +
                $"{SessionTokenInfo.Describe(done.Token, nowUnix)}.");
            SessionRefreshed?.Invoke(this, done.Token);
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (LobbyApiException ex)
        {
            // A 401 has already gone through SessionRejected (the token is dead); this only logs.
            DiagnosticLog.Write($"Multiplayer session: renewal failed ({why}) — HTTP {ex.Status} {ex.Code}: {ex.Message}");
            return false;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Multiplayer session: renewal failed ({why}) — {ex.Message}");
            return false;
        }
    }

    /// <summary>
    /// The server refused the session token (a 401 to a request that carried it). Raised on the
    /// thread the request completed on; the caller decides when to <see cref="ExpireSession"/>.
    /// </summary>
    public event EventHandler? SessionRejected;

    /// <summary>Whether <paramref name="token"/> is the session this launcher is signed in with.</summary>
    internal bool IsCurrentSession(string? token) =>
        Status == SessionStatus.SignedIn
        && !string.IsNullOrEmpty(token)
        && string.Equals(token, _config.Multiplayer.SessionToken, StringComparison.Ordinal);

    /// <summary>The player chose to sign out.</summary>
    public void SignOut() => SignOutCore(reason: null);

    /// <summary>
    /// The server no longer accepts this session — it expired, or the server's signing key
    /// changed. Signs out exactly as <see cref="SignOut"/> does, and leaves <paramref name="reason"/>
    /// in <see cref="LastError"/> so the sign-in panel says why, instead of the player finding a
    /// chat stuck on "Connecting…" with nothing to explain it.
    /// </summary>
    public void ExpireSession(string reason) => SignOutCore(reason);

    private void SignOutCore(string? reason)
    {
        DiagnosticLog.Write(
            $"Multiplayer session: signed out ({(reason == null ? "by the player" : "the server refused the session")}) — " +
            $"{SessionTokenInfo.Describe(_config.Multiplayer.SessionToken, DateTimeOffset.UtcNow.ToUnixTimeSeconds())}.");
        // Set BEFORE the state change is raised: the sign-in panel reads it while repainting.
        if (reason != null) LastError = reason;
        _config.Multiplayer.SessionToken = "";
        _config.Multiplayer.SessionExpiresAt = 0;
        _config.Multiplayer.CachedUser = null;
        _config.Save();

        Api.SetSessionToken(null);
        CurrentUser = null;
        Status = SessionStatus.SignedOut;

        // Signing out ends any room membership too. This used to clear the token and
        // the user and leave Lobby/CurrentLobbyId exactly as they were, so signing out
        // from inside a room and back in left the session still claiming that room —
        // and JoinLobbyAsync's Idle guard then refused every join for the rest of the
        // process. Nothing server-side survives a sign-out either, so the local state
        // must not.
        var orphan = RoomSocket;
        CurrentLobbyId = null;
        CurrentLobbyTitle = null;
        RoomSocket = null;
        Lobby = LobbyStatus.Idle;
        Raise();
        if (orphan != null) _ = orphan.DisposeAsync().AsTask();
    }

    // -------- Lobby flow ------------------------------------------------

    /// <summary>
    /// Full join flow: REST /join with the backend, then open the room
    /// WebSocket. Returns once the WS hello has been sent — incoming
    /// room_state, member_*, chat events arrive via the
    /// <see cref="RoomSocket"/> event after.
    /// </summary>
    public async Task<JoinLobbyResponse> JoinLobbyAsync(
        string lobbyId,
        string modCombinedHash,
        string? password,
        string? title = null,
        bool asSpectator = false,
        CancellationToken ct = default)
    {
        if (Status != SessionStatus.SignedIn) throw new InvalidOperationException("Sign in first.");
        if (Lobby != LobbyStatus.Idle) throw new InvalidOperationException("Leave the current lobby first.");

        Lobby = LobbyStatus.Joining;
        LastError = null;
        Raise();

        try
        {
            var join = await Api.JoinLobbyAsync(lobbyId, new JoinLobbyRequest
            {
                ModCombinedHash = modCombinedHash,
                Password = password,
                // The server REFUSES this when no watching seat is free rather than seating
                // the asker as a player, so a race with another watcher surfaces as an error
                // instead of quietly putting somebody into the match.
                AsSpectator = asSpectator,
            }, ct);

            await OpenRoomSocketAsync(lobbyId);
            CurrentLobbyId = lobbyId;
            CurrentLobbyTitle = string.IsNullOrWhiteSpace(title) ? null : title;
            Lobby = LobbyStatus.InLobby;
            MultiplayerTelemetry.Bump(MultiplayerTelemetry.LobbyJoined);
            Raise();
            return join;
        }
        catch (Exception ex)
        {
            LastError = ex.Message;
            Lobby = LobbyStatus.Idle;
            Raise();
            throw;
        }
    }

    /// <summary>
    /// Asks another room whether it would let us in, from inside this one and without touching it:
    /// nothing here changes, and the refusal comes out as the exception. Returning means yes
    /// (<see cref="JoinPrecheck.WouldBeLetIn"/>). True when the server also gave us the seat, because
    /// it no longer had us in the room we are in.
    /// </summary>
    public async Task<bool> AskToJoinAsync(
        string lobbyId, string modCombinedHash, string? password, bool asSpectator = false, CancellationToken ct = default)
    {
        try
        {
            await Api.JoinLobbyAsync(lobbyId, new JoinLobbyRequest
            {
                ModCombinedHash = modCombinedHash,
                Password = password,
                AsSpectator = asSpectator,
            }, ct);
            return true;
        }
        catch (LobbyApiException ex) when (JoinPrecheck.WouldBeLetIn(ex))
        {
            return false;
        }
    }

    /// <summary>
    /// Variant for the host: REST /lobbies has already created the room
    /// row in the backend; we just need to open the room WS with our
    /// JWT, as a guest does.
    /// </summary>
    public async Task EnterHostedLobbyAsync(
        CreateLobbyResponse created,
        string? title = null,
        CancellationToken ct = default)
    {
        if (Status != SessionStatus.SignedIn) throw new InvalidOperationException("Sign in first.");

        DiagnosticLog.Write($"EnterHostedLobbyAsync: starting for lobby {created.Id}");
        Lobby = LobbyStatus.Joining;
        Raise();

        try
        {
            DiagnosticLog.Write($"EnterHostedLobbyAsync: opening WS for {created.Id}");
            await OpenRoomSocketAsync(created.Id);
            CurrentLobbyId = created.Id;
            CurrentLobbyTitle = string.IsNullOrWhiteSpace(title) ? null : title;
            Lobby = LobbyStatus.InLobby;
            MultiplayerTelemetry.Bump(MultiplayerTelemetry.LobbyCreated);
            Raise();
            DiagnosticLog.Write($"EnterHostedLobbyAsync: InLobby state for {created.Id}");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"EnterHostedLobbyAsync FAILED for {created.Id}: {ex.GetType().Name}: {ex.Message}");
            LastError = ex.Message;
            Lobby = LobbyStatus.Idle;
            Raise();
            throw;
        }
    }

    /// <summary>
    /// Clears a room the SERVER already closed — locally, with no REST call.
    ///
    /// <para>For a terminal close on the room socket (<c>4404</c>/<c>4006</c>: the room is gone;
    /// <c>4002</c>/<c>4004</c>: our membership is). There is nothing to tell the server — it is the
    /// one that closed it — and calling <c>/leave</c> for a host would re-stamp the room's
    /// <c>closed_at</c> and re-finalise its Discord post. The same local clear the drift branch of
    /// <see cref="LeaveCurrentLobbyAsync"/> and <see cref="SignOut"/> perform; leaving the session
    /// as it was is the zombie room this exists to end.</para>
    /// </summary>
    public void DropClosedLobby(string why)
    {
        if (Lobby == LobbyStatus.Idle) return;
        DiagnosticLog.Write(
            $"MultiplayerSession: dropping room {CurrentLobbyId ?? "(no id)"} locally - {why}.");
        var orphan = RoomSocket;
        CurrentLobbyId = null;
        CurrentLobbyTitle = null;
        RoomSocket = null;
        Lobby = LobbyStatus.Idle;
        Raise();
        if (orphan != null) _ = orphan.DisposeAsync().AsTask();
    }

    /// <param name="why">Who asked — logged, because a bundle could not tell the player's own
    /// leave (or window close) from a server close: both ended in the same 4006.</param>
    public async Task LeaveCurrentLobbyAsync(CancellationToken ct = default, string why = "unspecified")
    {
        if (Lobby == LobbyStatus.Idle) return;

        // THE RECOVERY PATH MAY NEVER REFUSE TO RECOVER. This used to read
        // `Lobby == Idle || CurrentLobbyId == null`, phrased as "nothing to do" —
        // but the second half really said "if the two fields have drifted apart,
        // return silently and leave them drifted". Since this is the ONLY thing in
        // the codebase that puts Lobby back to Idle outside a failed join, a single
        // drift (see the detached-socket note in OnFrame, or a SignOut) wedged the
        // session for the rest of the process: every join threw before reaching the
        // catch that would have reset it. Claiming a room with no id is exactly the
        // state that needs clearing, so clear it — there is simply no id to tell the
        // server about, and the server already believes we left.
        if (CurrentLobbyId == null)
        {
            DiagnosticLog.Write(
                $"MultiplayerSession.Leave: state drifted (Lobby={Lobby}, no lobby id) — clearing locally.");
            var orphan = RoomSocket;
            CurrentLobbyTitle = null;
            RoomSocket = null;
            Lobby = LobbyStatus.Idle;
            Raise();
            if (orphan != null) _ = orphan.DisposeAsync().AsTask();
            return;
        }

        var lobbyId = CurrentLobbyId;
        var socket = RoomSocket;
        DiagnosticLog.Write($"Leaving room {lobbyId} ({why}) — Lobby={Lobby}.");

        // Optimistic UI transition first — the user sees the room
        // collapse and the lobby list reappear within a single frame.
        CurrentLobbyId = null;
        CurrentLobbyTitle = null;
        RoomSocket = null;
        Lobby = LobbyStatus.Idle;
        Raise();

        // The socket stays UP until the server has our /leave — it decides host migration and
        // whether a walkout is recorded from the order the two arrive in — but it must not
        // reconnect afterwards: for a host alone in the room this /leave closes the room, the
        // socket gets 4006, and the retry loop used to chase 4404s until the dispose below.
        socket?.EndAfterThisConnection();

        // The REST /leave call is the only thing that matters for
        // server-side cleanup — it marks the lobby `closed` and
        // notifies the other members via the room WS. We await it so
        // MainWindow.OnClosing can guarantee the backend received the
        // message before the launcher process exits.
        try
        {
            var started = Environment.TickCount64;
            await Api.LeaveLobbyAsync(lobbyId, ct);
            DiagnosticLog.Write($"REST /leave ok in {Environment.TickCount64 - started} ms.");
        }
        catch (LobbyApiException ex)
        {
            DiagnosticLog.Write($"MultiplayerSession.Leave: REST returned {ex.Code}: {ex.Message}");
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"MultiplayerSession.Leave: REST failed: {ex.Message}");
        }

        // Local WS close is fire-and-forget — runtime closes the
        // socket on process exit anyway.
        if (socket != null) _ = socket.DisposeAsync().AsTask();
    }

    private async Task OpenRoomSocketAsync(string lobbyId)
    {
        var token = _config.Multiplayer.SessionToken;
        if (string.IsNullOrEmpty(token))
            throw new InvalidOperationException("Session token missing — sign in again.");

        if (RoomSocket != null)
        {
            // Creating a room from inside another one: the old socket goes without a /leave (the
            // server closes that room itself when the new one is created). Said here, because the
            // old socket's last 4006 otherwise looks exactly like a server closing a live room.
            DiagnosticLog.Write(
                $"OpenRoomSocketAsync: replacing the socket of {CurrentLobbyId ?? "(no id)"} without a /leave.");
            await RoomSocket.DisposeAsync();
            RoomSocket = null;
        }

        var wsUri = LobbyWebSocket.BuildWsUri(Api.BaseUri, $"lobbies/{lobbyId}/ws");
        DiagnosticLog.Write($"OpenRoomSocketAsync: WS URI {wsUri}");
        var sock = new LobbyWebSocket(wsUri, token);
        sock.FrameReceived += OnFrame;
        // Which room, and whether it is still ours: the tab logs the current socket's events, so
        // this is the only trace of a socket the session has already left behind.
        sock.Disconnected += (s, reason) => DiagnosticLog.Write(
            $"Room WS disconnected ({lobbyId}{(ReferenceEquals(s, RoomSocket) ? "" : ", no longer the current room")}): {reason}"
            + (reason.StartsWith("server_close:", StringComparison.Ordinal)
               && (s as LobbyWebSocket)?.LastCloseDescription is { } why ? $" '{why}'" : ""));
        sock.Reconnecting += (s, next) =>
        {
            if (!ReferenceEquals(s, RoomSocket))
                DiagnosticLog.Write($"Room WS reconnecting ({lobbyId}, no longer the current room) {next}");
        };
        RoomSocket = sock;
        sock.Start();
        DiagnosticLog.Write($"OpenRoomSocketAsync: WS started for {lobbyId}");
    }

    private void OnFrame(object? sender, LobbyWebSocket.FrameReceivedEventArgs e)
    {
        // A DETACHED socket may not write state. This handler is subscribed in
        // OpenRoomSocketAsync and never unsubscribed, it runs on the WS pump thread
        // (unlike MultiplayerTab.OnRoomFrame, which marshals), and DisposeAsync only
        // aborts the socket — so a frame decoded moments before a leave can still be
        // delivered afterwards. Without this guard, pressing Leave DURING a countdown
        // let the pump write Lobby = InGame right after LeaveCurrentLobbyAsync had set
        // Idle and nulled CurrentLobbyId, landing on (InGame, null): a pair that the
        // recovery path itself then refused to repair, so every later join threw
        // "Leave the current lobby first." until the launcher was restarted.
        if (!ReferenceEquals(sender, RoomSocket)) return;

        // Reflect a few high-level transitions in our public state so
        // the UI doesn't need to introspect raw frames for navigation
        // decisions. Chat lines, member ready toggles etc. are left to
        // the UI to interpret directly via the FrameReceived event.
        if (e.Type == "game_started")
        {
            Lobby = LobbyStatus.InGame;
            Raise();
        }
    }

    private void Raise() => StateChanged?.Invoke(this, EventArgs.Empty);
}

file static class StringExt
{
    public static string? NullIfEmpty(this string s) =>
        string.IsNullOrEmpty(s) ? null : s;
}
