using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// Every tournament call the Multiplayer tab makes, as one swappable server.
///
/// <para><b>Why the tab talks to this and not to <see cref="LobbyApiClient"/> directly.</b> The
/// tournament preview has to answer the same calls — the tournaments' and the teams' — with the same shapes and the same
/// refusals, and putting the swap at the SERVER is what lets every confirmation, error notice and
/// refresh in the preview be the production code path rather than an imitation of it. In
/// production it is <see cref="LiveTournamentApi"/>, which only forwards; under
/// <c>--demo-tournaments</c> it is <see cref="PreviewTournamentApi"/>.</para>
///
/// <para>The signatures are <see cref="LobbyApiClient"/>'s, defaults included, so a call site
/// reads the same against either. A tournament call that goes around this — straight to the
/// session's client — would reach the real server from inside the preview, which is why
/// <c>TournamentPreviewTests</c> scans the tab for exactly that.</para>
/// </summary>
internal interface ITournamentApi
{
    Task<TournamentListResponse> ListTournamentsAsync(CancellationToken ct = default);

    Task<TournamentDetail> GetTournamentAsync(string id, CancellationToken ct = default);

    /// <summary>
    /// The private tournament an invite code opens (2026-11-13). The implementation REMEMBERS
    /// the code for the session, so the detail and the entry that follow carry it without every
    /// caller threading it through: a stranger is answered 404 without it.
    /// </summary>
    Task<TournamentByCode> FindTournamentByCodeAsync(string code, CancellationToken ct = default);

    Task<TournamentSummary> CreateTournamentAsync(object req, CancellationToken ct = default);

    Task<TournamentEntryResponse> EnterTournamentAsync(
        string id, object? req = null, CancellationToken ct = default);

    Task<object> WithdrawFromTournamentAsync(string id, string entrantId, CancellationToken ct = default);

    Task<TournamentLobbyResponse> OpenTournamentMatchLobbyAsync(
        string id, string matchId, TournamentLobbyRequest req, CancellationToken ct = default);

    Task<object> OpenTournamentRegistrationAsync(string id, CancellationToken ct = default);

    Task<object> CloseTournamentRegistrationAsync(string id, CancellationToken ct = default);

    Task<object> SeedTournamentAsync(string id, object? req = null, CancellationToken ct = default);

    Task<object> StartTournamentAsync(string id, CancellationToken ct = default);

    Task<object> CancelTournamentAsync(string id, CancellationToken ct = default);

    /// <summary>Delete a draft, cancelled or abandoned tournament with no game played.</summary>
    Task<object> DeleteTournamentAsync(string id, CancellationToken ct = default);

    /// <summary>The OWNER makes it public or private, before the bracket is drawn (2026-11-18).
    /// Going private mints a new code; going public clears it.</summary>
    Task<object> SetTournamentVisibilityAsync(string id, string visibility, CancellationToken ct = default);

    /// <summary>The OWNER renews a private tournament's code; the old one opens nothing after it.</summary>
    Task<object> RenewTournamentCodeAsync(string id, CancellationToken ct = default);

    /// <summary>
    /// The organisers change the date and the note (design 155). Only what the body names changes,
    /// and a null clears it: once the tournament has started the date is refused, so the body then
    /// carries the note alone.
    /// </summary>
    Task<object> EditTournamentAsync(string id, IReadOnlyDictionary<string, object?> changes, CancellationToken ct = default);

    Task<object> AcceptEntrantAsync(string id, string entrantId, CancellationToken ct = default);

    Task<object> RejectEntrantAsync(string id, string entrantId, CancellationToken ct = default);

    Task<object> DisqualifyEntrantAsync(string id, string entrantId, CancellationToken ct = default);

    Task<object> ReplayMatchAsync(string id, string matchId, CancellationToken ct = default);

    Task<object> AwardWalkoverAsync(
        string id, string matchId, string winnerEntrantId, CancellationToken ct = default);

    Task<object> AddTournamentManagerAsync(string id, string userId, CancellationToken ct = default);

    Task<object> RemoveTournamentManagerAsync(string id, string userId, CancellationToken ct = default);

    Task<object> MergeTournamentEntrantsAsync(
        string id, IReadOnlyList<string> entrantIds, string? displayName, CancellationToken ct = default);

    // The TEAM calls ride here too, not on the session's client: in the preview a team
    // invitation sent to the real server would invite a real person.

    Task<MyTeamsResponse> GetMyTeamsAsync(CancellationToken ct = default);

    /// <summary>One team and its members, public: what an invitation shows before it is accepted.</summary>
    Task<TeamSummary> GetTeamAsync(string id, CancellationToken ct = default);

    Task<TeamSummary> CreateTeamAsync(object req, CancellationToken ct = default);

    Task<object> InviteToTeamAsync(string teamId, string userId, CancellationToken ct = default);

    Task<object> AcceptTeamInviteAsync(string inviteId, CancellationToken ct = default);

    Task<object> DeclineTeamInviteAsync(string inviteId, CancellationToken ct = default);

    Task<object> RemoveTeamMemberAsync(string teamId, string userId, CancellationToken ct = default);

    Task<object> DisbandTeamAsync(string teamId, CancellationToken ct = default);

    Task<PlayerSearchResponse> SearchPlayersAsync(string query, CancellationToken ct = default);
}

/// <summary>The real server: forwards every call to the session's client and adds nothing.</summary>
internal sealed class LiveTournamentApi : ITournamentApi
{
    internal LiveTournamentApi(LobbyApiClient client) => Client = client;

    /// <summary>The client this forwards to, so the tab can tell when the session swapped it.</summary>
    internal LobbyApiClient Client { get; }

    public Task<TournamentListResponse> ListTournamentsAsync(CancellationToken ct = default)
        => Client.ListTournamentsAsync(ct);

    /// <summary>Codes this session used, by tournament id. Only the codes a person typed, for
    /// the tournaments they opened with them; forgotten when the launcher closes.</summary>
    private readonly Dictionary<string, string> _codes = new(StringComparer.Ordinal);

    public Task<TournamentDetail> GetTournamentAsync(string id, CancellationToken ct = default)
        => Client.GetTournamentAsync(id, CodeFor(id), ct);

    public async Task<TournamentByCode> FindTournamentByCodeAsync(string code, CancellationToken ct = default)
    {
        var found = await Client.FindTournamentByCodeAsync(code, ct).ConfigureAwait(false);
        if (!string.IsNullOrEmpty(found.Id)) lock (_codes) _codes[found.Id] = code;
        return found;
    }

    private string? CodeFor(string id)
    {
        lock (_codes) return _codes.TryGetValue(id, out var code) ? code : null;
    }

    /// <summary>The entry body with the remembered code added, or the body untouched.</summary>
    internal static object? WithInviteCode(object? body, string? code)
    {
        if (string.IsNullOrEmpty(code)) return body;
        var node = body == null
            ? new System.Text.Json.Nodes.JsonObject()
            : JsonSerializer.SerializeToNode(body) as System.Text.Json.Nodes.JsonObject
              ?? new System.Text.Json.Nodes.JsonObject();
        node["invite_code"] = code;
        return node;
    }

    public Task<TournamentSummary> CreateTournamentAsync(object req, CancellationToken ct = default)
        => Client.CreateTournamentAsync(req, ct);

    public Task<TournamentEntryResponse> EnterTournamentAsync(
        string id, object? req = null, CancellationToken ct = default)
        => Client.EnterTournamentAsync(id, WithInviteCode(req, CodeFor(id)), ct);

    public Task<object> WithdrawFromTournamentAsync(string id, string entrantId, CancellationToken ct = default)
        => Client.WithdrawFromTournamentAsync(id, entrantId, ct);

    public Task<TournamentLobbyResponse> OpenTournamentMatchLobbyAsync(
        string id, string matchId, TournamentLobbyRequest req, CancellationToken ct = default)
        => Client.OpenTournamentMatchLobbyAsync(id, matchId, req, ct);

    public Task<object> OpenTournamentRegistrationAsync(string id, CancellationToken ct = default)
        => Client.OpenTournamentRegistrationAsync(id, ct);

    public Task<object> CloseTournamentRegistrationAsync(string id, CancellationToken ct = default)
        => Client.CloseTournamentRegistrationAsync(id, ct);

    public Task<object> SeedTournamentAsync(string id, object? req = null, CancellationToken ct = default)
        => Client.SeedTournamentAsync(id, req, ct);

    public Task<object> StartTournamentAsync(string id, CancellationToken ct = default)
        => Client.StartTournamentAsync(id, ct);

    public Task<object> CancelTournamentAsync(string id, CancellationToken ct = default)
        => Client.CancelTournamentAsync(id, ct);

    public Task<object> DeleteTournamentAsync(string id, CancellationToken ct = default)
        => Client.DeleteTournamentAsync(id, ct);

    public Task<object> SetTournamentVisibilityAsync(string id, string visibility, CancellationToken ct = default)
        => Client.SetTournamentVisibilityAsync(id, visibility, ct);

    public Task<object> RenewTournamentCodeAsync(string id, CancellationToken ct = default)
        => Client.RenewTournamentCodeAsync(id, ct);

    public Task<object> EditTournamentAsync(string id, IReadOnlyDictionary<string, object?> changes, CancellationToken ct = default)
        => Client.EditTournamentAsync(id, changes, ct);

    public Task<object> AcceptEntrantAsync(string id, string entrantId, CancellationToken ct = default)
        => Client.AcceptEntrantAsync(id, entrantId, ct);

    public Task<object> RejectEntrantAsync(string id, string entrantId, CancellationToken ct = default)
        => Client.RejectEntrantAsync(id, entrantId, ct);

    public Task<object> DisqualifyEntrantAsync(string id, string entrantId, CancellationToken ct = default)
        => Client.DisqualifyEntrantAsync(id, entrantId, ct);

    public Task<object> ReplayMatchAsync(string id, string matchId, CancellationToken ct = default)
        => Client.ReplayMatchAsync(id, matchId, ct);

    public Task<object> AwardWalkoverAsync(
        string id, string matchId, string winnerEntrantId, CancellationToken ct = default)
        => Client.AwardWalkoverAsync(id, matchId, winnerEntrantId, ct);

    public Task<object> AddTournamentManagerAsync(string id, string userId, CancellationToken ct = default)
        => Client.AddTournamentManagerAsync(id, userId, ct);

    public Task<object> RemoveTournamentManagerAsync(string id, string userId, CancellationToken ct = default)
        => Client.RemoveTournamentManagerAsync(id, userId, ct);

    public Task<object> MergeTournamentEntrantsAsync(
        string id, IReadOnlyList<string> entrantIds, string? displayName, CancellationToken ct = default)
        => Client.MergeTournamentEntrantsAsync(id, entrantIds, displayName, ct);

    public Task<MyTeamsResponse> GetMyTeamsAsync(CancellationToken ct = default)
        => Client.GetMyTeamsAsync(ct);

    public Task<TeamSummary> GetTeamAsync(string id, CancellationToken ct = default)
        => Client.GetTeamAsync(id, ct);

    public Task<TeamSummary> CreateTeamAsync(object req, CancellationToken ct = default)
        => Client.CreateTeamAsync(req, ct);

    public Task<object> InviteToTeamAsync(string teamId, string userId, CancellationToken ct = default)
        => Client.InviteToTeamAsync(teamId, userId, ct);

    public Task<object> AcceptTeamInviteAsync(string inviteId, CancellationToken ct = default)
        => Client.AcceptTeamInviteAsync(inviteId, ct);

    public Task<object> DeclineTeamInviteAsync(string inviteId, CancellationToken ct = default)
        => Client.DeclineTeamInviteAsync(inviteId, ct);

    public Task<object> RemoveTeamMemberAsync(string teamId, string userId, CancellationToken ct = default)
        => Client.RemoveTeamMemberAsync(teamId, userId, ct);

    public Task<object> DisbandTeamAsync(string teamId, CancellationToken ct = default)
        => Client.DisbandTeamAsync(teamId, ct);

    public Task<PlayerSearchResponse> SearchPlayersAsync(string query, CancellationToken ct = default)
        => Client.SearchPlayersAsync(query, ct);
}

/// <summary>
/// The preview's server: <see cref="TournamentSimulator"/> behind the same calls.
///
/// <para>Answers with completed tasks, so a click in the preview is settled before the tab's
/// <c>await</c> resumes — nothing about it depends on a dispatcher running, which is what lets the
/// tests drive it. A refusal comes back as the same <see cref="LobbyApiException"/>, code and
/// sentence the server would send.</para>
///
/// <para><b>Its own bugs are made LOUD.</b> The tab's action wrapper swallows anything that is not
/// a <see cref="LobbyApiException"/> with a bare <c>catch</c>, which is right for a network fault
/// and wrong here: a simulator that broke would look like a button that does nothing. So any other
/// exception is logged and handed back as a <c>preview_error</c> refusal, which the tab shows.</para>
///
/// <para>What the simulated server would PUSH to the person looking goes out through
/// <paramref name="push"/> — in the tab, the real frame handler, so the toast is the real one.</para>
/// </summary>
internal sealed class PreviewTournamentApi : ITournamentApi
{
    private readonly Func<string?> _selectedId;
    private readonly Action<TournamentUpdateNotice>? _push;

    /// <param name="simulator">The server.</param>
    /// <param name="selectedId">The tournament on screen: the list's drafts are whoever is looking
    /// at it's.</param>
    /// <param name="push">Where a notice for the person looking goes.</param>
    internal PreviewTournamentApi(
        TournamentSimulator simulator, Func<string?> selectedId, Action<TournamentUpdateNotice>? push)
    {
        Simulator = simulator;
        _selectedId = selectedId;
        _push = push;
    }

    internal TournamentSimulator Simulator { get; }

    /// <summary>Run one operation and push what it says to the person looking. The console's
    /// buttons and the routes below both come through here.</summary>
    internal PreviewOutcome Simulate(Func<TournamentSimulator, PreviewOutcome> operation)
    {
        var outcome = operation(Simulator);
        foreach (var notice in outcome.ToViewer) _push?.Invoke(notice);
        return outcome;
    }

    public Task<TournamentListResponse> ListTournamentsAsync(CancellationToken ct = default)
        => Answer(() => Simulator.List(_selectedId()));

    public Task<TournamentDetail> GetTournamentAsync(string id, CancellationToken ct = default)
        => Answer(() => Simulator.Detail(id)
                        ?? throw new LobbyApiException(404, "not_found", "Tournament not found.", null));

    public Task<TournamentByCode> FindTournamentByCodeAsync(string code, CancellationToken ct = default)
        => Answer(() => Simulator.FindByCode(code)
                        ?? throw new LobbyApiException(404, "not_found", "Tournament not found.", null));

    public Task<TournamentSummary> CreateTournamentAsync(object req, CancellationToken ct = default)
        => Answer(() => Simulator.Create(JsonSerializer.SerializeToElement(req)));

    public Task<TournamentEntryResponse> EnterTournamentAsync(
        string id, object? req = null, CancellationToken ct = default)
        => Answer(() => Simulator.Enter(id, req == null ? null : JsonSerializer.SerializeToElement(req)));

    public Task<object> WithdrawFromTournamentAsync(string id, string entrantId, CancellationToken ct = default)
        => Route(s => s.Withdraw(id, entrantId));

    public Task<TournamentLobbyResponse> OpenTournamentMatchLobbyAsync(
        string id, string matchId, TournamentLobbyRequest req, CancellationToken ct = default)
        => Answer(() =>
        {
            var (response, outcome) = Simulator.OpenRoom(id, matchId);
            foreach (var notice in outcome.ToViewer) _push?.Invoke(notice);
            return response;
        });

    public Task<object> OpenTournamentRegistrationAsync(string id, CancellationToken ct = default)
        => Route(s => s.OpenRegistration(id));

    public Task<object> CloseTournamentRegistrationAsync(string id, CancellationToken ct = default)
        => Route(s => s.CloseRegistration(id));

    public Task<object> SeedTournamentAsync(string id, object? req = null, CancellationToken ct = default)
        => Route(s => s.Seed(id));

    public Task<object> StartTournamentAsync(string id, CancellationToken ct = default)
        => Route(s => s.Start(id));

    public Task<object> CancelTournamentAsync(string id, CancellationToken ct = default)
        => Route(s => s.Cancel(id));

    public Task<object> DeleteTournamentAsync(string id, CancellationToken ct = default)
        => Route(s => s.Delete(id));

    public Task<object> SetTournamentVisibilityAsync(string id, string visibility, CancellationToken ct = default)
        => Route(s => s.SetVisibility(id, visibility));

    public Task<object> RenewTournamentCodeAsync(string id, CancellationToken ct = default)
        => Route(s => s.RenewCode(id));

    public Task<object> EditTournamentAsync(string id, IReadOnlyDictionary<string, object?> changes, CancellationToken ct = default)
        => Route(s => s.Edit(id, JsonSerializer.SerializeToElement(changes)));

    public Task<object> AcceptEntrantAsync(string id, string entrantId, CancellationToken ct = default)
        => Route(s => s.Accept(id, entrantId));

    public Task<object> RejectEntrantAsync(string id, string entrantId, CancellationToken ct = default)
        => Route(s => s.Reject(id, entrantId));

    public Task<object> DisqualifyEntrantAsync(string id, string entrantId, CancellationToken ct = default)
        => Route(s => s.Disqualify(id, entrantId));

    public Task<object> ReplayMatchAsync(string id, string matchId, CancellationToken ct = default)
        => Route(s => s.Replay(id, matchId));

    public Task<object> AwardWalkoverAsync(
        string id, string matchId, string winnerEntrantId, CancellationToken ct = default)
        => Route(s => s.Walkover(id, matchId, winnerEntrantId));

    public Task<object> AddTournamentManagerAsync(string id, string userId, CancellationToken ct = default)
        => Route(s => s.AddManager(id, userId));

    public Task<object> RemoveTournamentManagerAsync(string id, string userId, CancellationToken ct = default)
        => Route(s => s.RemoveManager(id, userId));

    public Task<object> MergeTournamentEntrantsAsync(
        string id, IReadOnlyList<string> entrantIds, string? displayName, CancellationToken ct = default)
        => Route(s => s.MergeEntrants(id, entrantIds, displayName));

    public Task<MyTeamsResponse> GetMyTeamsAsync(CancellationToken ct = default)
        => Answer(() => Simulator.MyTeams());

    public Task<TeamSummary> GetTeamAsync(string id, CancellationToken ct = default)
        => Answer(() => Simulator.GetTeam(id));

    public Task<TeamSummary> CreateTeamAsync(object req, CancellationToken ct = default)
        => Answer(() => Simulator.CreateTeam(JsonSerializer.SerializeToElement(req)));

    public Task<object> InviteToTeamAsync(string teamId, string userId, CancellationToken ct = default)
        => Route(s => s.InviteToTeam(teamId, userId));

    public Task<object> AcceptTeamInviteAsync(string inviteId, CancellationToken ct = default)
        => Route(s => s.AcceptTeamInvite(inviteId));

    public Task<object> DeclineTeamInviteAsync(string inviteId, CancellationToken ct = default)
        => Route(s => s.DeclineTeamInvite(inviteId));

    public Task<object> RemoveTeamMemberAsync(string teamId, string userId, CancellationToken ct = default)
        => Route(s => s.RemoveTeamMember(teamId, userId));

    public Task<object> DisbandTeamAsync(string teamId, CancellationToken ct = default)
        => Route(s => s.DisbandTeam(teamId));

    public Task<PlayerSearchResponse> SearchPlayersAsync(string query, CancellationToken ct = default)
        => Answer(() => Simulator.SearchPlayers(query));

    private Task<object> Route(Func<TournamentSimulator, PreviewOutcome> operation)
        => Answer<object>(() =>
        {
            Simulate(operation);
            return new Dictionary<string, object?> { ["ok"] = true };
        });

    private static Task<T> Answer<T>(Func<T> operation)
    {
        try
        {
            return Task.FromResult(operation());
        }
        catch (LobbyApiException ex)
        {
            return Task.FromException<T>(ex);
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write(
                $"Tournament preview: the simulated server failed ({ex.GetType().Name}: {ex.Message}).");
            return Task.FromException<T>(new LobbyApiException(500, "preview_error", ex.Message, null));
        }
    }
}
