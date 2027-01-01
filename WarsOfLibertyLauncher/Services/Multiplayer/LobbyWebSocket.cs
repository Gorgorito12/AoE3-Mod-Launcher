using System;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Thin wrapper over <see cref="ClientWebSocket"/> for the lobby room
/// WebSocket. Encapsulates:
///   * URL construction (Worker's https→wss, /lobbies/:id/ws).
///   * Auth: sends the first <c>hello</c> frame with the session JWT,
///     at every connection.
///   * A background receive loop that surfaces every frame via the
///     <see cref="FrameReceived"/> event on the UI thread (the event
///     itself fires on a background thread; callers marshal back as
///     they would for any other async event).
///   * Auto-reconnect with exponential backoff up to 30 s.
///   * 30-second ping heartbeat (matches Worker's 90-second idle kick).
///
/// One instance per lobby session. <see cref="DisposeAsync"/> cleanly
/// closes the socket and stops reconnect attempts; <see cref="StopReconnect"/> stops them and
/// keeps the object; <see cref="EndAfterThisConnection"/> lets the current connection finish and
/// then stops; <see cref="IsStopped"/> says whether it will ever reconnect again.
///
/// Every event is raised per SUBSCRIBER (<see cref="SafeEvents"/>): one that throws neither
/// silences the next nor escapes into the pump, where it used to kill reconnection for good.
/// </summary>
public sealed class LobbyWebSocket : IAsyncDisposable
{
    public sealed class FrameReceivedEventArgs : EventArgs
    {
        public required string Type { get; init; }
        public required JsonElement Json { get; init; }
    }

    public event EventHandler<FrameReceivedEventArgs>? FrameReceived;
    public event EventHandler<string>? Disconnected;     // arg = reason
    public event EventHandler<string>? Reconnecting;     // arg = next attempt label

    private readonly Uri _uri;
    /// <summary>
    /// What the NEXT hello carries: the session's own token, for a host and a guest alike. Never the
    /// <c>join_token</c> that <c>/join</c> answers with: that one is spent by the first hello, and a guest
    /// whose connection dropped for a second was refused (4002) and lost the room. Mutable for one reason: a renewed session token (see
    /// <see cref="UpdateCredential"/>). The JWT is checked only at hello, so the connection that is
    /// open keeps working on the old one; a reconnect must not present a token that has expired.
    /// </summary>
    private volatile string _credential;
    private readonly CancellationTokenSource _cts = new();

    private ClientWebSocket? _ws;
    private Task? _runLoop;
    private int _attempt = 0;

    /// <summary>
    /// How long a connection has to survive before it counts as a success worth resetting the
    /// backoff for.
    ///
    /// <para>The reset used to happen the moment <c>ConnectAsync</c> returned, on the reasonable-
    /// sounding theory that reaching the server means the trouble is over. It is not: the backend
    /// accepts the upgrade and THEN closes with a code — <c>4404 lobby_not_found</c> for a room
    /// that no longer exists — so every attempt "succeeded", the counter went back to zero, and
    /// the exponential backoff never left its first step. Measured on a real client: about two
    /// hundred reconnects in five minutes, roughly one a second, ending only because the player
    /// closed the window.</para>
    ///
    /// <para>Terminal close codes are also handled by name a layer up, which is the better fix
    /// for the cases we can enumerate. This is the one that covers the ones we cannot.</para>
    /// </summary>
    private const long StableConnectionMs = 5000;

    public LobbyWebSocket(Uri wsUri, string credential)
    {
        _uri = wsUri;
        _credential = credential;
    }

    /// <summary>
    /// Whether a frame sent now would actually leave. <see cref="SendRawAsync"/> drops a frame in
    /// silence when the socket is not open, which made a log line saying "reporting X" look the same
    /// whether X went out or not.
    /// </summary>
    public bool IsOpen => _ws?.State == WebSocketState.Open;

    /// <summary>
    /// The description the server gave with its last close frame (<c>replaced</c>, <c>idle</c>,
    /// <c>lobby_closed</c>…), or null. Kept beside <see cref="Disconnected"/>'s reason rather than in
    /// it: that reason stays exactly <c>server_close:NNNN</c>, which <see cref="RoomSocketClose"/>
    /// matches as a whole string.
    /// </summary>
    public string? LastCloseDescription { get; private set; }

    /// <summary>
    /// Present <paramref name="credential"/> at the next hello.
    /// </summary>
    public void UpdateCredential(string credential)
    {
        if (string.IsNullOrEmpty(credential)) return;
        _credential = credential;
    }

    /// <summary>Compose a wss URL from the Worker base URL + a relative path.</summary>
    public static Uri BuildWsUri(Uri httpsBase, string relativePath)
    {
        // ws:// over http://, wss:// over https://. The Worker is always
        // HTTPS in production, but local `wrangler dev` runs HTTP.
        var scheme = httpsBase.Scheme == Uri.UriSchemeHttps ? "wss" : "ws";
        var b = new UriBuilder(httpsBase)
        {
            Scheme = scheme,
            Path = (httpsBase.AbsolutePath.TrimEnd('/') + "/" + relativePath.TrimStart('/')).TrimStart('/'),
        };
        return b.Uri;
    }

    public void Start()
    {
        if (_runLoop != null) return;
        _runLoop = Task.Run(() => RunLoopAsync(_cts.Token));
    }

    /// <summary>
    /// Stop reconnecting, but keep the object.
    ///
    /// <para>For the one case where the room is gone for a REASON — the backend closes it
    /// after a reported match and shuts the socket with 4007. The reconnect loop cannot
    /// tell that from a dropped connection, so it kept retrying, forever, backing off to
    /// 30 s: the lobby window survived with a dead chat, live buttons and a socket
    /// pointing at a room that no longer existed.</para>
    ///
    /// <para>Deliberately NOT <see cref="DisposeAsync"/> and deliberately not paired with
    /// nulling the caller's reference: dropping the socket object raises the session state
    /// change that tears the lobby window down, and the window is exactly what has to stay
    /// up to show the result. This kills the retries and nothing else.</para>
    /// </summary>
    /// <summary>The room socket's address, so a log line can say which room it belonged to.</summary>
    public Uri Uri => _uri;

    private volatile bool _endAfterThisConnection;

    /// <summary>
    /// Let the current connection run, but do not reconnect when it ends.
    ///
    /// <para>For a LEAVE. The session calls this before its REST <c>/leave</c>: for a host alone
    /// in the room that call closes the room server-side, our still-open socket then gets
    /// <c>4006</c>, and the reconnect loop used to back off and retry into <c>4404</c>s until the
    /// dispose finally landed. Deliberately not an abort or a dispose: the server decides host
    /// migration — and whether a walkout is recorded — from the <c>/leave</c> arriving BEFORE the
    /// socket closes, so the socket has to stay up until then.</para>
    /// </summary>
    public void EndAfterThisConnection() => _endAfterThisConnection = true;

    private void RaiseDisconnected(string reason)
        => SafeEvents.Raise(Disconnected, this, reason, ex => ReportHandlerError(nameof(Disconnected), ex));

    private static void ReportHandlerError(string eventName, Exception ex)
        => DiagnosticLog.Write($"LobbyWebSocket: a {eventName} handler threw — {ex.GetType().Name}: {ex.Message}");

    public void StopReconnect()
    {
        try { _cts.Cancel(); } catch { /* already disposed */ }
        try { _ws?.Abort(); } catch { /* socket already dying */ }
    }

    /// <summary>
    /// Whether this socket will never reconnect again — stopped or disposed.
    ///
    /// <para>Read by the tab so a socket WE stopped (a terminal close, a leave, a swap to another
    /// room) never paints "Reconnecting…": the abort that stopping causes raises one last
    /// <see cref="Disconnected"/>, and it is not a dropped connection. Safe after
    /// <see cref="DisposeAsync"/> — reading <see cref="CancellationTokenSource.IsCancellationRequested"/>
    /// on a disposed source does not throw, and that is pinned.</para>
    /// </summary>
    public bool IsStopped => _cts.IsCancellationRequested;

    public ValueTask DisposeAsync()
    {
        // Aggressive close: cancel the loop's CTS and Abort the socket
        // directly instead of doing CloseOutputAsync. The polite close
        // frame was adding ~2 s to every Leave because Workers' WS
        // doesn't always echo back promptly; we don't care since the
        // REST /leave call already told the server we're gone.
        try { _cts.Cancel(); } catch { /* already disposed */ }
        try { _ws?.Abort(); } catch { /* socket already dying */ }
        try { _ws?.Dispose(); } catch { /* ditto */ }
        try { _cts.Dispose(); } catch { /* ditto */ }
        // _runLoop is left to its own devices — it'll see the
        // cancelled token on its next iteration and return. Awaiting
        // it here added latency without giving us anything we could
        // act on (we're disposing).
        return ValueTask.CompletedTask;
    }

    /// <summary>
    /// Send an arbitrary frame. Caller passes a serialisable object — we
    /// JSON-encode and write it on the wire. Safe to call concurrently:
    /// a single semaphore serialises socket writes.
    /// </summary>
    public Task SendAsync(object payload, CancellationToken ct = default) =>
        SendRawAsync(JsonSerializer.Serialize(payload), ct);

    /// <param name="mentions">Ids the global chat's line names with "@"; a room's chat has none.</param>
    /// <param name="replyTo">The id of the message it answers, still in that chat.</param>
    public Task SendChatAsync(string body, IReadOnlyList<string>? mentions = null, string? replyTo = null, CancellationToken ct = default) =>
        SendAsync(ChatFrame(body, mentions, replyTo), ct);

    /// <summary>The frame of a chat line. What it does not have is left out, not sent as null.</summary>
    internal static Dictionary<string, object> ChatFrame(string body, IReadOnlyList<string>? mentions, string? replyTo)
    {
        var frame = new Dictionary<string, object> { ["type"] = "chat", ["body"] = body };
        if (mentions is { Count: > 0 }) frame["mentions"] = mentions;
        if (!string.IsNullOrEmpty(replyTo)) frame["reply_to"] = replyTo;
        return frame;
    }

    public Task SendReadyAsync(bool ready, CancellationToken ct = default) =>
        SendAsync(new { type = "ready", ready }, ct);

    public Task SendStartAsync(CancellationToken ct = default) =>
        SendAsync(new { type = "start_game" }, ct);

    /// <summary>
    /// Host-only: ask the DO to cancel the active game. Triggers a
    /// <c>game_cancelled</c> broadcast back to every member so each
    /// client kills its AoE3 process and unlocks the room popup.
    /// Reuses the existing WS — no extra HTTP round-trip.
    /// </summary>
    public Task SendCancelGameAsync(string reason = "host_cancelled", CancellationToken ct = default) =>
        SendAsync(new { type = "cancel_game", reason }, ct);

    /// <summary>Host tells the server its game process exited so the room reverts
    /// from in_game → open (no grace window; the game actually ended).</summary>
    public Task SendGameEndedAsync(CancellationToken ct = default) =>
        SendAsync(new { type = "game_ended" }, ct);

    /// <summary>
    /// This machine's own Age of Empires III closed while the match was running.
    ///
    /// <para><b>Not the same frame as <see cref="SendGameEndedAsync"/>, and not the same
    /// claim.</b> That one is the HOST saying the ROOM is free again. This is any member
    /// saying their own game is gone — which the server cannot see for itself, because the
    /// game is launched re-parented under explorer.exe and therefore outlives the launcher
    /// and is outlived by it. A player who closes the game to dodge a loss keeps his socket
    /// up and, until this existed, looked from the server exactly like somebody still
    /// playing.</para>
    ///
    /// <para><paramref name="secondsIntoMatch"/> is advisory: the server times the row on its
    /// own clock when the frame lands, and stores this only so an operator can spot a broken
    /// one. The client is what an attacker controls, and this feeds a rule that moves
    /// rating.</para>
    /// </summary>
    public Task SendGameExitedAsync(int secondsIntoMatch, CancellationToken ct = default) =>
        SendAsync(new { type = "game_exited", seconds_into_match = secondsIntoMatch }, ct);

    /// <summary>
    /// HOW our game closed, sent a few seconds after <see cref="SendGameExitedAsync"/> once the
    /// recording has been read. The server derives the crash verdict from these four signals
    /// itself (<c>src/elo/crashEvidence.ts</c>); nothing here asserts one. A separate frame on
    /// purpose: the first is a TIMESTAMP the abandonment rule reads and must not wait for any
    /// of this.
    /// </summary>
    public Task SendGameExitEvidenceAsync(GameExitEvidence evidence, CancellationToken ct = default) =>
        SendAsync(new
        {
            type = "game_exit_evidence",
            exit_code = evidence.ExitCode,
            recording_outcome = GameCrashEvidence.WireName(evidence.Recording),
            stopped_by_user = evidence.StoppedByUser,
            crash_event = evidence.Event == null
                ? null
                : new { module = evidence.Event.Module, code = evidence.Event.ExceptionCode },
        }, ct);

    /// <summary>
    /// Report our Radmin VPN IP (26.x) so the server can put it in
    /// <c>room_state</c> / broadcast <c>member_net</c>, letting every peer
    /// ICMP-ping us for the in-game per-player ping column. Sent once we're
    /// actually on the VPN (at match launch), re-sent if it changes.
    /// </summary>
    public Task SendSetRadminIpAsync(string ip, CancellationToken ct = default) =>
        SendAsync(new { type = "set_radmin_ip", ip }, ct);

    /// <summary>
    /// Report our AoE3 profile name so the room can tell which recording slot belongs to which
    /// Discord account — the only link between the two, and the thing that lets a team game be
    /// recorded with real teams instead of everyone on team 0.
    ///
    /// <para><b>Self-reported because it cannot be inferred.</b> The profile name is per MOD and
    /// routinely nothing like the account: measured on one machine, the same person is
    /// <c>Gorgorito12</c> on Discord and <c>Gorgorito</c> / <c>gorgorito</c> / <c>sdfs</c> in
    /// three mods. Everyone in the room is about to read this name off each other's screens
    /// inside AoE3 anyway.</para>
    ///
    /// <para>Same shape as <see cref="SendSetRadminIpAsync"/>: the server stores it on the
    /// member, puts it in <c>room_state</c> and broadcasts <c>member_ingame_name</c>.</para>
    /// </summary>
    public Task SendSetInGameNameAsync(string name, CancellationToken ct = default) =>
        SendAsync(new { type = "set_ingame_name", name }, ct);

    /// <summary>Whether this player's game enters the LAN game by itself (the LAN helper), for the
    /// roster's mark, and whether it also puts him on his own team. An older server answers
    /// unknown_type, which is ignored, or drops the second one.</summary>
    public Task SendSetLanAutoAsync(bool auto, bool team, CancellationToken ct = default) =>
        SendAsync(new { type = "set_lan_auto", auto, team }, ct);

    /// <summary>
    /// Host-only: ask the server to kick a member. The server validates we're
    /// the host, tells the target it was kicked, and closes its socket (the
    /// normal disconnect path then drops it from the roster for everyone).
    /// </summary>
    /// <summary>What this launcher announces in its hello. The server sends <c>direct_message</c> and
    /// <c>friend_update</c> frames only to a launcher that names them, so an older one is never sent
    /// a frame it would not read. <c>achievements_general</c> asks for the notice of a medal under the list
    /// it is in now (design 169); <c>achievements</c> stays for the servers of before.</summary>
    internal static readonly string[] HelloFeatures = { "room_teams", "matchmaking", "room_stake", "achievements", "achievements_general", "direct_messages", "friends", "room_edit", "room_roles" };

    /// <summary>Puts the sender on team 1 or 2 (design 55h); null leaves the teams.</summary>
    public Task SendSetTeamAsync(int? team, CancellationToken ct = default) =>
        SendAsync(new { type = "set_team", team }, ct);

    /// <summary>The host moves another player to team 1 or 2 (design 55h).</summary>
    public Task SendMovePlayerAsync(string userId, int? team, CancellationToken ct = default) =>
        SendAsync(new { type = "move_player", user_id = userId, team }, ct);

    // ---- Design 162. Only a server that said room_edit is ever sent one of these.

    /// <summary>The host splits the players into two even teams, at random.</summary>
    public Task SendShuffleTeamsAsync(CancellationToken ct = default) =>
        SendAsync(new { type = "shuffle_teams" }, ct);

    /// <summary>The host moves several players at once: all of it or none.</summary>
    public Task SendSetTeamsAsync(IReadOnlyDictionary<string, int?> teams, CancellationToken ct = default) =>
        SendAsync(new { type = "set_teams", teams }, ct);

    /// <summary>How those teams would do, told to the host alone. It changes nothing.</summary>
    public Task SendPreviewTeamsAsync(IReadOnlyDictionary<string, int?> teams, CancellationToken ct = default) =>
        SendAsync(new { type = "preview_teams", teams }, ct);

    /// <summary>Trade places with somebody on the other team: done at once for the host, asked for
    /// by anybody else.</summary>
    public Task SendSwapTeamsAsync(string userId, CancellationToken ct = default) =>
        SendAsync(new { type = "swap_teams", user_id = userId }, ct);

    public Task SendSwapAnswerAsync(string from, bool accept, CancellationToken ct = default) =>
        SendAsync(new { type = "swap_answer", from, accept }, ct);

    public Task SendSwapCancelAsync(CancellationToken ct = default) =>
        SendAsync(new { type = "swap_cancel" }, ct);

    // ---- Design 172. Only a server that said room_roles is ever sent one of these.

    /// <summary>The sender plays or observes from now on, in a seat that is free.</summary>
    public Task SendSetRoleAsync(string role, int? team, CancellationToken ct = default) =>
        SendAsync(new { type = "set_role", role, team }, ct);

    /// <summary>Asks the host for a seat to observe, when there is none.</summary>
    public Task SendAskWatchAsync(CancellationToken ct = default) =>
        SendAsync(new { type = "ask_watch" }, ct);

    public Task SendWatchCancelAsync(CancellationToken ct = default) =>
        SendAsync(new { type = "watch_cancel" }, ct);

    /// <summary>The host's yes or no.</summary>
    public Task SendWatchAnswerAsync(string userId, bool accept, CancellationToken ct = default) =>
        SendAsync(new { type = "watch_answer", user_id = userId, accept }, ct);

    /// <summary>The host changes the room while it is open. Only what changes travels: a null is a
    /// field left alone, and an empty password takes the password off.</summary>
    public Task SendRoomSettingsAsync(RoomSettingsRequest r, CancellationToken ct = default)
    {
        var frame = new Dictionary<string, object> { ["type"] = "room_settings" };
        if (r.Title != null) frame["title"] = r.Title;
        if (r.Competitive is { } competitive) frame["competitive"] = competitive;
        if (r.MaxPlayers is { } seats) frame["max_players"] = seats;
        if (r.SpectatorSlots is { } watching) frame["spectator_slots"] = watching;
        if (r.GameRules is { } rules) frame["game_rules"] = rules;
        if (r.FriendsOnly is { } friends) frame["friends_only"] = friends;
        if (r.Password != null) frame["password"] = r.Password;
        return SendAsync(frame, ct);
    }

    public Task SendKickAsync(string userId, CancellationToken ct = default) =>
        SendAsync(new { type = "kick", user_id = userId }, ct);

    /// <summary>
    /// Host-only: rename the room while it's already open. The server validates
    /// (host + 3-80 chars), writes the new name and broadcasts
    /// <c>room_renamed</c> to EVERYONE including us — so the caller must not
    /// paint the new name locally, or host and peers could disagree.
    /// </summary>
    public Task SendRenameRoomAsync(string title, CancellationToken ct = default) =>
        SendAsync(new { type = "rename_room", title }, ct);

    // (Pre-n2n: a SendGameRelayAsync helper here tunneled UDP packets
    //  through the lobby WS when peer-to-peer hole-punching failed.
    //  With n2n the supernode handles all relaying transparently at
    //  the IP layer, so the launcher doesn't need a Worker-side game
    //  relay path anymore. The Worker still understands the frame for
    //  legacy clients but new launchers never send it.)

    // ---------- internals -----------------------------------------

    private readonly SemaphoreSlim _writeLock = new(1, 1);

    private async Task SendRawAsync(string json, CancellationToken ct)
    {
        // ConfigureAwait(false) on both: nothing here touches the UI, and a send started from the
        // UI thread must be able to finish while that thread is blocked — the cancel frame sent
        // while the launcher closes completes during OnClosing's leave wait instead of queuing
        // behind it.
        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var ws = _ws;
            if (ws == null || ws.State != WebSocketState.Open) return;
            var bytes = Encoding.UTF8.GetBytes(json);
            await ws.SendAsync(bytes, WebSocketMessageType.Text, endOfMessage: true, ct).ConfigureAwait(false);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    private async Task RunLoopAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await ConnectAndPumpAsync(ct);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"LobbyWebSocket: pump error: {ex.Message}");
                RaiseDisconnected(ex.Message);
            }

            if (ct.IsCancellationRequested) return;

            // We already said /leave: the room is closing on our own request, and reconnecting
            // would only earn a string of 4404s until the session gets round to disposing us.
            if (_endAfterThisConnection)
            {
                DiagnosticLog.Write($"LobbyWebSocket: not reconnecting {_uri.AbsolutePath} - we left the room.");
                return;
            }

            // Backoff: 1 s, 2 s, 4 s … capped at 30 s.
            //
            // The counter is reset by a connection that LASTED, never by one that merely
            // opened — see StableConnectionMs. Resetting on the upgrade alone is what turned
            // this into a flat 1 req/s loop against a room the server had already deleted.
            var delay = Math.Min(30, 1 << Math.Min(5, _attempt));
            _attempt++;
            SafeEvents.Raise(Reconnecting, this, $"in {delay}s", ex => ReportHandlerError(nameof(Reconnecting), ex));
            try { await Task.Delay(TimeSpan.FromSeconds(delay), ct); }
            catch (OperationCanceledException) { return; }
        }
    }

    private async Task ConnectAndPumpAsync(CancellationToken ct)
    {
        _ws?.Dispose();
        _ws = new ClientWebSocket();
        // A description belongs to the close it came with; a later transport error has none.
        LastCloseDescription = null;
        // Workers' Hibernation API is happy with default subprotocol; no
        // extra headers needed beyond user-agent for politeness.
        _ws.Options.SetRequestHeader("User-Agent", "Aoe3ModLauncher/1.0");
        // Read on the upgrade request: the room socket is refused with 4010 when the build is
        // below the server's minimum, before the room ever sees it.
        _ws.Options.SetRequestHeader(
            "X-Launcher-Version", LauncherUpdateService.CurrentInformationalTag);

        await _ws.ConnectAsync(_uri, ct);
        var connectedAt = Environment.TickCount64;

        // First frame must be hello.
        // `features`: what this launcher understands. `room_teams` (rating v3): it can pick a team
        // in the room, so the server may enforce teams in a competitive 2v2/3v3. Older servers
        // ignore the field.
        var hello = new { type = "hello", token = _credential, features = HelloFeatures };
        await SendRawAsync(JsonSerializer.Serialize(hello), ct);

        // Background heartbeat — ping every 30 s. The Worker idle-kicks
        // at 90 s of silence; one ping per 30 s gives us 3× margin and
        // also keeps any intermediate NAT routes alive.
        using var heartbeatCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var heartbeat = Task.Run(async () =>
        {
            try
            {
                while (!heartbeatCts.IsCancellationRequested)
                {
                    await Task.Delay(TimeSpan.FromSeconds(30), heartbeatCts.Token);
                    try { await SendAsync(new { type = "ping" }, heartbeatCts.Token); }
                    catch { /* fall through to the receive loop's error handling */ }
                }
            }
            catch (OperationCanceledException) { /* expected */ }
        }, heartbeatCts.Token);

        try
        {
            await ReceiveLoopAsync(_ws, ct);
        }
        finally
        {
            // Here rather than after ConnectAsync: by now we know whether the connection was
            // real or whether the server hung up on us the instant it opened.
            if (Environment.TickCount64 - connectedAt >= StableConnectionMs) _attempt = 0;
            heartbeatCts.Cancel();
            try { await heartbeat; } catch { /* ignored */ }
        }
    }

    private async Task ReceiveLoopAsync(ClientWebSocket ws, CancellationToken ct)
    {
        var buffer = new byte[8 * 1024];
        var assembled = new System.IO.MemoryStream();

        while (!ct.IsCancellationRequested)
        {
            WebSocketReceiveResult result;
            try
            {
                result = await ws.ReceiveAsync(buffer, ct);
            }
            catch (Exception ex)
            {
                RaiseDisconnected(ex.Message);
                return;
            }

            if (result.MessageType == WebSocketMessageType.Close)
            {
                LastCloseDescription = string.IsNullOrWhiteSpace(result.CloseStatusDescription)
                    ? null
                    : result.CloseStatusDescription;
                RaiseDisconnected($"server_close:{(int)(result.CloseStatus ?? WebSocketCloseStatus.Empty)}");
                return;
            }

            assembled.Write(buffer, 0, result.Count);
            if (!result.EndOfMessage) continue;

            var json = Encoding.UTF8.GetString(assembled.ToArray());
            assembled.SetLength(0);

            // Parse and dispatch are separate on purpose: a SUBSCRIBER that throws is not a bad
            // frame, and must not cost the subscribers after it their copy.
            FrameReceivedEventArgs frame;
            try
            {
                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                var type = root.TryGetProperty("type", out var t) ? (t.GetString() ?? "") : "";
                frame = new FrameReceivedEventArgs
                {
                    Type = type,
                    Json = root.Clone(),  // detach from `doc` lifetime
                };
            }
            catch (Exception ex)
            {
                DiagnosticLog.Write($"LobbyWebSocket: bad frame ignored: {ex.Message}");
                continue;
            }
            SafeEvents.Raise(FrameReceived, this, frame, ex => ReportHandlerError(nameof(FrameReceived), ex));
        }
    }
}
