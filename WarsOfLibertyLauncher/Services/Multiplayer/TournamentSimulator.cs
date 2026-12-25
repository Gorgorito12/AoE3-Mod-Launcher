using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>Who the tournament preview is looking AS.</summary>
internal enum TournamentPreviewViewer
{
    /// <summary>Somebody who plays in it and does not run it.</summary>
    Player,

    /// <summary>Whoever created it — who may also be playing in it.</summary>
    Organiser,

    /// <summary>Somebody with nothing to do with it.</summary>
    Spectator,
}

/// <summary>
/// What one preview operation would have pushed to the person looking, and whether a "play on"
/// request found nothing it was allowed to play.
/// </summary>
internal sealed record PreviewOutcome(IReadOnlyList<TournamentUpdateNotice> ToViewer, bool Stuck = false)
{
    internal static PreviewOutcome Nothing { get; } = new(Array.Empty<TournamentUpdateNotice>());
}

/// <summary>
/// The tournament SERVER the preview talks to: the seven fabricated tournaments of
/// <see cref="TournamentDemoData"/>, kept in memory and changed by the same routes, with the same
/// refusals in the same words, as <c>wol-launcher-lobby-node/src/tournaments/rest.ts</c>.
///
/// <para><b>A server and not a set of buttons, on purpose.</b> The tab talks to this through
/// <see cref="ITournamentApi"/> exactly as it talks to the real one, so the confirmations, the
/// error notices, the refresh after every action and the new-tournament dialog that appear in the
/// preview are the production code paths. A preview that reimplemented the buttons would show a
/// screen that resembles the feature; this one shows the feature.</para>
///
/// <para><b>Nothing leaves the launcher.</b> No request, no file, no setting. Everything lives
/// until <see cref="Reset"/> or until the launcher closes.</para>
///
/// <para><b>What it copies from the server, including what looks wrong.</b> The bracket rules are
/// <see cref="TournamentRules"/>. Two route behaviours a fix would hide are copied deliberately,
/// because the preview's job is to show what WOULD happen: a disqualification never finishes the
/// tournament even when its cascade decides the final, and never gives the seat back. Pinned by
/// <c>TournamentSimulatorTests</c> so nobody "fixes" them here alone.</para>
///
/// <para><b>Where it differs, and why each is harmless:</b> there is no cap on tournaments
/// created (the samples already give the viewer more than the server's two); <c>ModId</c> stays
/// null, which is a second lock on the real room flow; ratings are invented, deterministically,
/// from the user id; the list keeps a stable order rather than the server's most-recent-first,
/// which would reshuffle on every click; and results are decided by a console instead of by a
/// recording.</para>
///
/// <para><b>Who is looking.</b> One person at a time, chosen by <see cref="ViewerChoice"/> and
/// resolved per tournament by <see cref="ViewerOf"/>. Left unchosen, each sample is seen by the
/// person it was written for, so opening the preview shows exactly what it always showed.</para>
/// </summary>
internal sealed class TournamentSimulator
{
    /// <summary>The outsider, for the spectator's view.</summary>
    internal const string SpectatorUserId = "demo-spectator";

    /// <summary>A player who has not entered yet, for the player's view of a tournament nobody
    /// outside its organisers has joined.</summary>
    internal const string NewPlayerUserId = "demo-player";

    // The names the three viewers enter under. Invented, like every other name here.
    private const string MeName = "Gorgo";
    private const string NewPlayerName = "Corsario";
    private const string SpectatorName = "Observador";

    /// <summary>More invented names for the people the console signs up, after the samples' own.</summary>
    private static readonly string[] ExtraPlayerNames =
    {
        "Granadero", "Montonero", "Caudillo", "Bandeirante", "Cimarrón", "Corregidor",
        "Lancero", "Coracero", "Húsar", "Dragón", "Jenízaro", "Mameluco",
        "Tlatoani", "Virrey", "Guerrillero", "Chinaco",
    };

    private static readonly string[] ExtraTeamNames =
    {
        "Tercio del Plata", "Legión Andina", "Compañía Franca", "Batallón del Alba",
        "Escuadra Austral", "Real Armada",
    };

    /// <summary>The longest tournament NAME the server accepts.</summary>
    private const int TitleMax = 80;

    /// <summary>The longest tournament ROOM title the server composes (roomTitle.ts).</summary>
    private const int RoomTitleMax = 160;

    // A team of the preview's own player, two invented teammates, and one invitation waiting for
    // them — so entering a registered team tournament, choosing who plays and answering an
    // invitation can all be tried without anybody else.
    private const string MyTeamId = "sim-team-1";
    private const string MyTeamMate1 = "sim-mate-1";
    private const string MyTeamMate2 = "sim-mate-2";
    private const string OtherCaptain = "sim-captain-2";
    private const string OtherTeamId = "sim-team-2";

    /// <summary>The persistent teams, as <c>/teams</c> would hold them.</summary>
    private readonly List<TeamSummary> _teams = new();

    /// <summary>Invitations waiting for an answer, and whom each is for.</summary>
    private readonly List<(TeamInvite Invite, string To)> _invites = new();

    private readonly List<TournamentDetail> _store = new();

    /// <summary>When each entrant registered, as a counter. Drives the waiting list's first-come
    /// order and seeding's tie-break, which the server reads from <c>registered_at</c>. Keyed by
    /// tournament AND entrant: two samples reuse the same entrant ids.</summary>
    private readonly Dictionary<string, long> _registeredAt = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> _userNames = new(StringComparer.Ordinal);

    /// <summary>The player each tournament's "player" view settled on, kept so that pressing a
    /// button as that player does not quietly turn the view into somebody else.</summary>
    private readonly Dictionary<string, string> _playerOf = new(StringComparer.Ordinal);

    private long _clock;
    private int _seq;
    private int _created;

    private const int MaxCapacity = 64;

    internal TournamentSimulator() => Reset();

    /// <summary>Who is looking, or null for "whoever each sample was written for".</summary>
    internal TournamentPreviewViewer? ViewerChoice { get; set; }

    /// <summary>Every sample as it was written, and nothing created. The fixtures build fresh
    /// objects on every call, so this store never shares an object with anybody.</summary>
    internal void Reset()
    {
        _store.Clear();
        _registeredAt.Clear();
        _userNames.Clear();
        _playerOf.Clear();
        _clock = 0;
        _seq = 0;
        _created = 0;
        ViewerChoice = null;

        _userNames[TournamentDemoData.MeUserId] = MeName;
        _userNames[NewPlayerUserId] = NewPlayerName;
        _userNames[SpectatorUserId] = SpectatorName;

        foreach (var t in TournamentDemoData.All())
        {
            Normalise(t);
            _store.Add(t);
        }

        _teams.Clear();
        _invites.Clear();
        _userNames[MyTeamMate1] = "Arcabucero";
        _userNames[MyTeamMate2] = "Alabardero";
        _userNames[OtherCaptain] = "Mosquetero";
        _teams.Add(new TeamSummary
        {
            Id = MyTeamId, Name = "Los Libertadores", Tag = "LIB", OwnerUserId = TournamentDemoData.MeUserId,
            Disbanded = false,
            Members = new List<TeamMember>
            {
                TeamMemberOf(TournamentDemoData.MeUserId, "captain"),
                TeamMemberOf(MyTeamMate1, "player"),
                TeamMemberOf(MyTeamMate2, "player"),
            },
        });
        _teams.Add(new TeamSummary
        {
            Id = OtherTeamId, Name = "Hermandad del Sur", Tag = "HDS", OwnerUserId = OtherCaptain,
            Disbanded = false,
            Members = new List<TeamMember> { TeamMemberOf(OtherCaptain, "captain") },
        });
        _invites.Add((new TeamInvite
        {
            Id = "sim-invite-1", TeamId = OtherTeamId, TeamName = "Hermandad del Sur", TeamTag = "HDS",
            InvitedBy = OtherCaptain, CreatedAt = "",
        }, TournamentDemoData.MeUserId));
    }

    /// <summary>Whether this server holds a tournament with that id.</summary>
    internal bool Contains(string? id) => Find(id) != null;

    // ---------------------------------------------------------------- reads

    /// <summary>
    /// The list, shaped like <c>GET /tournaments</c>: every tournament that is not a draft, plus
    /// the drafts of whoever is looking — who is decided by the selected tournament, since that
    /// is where the "view as" choice is made.
    /// </summary>
    internal TournamentListResponse List(string? selectedId)
    {
        var viewer = ViewerOf(selectedId);
        return new TournamentListResponse
        {
            MaxCapacity = MaxCapacity,
            // As the server: a private tournament is never in the public part.
            PrivateTournaments = true,
            Schedule = true,
            Tournaments = _store.Where(t => t.Status != "draft" && !t.IsPrivate).Select(Summary).ToList(),
            MyEntries = _store.Where(t => TournamentPermissions.MyEntrant(t, viewer) != null)
                .Select(t => EntryOf(t, viewer)).ToList(),
            Drafts = _store
                .Where(t => t.Status == "draft"
                            && string.Equals(t.OwnerUserId, viewer, StringComparison.Ordinal))
                .Select(Summary)
                .ToList(),
            // The private ones the viewer runs or plays in, as the server's `mine` carries them.
            Mine = _store
                .Where(t => t.IsPrivate && t.Status != "draft"
                            && (TournamentPermissions.IsOwnerOrManager(t, viewer)
                                || TournamentPermissions.MyEntrant(t, viewer) != null))
                .Select(Summary)
                .ToList(),
        };
    }

    /// <summary>The viewer's line in <c>my_entries</c>: the match that is theirs to play now, if any.</summary>
    private static MyTournamentEntry EntryOf(TournamentDetail t, string viewer)
    {
        foreach (var m in (t.Matches ?? new()).OrderBy(m => m.Round))
        {
            var alert = MatchCards.For(m, viewer, t.Entrants) switch
            {
                MatchCardState.Playable or MatchCardState.ReturnToRoom => "play",
                MatchCardState.JoinRoom => "join",
                _ => null,
            };
            if (alert != null)
                return new MyTournamentEntry { TournamentId = t.Id, Alert = alert, Round = m.Round, RoundsTotal = t.RoundsTotal };
        }
        return new MyTournamentEntry { TournamentId = t.Id };
    }

    /// <summary>The private tournament a code opens, shaped like <c>GET /tournaments/by-code</c>.</summary>
    internal TournamentByCode? FindByCode(string code)
    {
        var t = _store.FirstOrDefault(x => x.IsPrivate
            && string.Equals(x.InviteCode, code?.Trim(), StringComparison.OrdinalIgnoreCase));
        return t == null ? null : new TournamentByCode { Id = t.Id, Name = DisplayNameOf(t), Status = t.Status };
    }

    /// <summary>
    /// One tournament, shaped like <c>GET /tournaments/:id</c>, as a COPY.
    ///
    /// <para>A copy for the reason a server answer is one: the tab captures what it rendered in
    /// its click handlers, and a handler acting on an object this store later changed would be
    /// acting on something that no longer describes the screen. Everything here is done by id.</para>
    /// </summary>
    internal TournamentDetail? Detail(string? id)
    {
        var t = Find(id);
        if (t == null) return null;

        var copy = Clone(t);
        copy.Name = DisplayNameOf(t);
        copy.RosterSize = TournamentRules.RosterSizeFor(t.Format);
        copy.HasGames = HasGames(t);
        // The server's own order: seeds first, then the order people signed up in.
        copy.Entrants = (copy.Entrants ?? new List<TournamentEntrant>())
            .OrderBy(e => e.Seed ?? 9999)
            .ThenBy(e => RegisteredAt(t, e.Id))
            .ToList();
        copy.Matches = (copy.Matches ?? new List<TournamentMatch>())
            .OrderBy(m => m.Round)
            .ThenBy(m => m.Position)
            .ToList();
        return copy;
    }

    // ---------------------------------------------------------------- who is looking

    /// <summary>The role being looked through for this tournament.</summary>
    internal TournamentPreviewViewer RoleOf(string? tournamentId)
    {
        if (ViewerChoice is { } chosen) return chosen;
        var t = Find(tournamentId);
        if (t == null) return TournamentPreviewViewer.Player;

        // The person each sample was written for, so the preview opens exactly as it used to.
        var me = TournamentDemoData.MeUserId;
        if (string.Equals(t.OwnerUserId, me, StringComparison.Ordinal)) return TournamentPreviewViewer.Organiser;
        if (IsMember(t, me)) return TournamentPreviewViewer.Player;
        return TournamentPreviewViewer.Spectator;
    }

    /// <summary>
    /// The user id the tournament is being looked at AS.
    ///
    /// <para><b>Player</b>: the preview's own player when they play in it without running it;
    /// otherwise the first entrant who does not run it; otherwise somebody who has not entered yet.
    /// <b>Organiser</b>: whoever created it. <b>Spectator</b>: nobody involved.</para>
    /// </summary>
    internal string ViewerOf(string? tournamentId)
    {
        var t = Find(tournamentId);
        if (t == null) return TournamentDemoData.MeUserId;

        return RoleOf(tournamentId) switch
        {
            TournamentPreviewViewer.Organiser => t.OwnerUserId ?? SpectatorUserId,
            TournamentPreviewViewer.Spectator => SpectatorUserId,
            _ => PlayerOf(t),
        };
    }

    private string PlayerOf(TournamentDetail t)
    {
        if (_playerOf.TryGetValue(t.Id, out var sticky) && !Runs(t, sticky)) return sticky;

        var me = TournamentDemoData.MeUserId;
        string? pick = null;
        if (IsMember(t, me) && !Runs(t, me)) pick = me;
        else if (IsMember(t, NewPlayerUserId)) pick = NewPlayerUserId;
        else
        {
            pick = Entrants(t)
                .Where(e => !MatchCards.EntrantIsOut(e)
                            && !string.IsNullOrEmpty(e.CaptainUserId)
                            && !Runs(t, e.CaptainUserId!))
                .OrderBy(e => e.Seed ?? 9999)
                .ThenBy(e => RegisteredAt(t, e.Id))
                .Select(e => e.CaptainUserId)
                .FirstOrDefault();
        }

        if (string.IsNullOrEmpty(pick)) return NewPlayerUserId;
        _playerOf[t.Id] = pick!;
        return pick!;
    }

    // ---------------------------------------------------------------- the routes

    /// <summary><c>POST /tournaments</c>, from the body the tab sends. Owned by the preview's own
    /// player, whatever view is selected: the button is "you, creating a tournament".</summary>
    internal TournamentSummary Create(JsonElement body)
    {
        string? Str(string property)
            => body.ValueKind == JsonValueKind.Object
               && body.TryGetProperty(property, out var v)
               && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;

        var name = (Str("name") ?? "").Trim();
        if (name.Length > TitleMax) name = name[..TitleMax];
        if (name.Length < 3) throw BadRequest("name too short");

        var modId = (Str("mod_id") ?? "").Trim();
        if (modId.Length == 0) throw BadRequest("mod_id is required");

        var format = OneOf(Str("format") ?? "1v1", new[] { "1v1", "2v2", "3v3" }, "format");
        var teamSource = OneOf(Str("team_source") ?? "solo",
                               new[] { "solo", "registered", "adhoc", "draft" }, "team_source");
        var entryMode = OneOf(Str("entry_mode") ?? "open", new[] { "open", "approval" }, "entry_mode");
        var visibility = OneOf(Str("visibility") ?? "public", new[] { "public", "private" }, "visibility");
        if (!TournamentRules.TeamSourceAllowed(format, teamSource))
            throw BadRequest($"team_source {teamSource} is not valid for a {format}");

        int capacity = 8;
        if (body.ValueKind == JsonValueKind.Object
            && body.TryGetProperty("capacity", out var cap)
            && cap.ValueKind == JsonValueKind.Number)
        {
            capacity = (int)Math.Truncate(cap.GetDouble());
        }
        capacity = Math.Clamp(capacity, 2, MaxCapacity);

        var t = new TournamentDetail
        {
            Id = $"SIMCUP{++_created}",
            Name = name,
            // Null whatever was picked: OpenTournamentMatchAsync stops on a null mod, which keeps
            // the real room flow shut behind a second lock.
            ModId = null,
            OwnerUserId = TournamentDemoData.MeUserId,
            Format = format,
            TeamSource = teamSource,
            EntryMode = entryMode,
            Status = "draft",
            Visibility = visibility,
            // Eight characters of the server's alphabet, so the preview's code reads like a real one.
            InviteCode = visibility == "private" ? $"PRV{_created:00000}" : null,
            Capacity = capacity,
            ConfirmedCount = 0,
            StartsAt = ReadStartsAt(body, out var startsAt) ? startsAt : null,
            Note = ReadNote(body, out var note) ? note : null,
            Entrants = new List<TournamentEntrant>(),
            Matches = new List<TournamentMatch>(),
            ManagerUserIds = new List<string>(),
            Managers = new List<TournamentEntrantMember>(),
        };
        // First, not last: the person who just made it is looking for it.
        _store.Insert(0, t);
        return Summary(t);
    }

    /// <summary><c>PATCH /tournaments/:id</c>, for the date and the note: once it is under way only
    /// the note, and nothing when it is over.</summary>
    internal PreviewOutcome Edit(string id, JsonElement body)
    {
        var t = AsManager(id);
        bool when = ReadStartsAt(body, out var startsAt), says = ReadNote(body, out var note);
        if (t.Status == "running" && when) throw Conflict("The bracket has already been drawn.");
        if (t.Status is "finished" or "cancelled" or "abandoned") throw Conflict("This tournament is already over.");
        if (when) t.StartsAt = startsAt;
        if (says) t.Note = note;
        return PreviewOutcome.Nothing;
    }

    /// <summary>False when the body does not name it, which leaves it as it was; a null clears it.</summary>
    private static bool ReadStartsAt(JsonElement body, out string? value)
    {
        value = null;
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("starts_at", out var v)) return false;
        if (v.ValueKind == JsonValueKind.Null) return true;
        if (v.ValueKind != JsonValueKind.String || MatchHistoryMatcher.ParseUtc(v.GetString()) is not { } at)
            throw BadRequest("starts_at must be an ISO-8601 instant with its zone");
        if (at > DateTime.UtcNow.AddDays(TournamentWhen.MaxDaysAhead)) throw BadRequest("starts_at is too far ahead");
        value = at.ToString("yyyy-MM-dd HH:mm:00", System.Globalization.CultureInfo.InvariantCulture);
        return true;
    }

    private static bool ReadNote(JsonElement body, out string? value)
    {
        value = null;
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("note", out var v)) return false;
        var text = v.ValueKind == JsonValueKind.String ? (v.GetString() ?? "").Trim() : "";
        value = text.Length == 0 ? null : text.Length > TournamentWhen.NoteMax ? text[..TournamentWhen.NoteMax] : text;
        return true;
    }

    internal PreviewOutcome OpenRegistration(string id)
    {
        var t = AsManager(id);
        if (t.Status is not ("draft" or "ready"))
            throw Conflict("Registration cannot be opened from this state.");
        t.Status = "registration";
        return PreviewOutcome.Nothing;
    }

    internal PreviewOutcome CloseRegistration(string id)
    {
        var t = AsManager(id);
        if (t.Status != "registration") throw Conflict("Registration is not open.");
        t.Status = "ready";
        return PreviewOutcome.Nothing;
    }

    /// <summary>Seeds every confirmed entrant 1..N, strongest first, on invented ratings.</summary>
    internal PreviewOutcome Seed(string id)
    {
        var t = AsManager(id);
        if (t.Status != "ready") throw Conflict("Close registration before seeding.");

        var playing = Entrants(t).Where(e => TournamentRules.PlaysInBracket(e.Status)).ToList();
        if (playing.Count < 2) throw Conflict("At least two entrants are needed.");
        RefuseIncompleteRosters(t, playing);

        var seeds = TournamentRules.SeedByRating(
            playing.Select(e => new TournamentRules.SeedableEntrant(
                e.Id, e.MemberIds ?? new List<string>(), RegisteredAt(t, e.Id))),
            PseudoRating);
        foreach (var (entrantId, seed) in seeds)
        {
            Entrants(t).First(e => e.Id == entrantId).Seed = seed;
        }
        return PreviewOutcome.Nothing;
    }

    internal PreviewOutcome Start(string id)
    {
        var t = AsManager(id);
        if (t.Status != "ready") throw Conflict("Close registration before starting.");
        if (Matches(t).Count > 0) throw Conflict("The bracket has already been drawn.");

        var playing = Entrants(t).Where(e => TournamentRules.PlaysInBracket(e.Status)).ToList();
        if (playing.Count < 2) throw Conflict("At least two entrants are needed.");
        RefuseIncompleteRosters(t, playing);
        if (playing.Any(e => e.Seed == null)) throw Conflict("Seed the entrants first.");
        var sorted = playing.Select(e => e.Seed!.Value).OrderBy(s => s).ToList();
        if (sorted.Where((s, i) => s != i + 1).Any())
            throw Conflict("Seeding is incomplete; seed the entrants again.");

        t.Matches = TournamentRules.Generate(
            playing.Select(e => (e.Id, e.Seed!.Value)).ToList(),
            (round, position) => $"{t.Id}-r{round}m{position}");
        t.BracketSize = TournamentRules.BracketSize(playing.Count);
        t.RoundsTotal = TournamentRules.RoundsFor(playing.Count);
        t.Status = "running";
        return new PreviewOutcome(TurnsOpened(t, new HashSet<string>()));
    }

    /// <summary>
    /// "It is your turn", for the match that can be played now and could not before: the server's
    /// <c>match_ready</c> (design 155), told to whoever is looking when it is theirs.
    /// </summary>
    private List<TournamentUpdateNotice> TurnsOpened(TournamentDetail t, IReadOnlySet<string> before)
    {
        var viewer = ViewerOf(t.Id);
        if (t.Status != "running") return new List<TournamentUpdateNotice>();
        return Matches(t)
            .Where(m => TournamentRules.Playable(m) && !before.Contains(m.Id) && SidesOf(t, m).Contains(viewer))
            .Select(m => Notice(t, m, "match_ready", rivalOf: viewer))
            .ToList();
    }

    private static HashSet<string> PlayableNow(TournamentDetail t)
        => Matches(t).Where(TournamentRules.Playable).Select(m => m.Id).ToHashSet(StringComparer.Ordinal);

    /// <summary>The owner's alone, like the server's.</summary>
    internal PreviewOutcome Cancel(string id)
    {
        var t = AsOwner(id);
        if (t.Status is not ("draft" or "registration" or "ready" or "running"))
            throw Conflict("This tournament is already over.");
        t.Status = "cancelled";
        foreach (var m in Matches(t)) m.Lobby = null;
        return PreviewOutcome.Nothing;
    }

    /// <summary><c>POST /tournaments/:id/delete</c>: refused for a live one and for one with a game.</summary>
    internal PreviewOutcome Delete(string id)
    {
        var t = AsOwner(id);
        if (HasGames(t)) throw Conflict("A game of this tournament was played; it stays as history.");
        if (t.Status is not ("draft" or "cancelled" or "abandoned"))
            throw Conflict("Cancel this tournament before deleting it.");
        _store.Remove(t);
        return PreviewOutcome.Nothing;
    }

    /// <summary><c>POST /tournaments/:id/visibility</c>: the owner, before the bracket is drawn.</summary>
    internal PreviewOutcome SetVisibility(string id, string visibility)
    {
        var t = AsOwner(id);
        if (t.Status is not ("draft" or "registration" or "ready"))
            throw new LobbyApiException(409, "visibility_locked", "The bracket is drawn; the visibility can no longer change.", null);
        bool wantPrivate = visibility == "private";
        if (wantPrivate == t.IsPrivate) return PreviewOutcome.Nothing;
        t.Visibility = wantPrivate ? "private" : "public";
        t.InviteCode = wantPrivate ? NewCode() : null;
        return PreviewOutcome.Nothing;
    }

    /// <summary><c>POST /tournaments/:id/invite-code</c>: the owner, a private tournament only.</summary>
    internal PreviewOutcome RenewCode(string id)
    {
        var t = AsOwner(id);
        if (!t.IsPrivate) throw new LobbyApiException(409, "not_private", "Only a private tournament has a code.", null);
        t.InviteCode = NewCode();
        return PreviewOutcome.Nothing;
    }

    private static string NewCode()
    {
        const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
        var chars = new char[8];
        for (int i = 0; i < chars.Length; i++) chars[i] = alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(alphabet.Length)];
        return new string(chars);
    }

    /// <summary>The server's <c>has_games</c>: a slot decided by a game.</summary>
    private static bool HasGames(TournamentDetail t)
        => (t.Matches ?? new List<TournamentMatch>()).Any(m => m.Status == "done" && m.Outcome == "played");

    /// <summary>
    /// <c>POST /tournaments/:id/entrants</c>, with the body the tab sends: nothing for a 1v1 or a
    /// draft, <c>{team_id, member_ids?}</c> for a registered team, <c>{member_ids, display_name}</c>
    /// for an adhoc line-up — refused exactly as the server would refuse it.
    /// </summary>
    internal TournamentEntryResponse Enter(string id, JsonElement? body = null)
    {
        var t = Get(id);
        var actor = ViewerOf(id);
        if (t.Status != "registration") throw TournamentClosed();

        string? Str(string property)
            => body is { ValueKind: JsonValueKind.Object } b
               && b.TryGetProperty(property, out var v)
               && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;
        List<string>? Ids(string property)
            => body is { ValueKind: JsonValueKind.Object } b
               && b.TryGetProperty(property, out var v)
               && v.ValueKind == JsonValueKind.Array
                ? v.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.String)
                   .Select(x => x.GetString()!).ToList()
                : null;

        List<string> members;
        string? teamName = null;
        if (t.Format == "1v1") members = new List<string> { actor };
        else if (t.TeamSource == "registered")
        {
            var teamId = Str("team_id");
            if (string.IsNullOrEmpty(teamId)) throw BadRequest("team_id required for this tournament");
            var team = _teams.FirstOrDefault(x => x.Id == teamId && x.Disbanded != true)
                       ?? throw NotFound("Team");
            if (!string.Equals(team.OwnerUserId, actor, StringComparison.Ordinal)) throw NotTeamCaptain();
            var (lineup, lineupRefusal) = TournamentRules.ChooseRegisteredLineup(
                (team.Members ?? new List<TeamMember>()).Select(m => m.UserId).ToList(), Ids("member_ids"), t.Format);
            if (lineupRefusal != null) throw RosterInvalid(lineupRefusal);
            members = lineup;
            teamName = team.Name;
        }
        else if (t.TeamSource == "adhoc")
        {
            members = Ids("member_ids") ?? new List<string>();
            var asked = Str("display_name")?.Trim();
            teamName = string.IsNullOrEmpty(asked) ? "Team" : asked.Length > TitleMax ? asked[..TitleMax] : asked;
        }
        else members = new List<string> { actor };

        if (t.Format != "1v1" && t.TeamSource != "draft" && !members.Contains(actor))
            throw BadRequest("the captain must be in the line-up");

        var already = new HashSet<string>(
            Entrants(t)
                .Where(e => TournamentRules.OccupiesTournament(e.Status))
                .SelectMany(e => e.MemberIds ?? new List<string>()),
            StringComparer.Ordinal);
        var refusal = TournamentRules.ValidateRoster(
            t.TeamSource == "draft" ? "1v1" : t.Format, members, already);
        if (refusal == "already_entered")
            throw Error(409, "already_entered", "You are already entered in this tournament.");
        if (refusal != null) throw RosterInvalid(refusal);

        bool seat = t.EntryMode != "approval" && ClaimSeat(t);
        var status = TournamentRules.EntryStatusFor(t.EntryMode, seat);
        bool solo = t.Format == "1v1" || t.TeamSource == "draft";
        var e = AddEntrant(t, solo ? NameOf(actor) : teamName ?? "Team", members, actor, status, solo);
        return new TournamentEntryResponse
        {
            EntrantId = e.Id,
            Status = status,
            RosterSize = TournamentRules.RosterSizeFor(t.Format),
            Members = members.ToList(),
        };
    }

    /// <summary>
    /// <c>POST /tournaments/:id/entrants/merge</c>: draft mode, the organiser folds exactly one
    /// side's worth of solo entrants into a team. The same refusals as the server, including the
    /// one it was missing — a player already merged cannot be merged into a second team.
    /// </summary>
    internal PreviewOutcome MergeEntrants(string id, IReadOnlyList<string> entrantIds, string? displayName)
    {
        var t = AsManager(id);
        if (t.TeamSource != "draft") throw BadRequest("this tournament does not assemble teams by hand");
        if (t.Status is "running" or "finished") throw Conflict("The bracket has already been drawn.");

        var picked = entrantIds.Select(eid => EntrantOf(t, eid)).ToList();
        switch (TournamentRules.MergeRefusal(t.Format, entrantIds, picked))
        {
            case "wrong_count":
                throw BadRequest($"a {t.Format} side needs exactly {TournamentRules.RosterSizeFor(t.Format)} entrants");
            case "duplicate_entrant": throw BadRequest("an entrant is listed twice");
            case "unknown_entrant": throw NotFound("Entrant");
            case "not_solo": throw BadRequest("one of those is already a team");
            case "not_available":
                throw Error(409, "entrant_not_available", "One of those players is no longer available to join a team.");
        }

        var members = picked.SelectMany(e => e!.MemberIds ?? new List<string>()).ToList();
        if (members.Count != TournamentRules.RosterSizeFor(t.Format)) throw RosterInvalid("wrong_size");

        int confirmed = picked.Count(e => e!.Status == "confirmed");
        var captain = picked[0]!.CaptainUserId ?? members[0];
        var asked = displayName?.Trim();
        var name = string.IsNullOrEmpty(asked)
            ? string.Join(" + ", picked.Select(e => e!.DisplayName))
            : asked;
        if (name.Length > TitleMax) name = name[..TitleMax];

        foreach (var e in picked) e!.Status = "withdrawn";
        // The team KEEPS one of its pieces' seats (mergedSeat in entrants.ts): claiming one
        // again only works while registration is open, and closing the list is when an
        // organiser forms the teams.
        for (int i = 1; i < confirmed; i++) ReleaseSeat(t);
        bool seat = confirmed > 0;
        AddEntrant(t, name, members, captain, seat ? "confirmed" : "waitlist", solo: false);
        return PreviewOutcome.Nothing;
    }

    // ---------------------------------------------------------------- teams

    /// <summary><c>GET /teams/mine</c> for the preview's own player.</summary>
    internal MyTeamsResponse MyTeams()
    {
        var me = TournamentDemoData.MeUserId;
        return new MyTeamsResponse
        {
            Teams = _teams
                .Where(x => x.Disbanded != true && (x.Members ?? new()).Any(m => m.UserId == me))
                .Select(CloneTeam)
                .ToList(),
            Invites = _invites.Where(i => i.To == me).Select(i => i.Invite).ToList(),
            SentInvites = _invites.Where(i => i.Invite.InvitedBy == me).Select(i => new TeamSentInvite
            {
                Id = i.Invite.Id, TeamId = i.Invite.TeamId, InvitedUserId = i.To,
                InvitedName = TeamMemberOf(i.To, "player").DisplayName, CreatedAt = i.Invite.CreatedAt,
            }).ToList(),
        };
    }

    /// <summary><c>GET /teams/:id</c>.</summary>
    internal TeamSummary GetTeam(string id)
        => CloneTeam(_teams.FirstOrDefault(x => x.Id == id) ?? throw NotFound("Team"));

    /// <summary><c>POST /teams</c>.</summary>
    internal TeamSummary CreateTeam(JsonElement body)
    {
        string? Str(string property)
            => body.ValueKind == JsonValueKind.Object
               && body.TryGetProperty(property, out var v)
               && v.ValueKind == JsonValueKind.String
                ? v.GetString()
                : null;

        var me = TournamentDemoData.MeUserId;
        var name = (Str("name") ?? "").Trim();
        if (name.Length > 40) name = name[..40];
        if (name.Length < 2) throw BadRequest("name too short");
        var tag = (Str("tag") ?? "").Trim();
        if (tag.Length > 8) tag = tag[..8];
        if (_teams.Count(x => x.OwnerUserId == me && x.Disbanded != true) >= 5)
            throw Conflict("You already have as many teams as you may own.");

        var team = new TeamSummary
        {
            Id = $"sim-newteam-{++_seq}", Name = name, Tag = tag.Length == 0 ? null : tag, OwnerUserId = me,
            Disbanded = false,
            Members = new List<TeamMember> { TeamMemberOf(me, "captain") },
        };
        _teams.Add(team);
        return CloneTeam(team);
    }

    /// <summary><c>POST /teams/:id/invites</c>. The invitation waits for its player, who in the
    /// preview never answers — the person looking can only answer their own.</summary>
    internal PreviewOutcome InviteToTeam(string teamId, string userId)
    {
        var team = OwnTeam(teamId);
        if (string.IsNullOrEmpty(userId)) throw BadRequest("user_id required");
        if (userId == TournamentDemoData.MeUserId) throw BadRequest("you are already in this team");
        if ((team.Members ?? new()).Any(m => m.UserId == userId)) throw Conflict("That player is already in this team.");
        if ((team.Members ?? new()).Count >= 6) throw Error(409, "team_full", "This team has no room for another player.");
        if (!KnowsUser(userId)) throw NotFound("Player");
        if (!_invites.Any(i => i.To == userId && i.Invite.TeamId == teamId))
        {
            _invites.Add((new TeamInvite
            {
                Id = $"sim-newinvite-{++_seq}", TeamId = teamId, TeamName = team.Name, TeamTag = team.Tag,
                InvitedBy = TournamentDemoData.MeUserId, CreatedAt = DateTimeOffset.UtcNow.ToString("O"),
            }, userId));
        }
        return PreviewOutcome.Nothing;
    }

    internal PreviewOutcome AcceptTeamInvite(string inviteId)
    {
        var (invite, to) = TakeInvite(inviteId);
        var team = _teams.FirstOrDefault(x => x.Id == invite.TeamId && x.Disbanded != true) ?? throw NotFound("Team");
        if ((team.Members ?? new()).Count >= 6) throw Error(409, "team_full", "This team has no room for another player.");
        (team.Members ??= new()).Add(TeamMemberOf(to, "player"));
        return PreviewOutcome.Nothing;
    }

    internal PreviewOutcome DeclineTeamInvite(string inviteId)
    {
        TakeInvite(inviteId);
        return PreviewOutcome.Nothing;
    }

    /// <summary><c>POST /teams/:id/members/:userId/remove</c>: the captain removes anybody but
    /// himself; anybody else removes himself.</summary>
    internal PreviewOutcome RemoveTeamMember(string teamId, string userId)
    {
        var me = TournamentDemoData.MeUserId;
        var team = _teams.FirstOrDefault(x => x.Id == teamId && x.Disbanded != true) ?? throw NotFound("Team");
        if (team.OwnerUserId != me && userId != me) throw Forbidden();
        if (userId == team.OwnerUserId) throw Conflict("The captain cannot leave; disband the team instead.");
        team.Members?.RemoveAll(m => m.UserId == userId);
        return PreviewOutcome.Nothing;
    }

    internal PreviewOutcome DisbandTeam(string teamId)
    {
        var team = OwnTeam(teamId);
        team.Disbanded = true;
        _invites.RemoveAll(i => i.Invite.TeamId == teamId);
        return PreviewOutcome.Nothing;
    }

    /// <summary><c>GET /users/search</c> over everybody the preview knows by name.</summary>
    internal PlayerSearchResponse SearchPlayers(string query)
    {
        var q = (query ?? "").Trim();
        if (q.Length < 2) return new PlayerSearchResponse { Users = new List<PlayerSearchResult>() };
        return new PlayerSearchResponse
        {
            Users = _userNames
                .Where(kv => kv.Key != TournamentDemoData.MeUserId
                             && kv.Value.Contains(q, StringComparison.OrdinalIgnoreCase))
                .OrderBy(kv => kv.Value, StringComparer.OrdinalIgnoreCase)
                .Take(10)
                .Select(kv => new PlayerSearchResult { UserId = kv.Key, DisplayName = kv.Value })
                .ToList(),
        };
    }

    private TeamSummary OwnTeam(string teamId)
    {
        var team = _teams.FirstOrDefault(x => x.Id == teamId && x.Disbanded != true) ?? throw NotFound("Team");
        if (team.OwnerUserId != TournamentDemoData.MeUserId) throw NotTeamCaptain();
        return team;
    }

    private (TeamInvite Invite, string To) TakeInvite(string inviteId)
    {
        int i = _invites.FindIndex(x => x.Invite.Id == inviteId);
        if (i < 0) throw NotFound("Invitation");
        var found = _invites[i];
        if (found.To != TournamentDemoData.MeUserId && found.Invite.InvitedBy != TournamentDemoData.MeUserId)
            throw Forbidden();
        _invites.RemoveAt(i);
        return found;
    }

    private TeamMember TeamMemberOf(string userId, string role)
        => new() { UserId = userId, Role = role, DisplayName = NameOf(userId) };

    private static TeamSummary CloneTeam(TeamSummary team)
        => JsonSerializer.Deserialize<TeamSummary>(JsonSerializer.Serialize(team))!;

    /// <summary>The server's guard at seed and at start: no line-up short of the format's size.</summary>
    private static void RefuseIncompleteRosters(TournamentDetail t, List<TournamentEntrant> playing)
    {
        var incomplete = TournamentRules.IncompleteRosters(t.Format,
            playing.Select(e => (e.Id, (IReadOnlyList<string>)(e.MemberIds ?? new List<string>()))));
        if (incomplete.Count == 0) return;
        int size = TournamentRules.RosterSizeFor(t.Format);
        throw Error(409, "tournament_roster_incomplete",
            $"Some entrants do not have a full line-up of {size} yet. Form the teams first.",
            new Dictionary<string, object?> { ["entrant_ids"] = incomplete, ["roster_size"] = size });
    }

    /// <summary>The captain's, and refused once the bracket exists.</summary>
    internal PreviewOutcome Withdraw(string id, string entrantId)
    {
        var t = Get(id);
        var actor = ViewerOf(id);
        var e = EntrantOf(t, entrantId) ?? throw NotFound("Entrant");
        if (!string.Equals(e.CaptainUserId, actor, StringComparison.Ordinal)) throw Forbidden();
        if (t.Status is "running" or "finished") throw Conflict("The bracket has already been drawn.");
        WithdrawCore(t, e, "withdrawn");
        return PreviewOutcome.Nothing;
    }

    /// <summary>Accepting takes a seat if there is one and leaves them waiting if not. Tells the
    /// entrant either way, with the server's two kinds.</summary>
    internal PreviewOutcome Accept(string id, string entrantId)
    {
        var t = AsManager(id);
        var e = EntrantOf(t, entrantId) ?? throw NotFound("Entrant");
        return AcceptCore(t, e);
    }

    internal PreviewOutcome Reject(string id, string entrantId)
    {
        var t = AsManager(id);
        var e = EntrantOf(t, entrantId) ?? throw NotFound("Entrant");
        if (t.Status is "running" or "finished")
            throw Conflict("The bracket has already been drawn; disqualify instead.");
        WithdrawCore(t, e, "rejected");
        return PreviewOutcome.Nothing;
    }

    /// <summary>
    /// Out, and every match of theirs with a known opponent goes to that opponent. Like the
    /// server's route: no seat is released and the tournament is never finished here, even when
    /// the cascade decided the final.
    /// </summary>
    internal PreviewOutcome Disqualify(string id, string entrantId)
    {
        var t = AsManager(id);
        var e = EntrantOf(t, entrantId) ?? throw NotFound("Entrant");
        if (TournamentRules.OccupiesTournament(e.Status)) e.Status = "disqualified";
        var before = PlayableNow(t);
        TournamentRules.Disqualify(Matches(t), e.Id);
        CloseDecidedRooms(t);
        return new PreviewOutcome(TurnsOpened(t, before));
    }

    /// <summary>Hand a match to one side. The two of it are told nothing, as on the server; whoever
    /// can play now is.</summary>
    internal PreviewOutcome Walkover(string id, string matchId, string winnerEntrantId)
    {
        var t = AsManager(id);
        if (string.IsNullOrEmpty(winnerEntrantId)) throw BadRequest("winner_entrant_id required");

        var before = PlayableNow(t);
        var result = TournamentRules.Advance(Matches(t), matchId, winnerEntrantId, "walkover", DisqualifiedOf(t));
        if (!result.Ok) throw Conflict($"Cannot award this match: {result.Refusal}");
        CloseDecidedRooms(t);
        if (result.TournamentDone) Finish(t, result.ChampionEntrantId);
        return new PreviewOutcome(TurnsOpened(t, before));
    }

    /// <summary>Close the room on an undecided tie and tell BOTH sides, whoever asked.</summary>
    internal PreviewOutcome Replay(string id, string matchId)
    {
        var t = AsManager(id);
        if (t.Status != "running") throw Conflict("That tournament is not running.");
        var m = MatchOf(t, matchId) ?? throw NotFound("Match");
        if (m.Status != "pending") throw Conflict("That match has already been decided.");
        if (string.IsNullOrEmpty(m.Entrant1Id) || string.IsNullOrEmpty(m.Entrant2Id))
            throw Conflict("That match does not have both sides yet.");

        m.Lobby = null;
        return Tell(t, SidesOf(t, m), _ => Notice(t, m, "match_replay"));
    }

    /// <summary>
    /// <c>POST /tournaments/:id/matches/:mid/lobby</c>: the existing room when there is one, a new
    /// one with the person looking as its host when there is not. Everybody else on the match is
    /// told — which never includes the person who opened it.
    /// </summary>
    internal (TournamentLobbyResponse Response, PreviewOutcome Outcome) OpenRoom(string id, string matchId)
    {
        var t = Get(id);
        var actor = ViewerOf(id);
        if (t.Status != "running") throw MatchNotReady();
        var m = MatchOf(t, matchId) ?? throw NotFound("Match");
        if (!TournamentRules.Playable(m)) throw MatchNotReady();
        if (!SidesOf(t, m).Contains(actor))
        {
            throw Error(403, "tournament_not_participant",
                        "This room belongs to a tournament match between two other players.");
        }

        if (m.Lobby != null)
        {
            return (new TournamentLobbyResponse
            {
                Id = m.Lobby.Id,
                Status = m.Lobby.Status ?? "open",
                HostUserId = m.Lobby.HostUserId,
                TournamentMatchId = m.Id,
                Existing = true,
                Competitive = true,
            }, PreviewOutcome.Nothing);
        }

        m.Lobby = new TournamentMatchLobby { Id = LobbyIdFor(t, m), HostUserId = actor, Status = "open" };
        var outcome = Tell(t, SidesOf(t, m).Where(u => u != actor),
                           u => Notice(t, m, "room_opened", lobbyId: m.Lobby.Id, rivalOf: u));
        return (new TournamentLobbyResponse
        {
            Id = m.Lobby.Id,
            Status = "open",
            HostUserId = actor,
            TournamentMatchId = m.Id,
            Existing = false,
            Competitive = true,
        }, outcome);
    }

    /// <summary>Appoint a co-organiser. The owner's alone, and never the owner themselves.</summary>
    internal PreviewOutcome AddManager(string id, string userId)
    {
        var t = AsOwner(id);
        var uid = (userId ?? "").Trim();
        if (uid.Length == 0) throw BadRequest("user_id is required");
        if (string.Equals(uid, t.OwnerUserId, StringComparison.Ordinal))
            throw BadRequest("The owner already runs it.");
        if (!KnowsUser(uid)) throw BadRequest("No such player.");

        t.ManagerUserIds ??= new List<string>();
        t.Managers ??= new List<TournamentEntrantMember>();
        if (!t.ManagerUserIds.Contains(uid))
        {
            t.ManagerUserIds.Add(uid);
            t.Managers.Add(new TournamentEntrantMember { UserId = uid, DisplayName = NameIn(t, uid) });
        }
        return PreviewOutcome.Nothing;
    }

    internal PreviewOutcome RemoveManager(string id, string userId)
    {
        var t = AsOwner(id);
        if (t.ManagerUserIds == null || !t.ManagerUserIds.Remove(userId)) throw NotFound("Co-organiser");
        t.Managers?.RemoveAll(m => m.UserId == userId);
        return PreviewOutcome.Nothing;
    }

    // ---------------------------------------------------------------- what everybody else does

    /// <summary>
    /// The other side of a match opens its room. With the person looking on neither side, the
    /// first side does. Tells whoever is on the match and did not open it.
    /// </summary>
    internal PreviewOutcome SomebodyOpensRoom(string id, string matchId)
    {
        var t = Get(id);
        var m = MatchOf(t, matchId) ?? throw NotFound("Match");
        if (t.Status != "running" || !TournamentRules.Playable(m)) throw MatchNotReady();
        if (m.Lobby != null) return PreviewOutcome.Nothing;

        var opener = OpenerOf(t, m);
        var host = opener.CaptainUserId ?? opener.MemberIds?.FirstOrDefault() ?? opener.Id;
        m.Lobby = new TournamentMatchLobby { Id = LobbyIdFor(t, m), HostUserId = host, Status = "open" };
        return Tell(t, SidesOf(t, m).Where(u => u != host),
                    u => Notice(t, m, "room_opened", lobbyId: m.Lobby.Id, rivalOf: u));
    }

    /// <summary>The entrant that would open the room: the side the person looking is NOT on.</summary>
    internal TournamentEntrant OpenerOf(TournamentDetail t, TournamentMatch m)
    {
        var viewer = ViewerOf(t.Id);
        var one = EntrantOf(t, m.Entrant1Id!)!;
        var two = EntrantOf(t, m.Entrant2Id!)!;
        return IsMemberOf(one, viewer) ? two : one;
    }

    /// <summary>
    /// A game played and reported: decided, the winner moved on, the room closed, the tournament
    /// finished if that was the final, and both sides told who won — what the server's report
    /// hook does once a recording names a winner.
    /// </summary>
    internal PreviewOutcome ReportPlayed(string id, string matchId, string winnerEntrantId)
    {
        var t = Get(id);
        var m = MatchOf(t, matchId) ?? throw NotFound("Match");
        if (t.Status != "running" || !TournamentRules.Playable(m)) throw MatchNotReady();
        return Decide(t, m, winnerEntrantId);
    }

    /// <summary>A game whose recording names nobody: the room closes, the tie stays open, and the
    /// detail says why (<c>pending_report</c> <c>undecided</c>), as the server's does.</summary>
    internal PreviewOutcome ReportUnreadable(string id, string matchId)
    {
        var t = Get(id);
        var m = MatchOf(t, matchId) ?? throw NotFound("Match");
        m.Lobby = null;
        m.PendingReport = new TournamentPendingReport { State = "undecided", MatchId = $"sim-game-{++_seq}" };
        return PreviewOutcome.Nothing;
    }

    /// <summary>
    /// A TEAM game reported by one side and not yet confirmed by the other: the room closes, the
    /// tie stays open until a player of the other team confirms, and the detail says so
    /// (<c>pending_report</c> <c>awaiting_confirmation</c>) — the server's rule for team brackets.
    /// </summary>
    internal PreviewOutcome ReportAwaitingConfirmation(string id, string matchId)
    {
        var t = Get(id);
        var m = MatchOf(t, matchId) ?? throw NotFound("Match");
        m.Lobby = null;
        m.PendingReport = new TournamentPendingReport { State = "awaiting_confirmation", MatchId = $"sim-game-{++_seq}" };
        return PreviewOutcome.Nothing;
    }

    /// <summary>
    /// Decide every playable match of the earliest round that has one — except the person
    /// looking's own, which is theirs to play. <see cref="PreviewOutcome.Stuck"/> when there was
    /// nothing else to decide.
    /// </summary>
    internal PreviewOutcome PlayRound(string id)
    {
        var t = Get(id);
        if (t.Status != "running") return Stuck();
        var viewer = ViewerOf(id);

        var candidates = Matches(t)
            .Where(m => Decidable(t, m) && !SidesOf(t, m).Contains(viewer))
            .ToList();
        if (candidates.Count == 0) return Stuck();

        int round = candidates.Min(m => m.Round);
        var notices = new List<TournamentUpdateNotice>();
        foreach (var m in candidates.Where(m => m.Round == round).OrderBy(m => m.Position).ToList())
        {
            // An earlier decision in this same pass can settle one by disqualification.
            if (!Decidable(t, m)) continue;
            notices.AddRange(Decide(t, m, SimulatedWinner(t, m)).ToViewer);
        }
        return new PreviewOutcome(notices);
    }

    /// <summary>
    /// Play everything that can be played, the person looking's matches included, until there is
    /// a champion. <see cref="PreviewOutcome.Stuck"/> when it stopped short — two disqualified
    /// entrants left facing each other, which the server leaves for a person to settle.
    /// </summary>
    internal PreviewOutcome PlayToEnd(string id)
    {
        var t = Get(id);
        if (t.Status != "running") return Stuck();

        var notices = new List<TournamentUpdateNotice>();
        int guard = Matches(t).Count + 1;
        while (t.Status == "running" && guard-- > 0)
        {
            var next = Matches(t)
                .Where(m => Decidable(t, m))
                .OrderBy(m => m.Round)
                .ThenBy(m => m.Position)
                .FirstOrDefault();
            if (next == null) break;
            // A turn that opens here is played in the same breath: nobody has to be told about it.
            notices.AddRange(Decide(t, next, SimulatedWinner(t, next)).ToViewer.Where(n => n.Kind != "match_ready"));
        }
        return new PreviewOutcome(notices, Stuck: t.Status == "running");
    }

    /// <summary>One more person signs up, the way the server would place them.</summary>
    internal PreviewOutcome SignUp(string id, int count = 1)
    {
        var t = Get(id);
        if (t.Status != "registration") throw TournamentClosed();
        for (int i = 0; i < count; i++) SignUpOne(t);
        return PreviewOutcome.Nothing;
    }

    /// <summary>Sign people up until every place is taken or asked for.</summary>
    internal PreviewOutcome FillPlaces(string id)
    {
        var t = Get(id);
        if (t.Status != "registration") throw TournamentClosed();
        int room = (t.Capacity ?? 0) - Entrants(t).Count(e => e.Status is "confirmed" or "pending");
        for (int i = 0; i < room; i++) SignUpOne(t);
        return PreviewOutcome.Nothing;
    }

    /// <summary>The organiser answers the application of the person looking.</summary>
    internal PreviewOutcome OrganiserAcceptsViewer(string id)
    {
        var t = Get(id);
        var viewer = ViewerOf(id);
        var e = Entrants(t).FirstOrDefault(x => x.Status is "pending" or "waitlist" && IsMemberOf(x, viewer))
                ?? throw Conflict("That entrant is not awaiting a decision.");
        return AcceptCore(t, e);
    }

    // ---------------------------------------------------------------- the room behind a match

    /// <summary>
    /// The room a bracket match opened, as the room preview draws it: the title the server would
    /// compose, two sides' worth of seats, competitive, the host's side inside and the person
    /// looking with them when they joined it.
    /// </summary>
    internal RoomDemoData.Sample? RoomSample(string id, string matchId)
    {
        var t = Find(id);
        var m = t == null ? null : MatchOf(t, matchId);
        if (t == null || m?.Lobby == null) return null;

        var viewer = ViewerOf(id);
        var host = m.Lobby.HostUserId ?? "";
        var seats = new List<RoomDemoData.Seat>();

        void Add(string uid)
        {
            if (string.IsNullOrEmpty(uid) || seats.Any(s => s.UserId == uid)) return;
            seats.Add(new RoomDemoData.Seat
            {
                UserId = uid,
                Login = NameIn(t, uid),
                IsHost = uid == host,
                Rating = Math.Round(PseudoRating(uid)!.Value.Rating),
            });
        }

        Add(host);
        var hostSide = Entrants(t).FirstOrDefault(e => IsMemberOf(e, host));
        if (hostSide != null)
        {
            foreach (var u in hostSide.MemberIds ?? new List<string>()) Add(u);
        }
        if (SidesOf(t, m).Contains(viewer)) Add(viewer);

        return new RoomDemoData.Sample
        {
            Name = "tournament",
            Code = m.Lobby.Id,
            RoomName = RoomTitle(t, m),
            Seats = TournamentRules.RosterSizeFor(t.Format) * 2,
            Competitive = true,
            Players = seats,
        };
    }

    /// <summary>The server's composition (<c>roomTitle.ts</c>): tournament, <c>Final</c> or
    /// <c>R{n}</c>, both sides — in that order, untranslated, at most 160, and the tournament's
    /// name is what gives way when it does not fit, never an entrant's.</summary>
    internal string RoomTitle(TournamentDetail t, TournamentMatch m)
    {
        int rounds = t.RoundsTotal is int total && total > 0
            ? total
            : TournamentRules.RoundsFor(Entrants(t).Count);
        var label = m.Round >= rounds ? "Final" : $"R{m.Round}";
        var tail = $" · {label} · {EntrantName(t, m.Entrant1Id)} · {EntrantName(t, m.Entrant2Id)}";
        var name = DisplayNameOf(t);
        if (name.Length + tail.Length <= RoomTitleMax) return name + tail;
        int budget = Math.Max(1, RoomTitleMax - tail.Length);
        var shortened = name.Length <= budget ? name : name[..Math.Max(0, budget - 1)].TrimEnd() + "…";
        var title = shortened + tail;
        return title.Length > RoomTitleMax ? title[..RoomTitleMax] : title;
    }

    // ---------------------------------------------------------------- deciding

    /// <summary>
    /// Who the console says won: the better seed, with an upset one time in four — decided by a
    /// hash of the match and its two sides, so the same click gives the same result every run and
    /// a screenshot can be taken twice.
    /// </summary>
    internal string SimulatedWinner(TournamentDetail t, TournamentMatch m)
    {
        var a = m.Entrant1Id!;
        var b = m.Entrant2Id!;
        int seedA = EntrantOf(t, a)?.Seed ?? 9999;
        int seedB = EntrantOf(t, b)?.Seed ?? 9999;
        var better = seedA <= seedB ? a : b;
        var worse = better == a ? b : a;
        bool upset = TournamentRules.StableHash($"{m.Id}|{a}|{b}") % 4 == 0;
        return upset ? worse : better;
    }

    private PreviewOutcome Decide(TournamentDetail t, TournamentMatch m, string winnerEntrantId)
    {
        // Read before deciding: the sides are what the notice goes to.
        var sides = SidesOf(t, m).ToList();
        var winners = new HashSet<string>(
            EntrantOf(t, winnerEntrantId)?.MemberIds ?? new List<string>(), StringComparer.Ordinal);

        var before = PlayableNow(t);
        var result = TournamentRules.Advance(Matches(t), m.Id, winnerEntrantId, "played", DisqualifiedOf(t));
        if (!result.Ok) throw Conflict($"Cannot record this result: {result.Refusal}");

        m.Lobby = null;
        m.PendingReport = null;
        CloseDecidedRooms(t);
        if (result.TournamentDone) Finish(t, result.ChampionEntrantId);
        var told = Tell(t, sides, viewer => Notice(t, m, "match_done", youWon: winners.Contains(viewer)));
        return new PreviewOutcome(told.ToViewer.Concat(TurnsOpened(t, before)).ToList());
    }

    private bool Decidable(TournamentDetail t, TournamentMatch m)
    {
        if (!TournamentRules.Playable(m)) return false;
        var outSet = DisqualifiedOf(t);
        return !(outSet.Contains(m.Entrant1Id!) && outSet.Contains(m.Entrant2Id!));
    }

    private static void Finish(TournamentDetail t, string? champion)
    {
        if (t.Status != "running") return;
        t.Status = "finished";
        t.WinnerEntrantId = champion;
        t.FinishedAt = TournamentDemoData.Utc(DateTime.Now);
        // Nobody's place moves in here, so today's are those of the day it ended.
        t.FinalBadges = true;
    }

    /// <summary>The detail only attaches a room to a PENDING match, so a decided one shows none.</summary>
    private static void CloseDecidedRooms(TournamentDetail t)
    {
        foreach (var m in t.Matches ?? new List<TournamentMatch>())
        {
            if (m.Status != "pending") m.Lobby = null;
        }
    }

    // ---------------------------------------------------------------- entrants and seats

    private PreviewOutcome AcceptCore(TournamentDetail t, TournamentEntrant e)
    {
        bool seat = ClaimSeat(t);
        var next = seat ? "confirmed" : "waitlist";
        if (e.Status is not ("pending" or "waitlist"))
        {
            if (seat) ReleaseSeat(t);
            throw Conflict("That entrant is not awaiting a decision.");
        }
        e.Status = next;
        // entry_promoted when it lands on the waiting list: the server's choice of kind, copied.
        return Tell(t, e.MemberIds ?? new List<string>(), _ => new TournamentUpdateNotice
        {
            Kind = next == "confirmed" ? "entry_accepted" : "entry_promoted",
            TournamentId = t.Id,
            TournamentName = DisplayNameOf(t),
        });
    }

    /// <summary>Take an entrant out; if they held a seat, give it to whoever has waited longest.
    /// Silent, as the server's promotions are.</summary>
    private void WithdrawCore(TournamentDetail t, TournamentEntrant e, string next)
    {
        if (!TournamentRules.OccupiesTournament(e.Status)) return;
        var was = e.Status;
        e.Status = next;
        if (was != "confirmed") return;

        ReleaseSeat(t);
        int free = Math.Max(0, (t.Capacity ?? 0) - (t.ConfirmedCount ?? 0));
        if (free <= 0) return;

        var promote = TournamentRules.PromoteFromWaitlist(
            Entrants(t).Select(x => (x.Id, x.Status, RegisteredAt(t, x.Id))), free);
        foreach (var pid in promote)
        {
            if (!ClaimSeat(t)) break;
            EntrantOf(t, pid)!.Status = "confirmed";
        }
    }

    /// <summary>A seat is CLAIMED, and only while registration is open — the server's
    /// conditional UPDATE, which is why accepting outside registration lands on the waiting
    /// list.</summary>
    private static bool ClaimSeat(TournamentDetail t)
    {
        int confirmed = t.ConfirmedCount ?? 0;
        if (t.Status != "registration" || confirmed >= (t.Capacity ?? 0)) return false;
        t.ConfirmedCount = confirmed + 1;
        return true;
    }

    private static void ReleaseSeat(TournamentDetail t)
        => t.ConfirmedCount = Math.Max(0, (t.ConfirmedCount ?? 0) - 1);

    private void SignUpOne(TournamentDetail t)
    {
        bool team = t.Format != "1v1" && t.TeamSource != "draft";
        int size = team ? TournamentRules.RosterSizeFor(t.Format) : 1;

        var members = new List<string>();
        for (int k = 0; k < size; k++)
        {
            var uid = $"sim-u{++_seq}";
            _userNames[uid] = FreshName(t, ExtraPlayerNames, TournamentDemoData.PlayerNamePool, members);
            members.Add(uid);
        }

        bool seat = t.EntryMode != "approval" && ClaimSeat(t);
        var status = TournamentRules.EntryStatusFor(t.EntryMode, seat);
        var name = team
            ? FreshTeamName(t)
            : _userNames[members[0]];
        AddEntrant(t, name, members, members[0], status, solo: !team);
    }

    private TournamentEntrant AddEntrant(
        TournamentDetail t, string displayName, List<string> members, string captain, string status, bool solo)
    {
        var e = new TournamentEntrant
        {
            Id = $"sim-e{++_seq}",
            Kind = solo ? "solo" : "team",
            DisplayName = displayName,
            CaptainUserId = captain,
            Status = status,
            MemberIds = members.ToList(),
            Members = members
                .Select(u => new TournamentEntrantMember { UserId = u, DisplayName = NameOf(u) })
                .ToList(),
        };
        Entrants(t).Add(e);
        _registeredAt[Key(t, e.Id)] = ++_clock;
        return e;
    }

    private string FreshName(
        TournamentDetail t, IReadOnlyList<string> extra, IReadOnlyList<string> samples, List<string> alsoTaken)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in Entrants(t))
        {
            if (!string.IsNullOrEmpty(e.DisplayName)) used.Add(e.DisplayName!);
            foreach (var u in e.MemberIds ?? new List<string>()) used.Add(NameIn(t, u));
        }
        foreach (var u in alsoTaken) used.Add(NameOf(u));

        foreach (var candidate in samples.Concat(extra))
        {
            if (!used.Contains(candidate)) return candidate;
        }
        // Past the pools: the first name again, numbered.
        for (int n = 2; ; n++)
        {
            var candidate = $"{extra[0]} {n}";
            if (!used.Contains(candidate)) return candidate;
        }
    }

    private string FreshTeamName(TournamentDetail t)
    {
        var used = new HashSet<string>(
            Entrants(t).Select(e => e.DisplayName ?? ""), StringComparer.OrdinalIgnoreCase);
        foreach (var candidate in TournamentDemoData.TeamNamePool.Concat(ExtraTeamNames))
        {
            if (!used.Contains(candidate)) return candidate;
        }
        for (int n = 2; ; n++)
        {
            var candidate = $"{ExtraTeamNames[0]} {n}";
            if (!used.Contains(candidate)) return candidate;
        }
    }

    // ---------------------------------------------------------------- plumbing

    /// <summary>
    /// An invented rating for anybody, from their id: the same person always gets the same
    /// number, so seeding is repeatable. Wide enough apart that seeding visibly orders people.
    /// </summary>
    internal static (double Rating, double Rd)? PseudoRating(string userId)
    {
        uint h = TournamentRules.StableHash(userId);
        uint h2 = TournamentRules.StableHash(userId + "#rd");
        return (1150d + h % 700, 50d + h2 % 150);
    }

    private void Normalise(TournamentDetail t)
    {
        t.Entrants ??= new List<TournamentEntrant>();
        t.Matches ??= new List<TournamentMatch>();
        t.ManagerUserIds ??= new List<string>();
        t.Managers ??= new List<TournamentEntrantMember>();
        t.ConfirmedCount ??= t.Entrants.Count(e => e.Status == "confirmed");
        TournamentDemoData.DressPlayers(t);

        // The order the samples list people in is the order they signed up in.
        foreach (var e in t.Entrants)
        {
            _registeredAt[Key(t, e.Id)] = ++_clock;
        }

        if (t.Matches.Count > 0 && t.RoundsTotal is int rounds)
        {
            TournamentRules.EnsureLinks(t.Matches, rounds);
        }
        CloseDecidedRooms(t);
    }

    private TournamentSummary Summary(TournamentDetail t) => new()
    {
        Id = t.Id,
        Name = DisplayNameOf(t),
        ModId = t.ModId,
        OwnerUserId = t.OwnerUserId,
        Format = t.Format,
        TeamSource = t.TeamSource,
        EntryMode = t.EntryMode,
        Status = t.Status,
        Capacity = t.Capacity,
        ConfirmedCount = t.ConfirmedCount,
        // The server's entrant_count counts who still holds a place, not everybody who ever asked.
        EntrantCount = Entrants(t).Count(e => TournamentRules.OccupiesTournament(e.Status)),
        PendingCount = Entrants(t).Count(e => e.Status == "pending"),
        RosterSize = TournamentRules.RosterSizeFor(t.Format),
        HasGames = HasGames(t),
        Visibility = t.Visibility,
        CreatedAt = t.CreatedAt,
        LastActivityAt = t.LastActivityAt,
        StartsAt = t.StartsAt,
        FinishedAt = t.FinishedAt,
    };

    /// <summary>A sample is named in the language of the moment; a created one keeps its name.</summary>
    private static string DisplayNameOf(TournamentDetail t)
        => TournamentDemoData.NameKeyOf(t.Id) is { } key ? Strings.Get(key) : t.Name;

    private PreviewOutcome Tell(
        TournamentDetail t, IEnumerable<string> recipients, Func<string, TournamentUpdateNotice> noticeFor)
    {
        var viewer = ViewerOf(t.Id);
        return recipients.Contains(viewer, StringComparer.Ordinal)
            ? new PreviewOutcome(new[] { noticeFor(viewer) })
            : PreviewOutcome.Nothing;
    }

    private TournamentUpdateNotice Notice(
        TournamentDetail t, TournamentMatch m, string kind, string? lobbyId = null, bool? youWon = null, string? rivalOf = null) => new()
    {
        Rival = RivalOf(t, m, rivalOf),
        OpenedByRival = kind == "room_opened" && m.Lobby?.HostUserId is { } host
            ? !Entrants(t).Any(e => IsMemberOf(e, host) && IsMemberOf(e, rivalOf ?? ""))
            : null,
        Kind = kind,
        TournamentId = t.Id,
        TournamentName = DisplayNameOf(t),
        TournamentMatchId = m.Id,
        Round = m.Round,
        RoundsTotal = t.RoundsTotal,
        LobbyId = lobbyId,
        YouWon = youWon,
    };

    /// <summary>Who somebody has in front of them in a match, as the server says it: a player with
    /// their photo and badge in a 1v1, a team by its name.</summary>
    private static TournamentRival? RivalOf(TournamentDetail t, TournamentMatch m, string? userId)
    {
        if (userId == null) return null;
        var one = EntrantOf(t, m.Entrant1Id ?? "");
        var two = EntrantOf(t, m.Entrant2Id ?? "");
        var rival = one != null && IsMemberOf(one, userId) ? two : one;
        if (rival == null) return null;
        bool team = t.Format is "2v2" or "3v3";
        var player = team ? null : rival.Members?.FirstOrDefault();
        return new TournamentRival
        {
            EntrantId = rival.Id, Name = rival.DisplayName, IsTeam = team,
            UserId = player?.UserId, AvatarUrl = player?.AvatarUrl,
            LadderRank = player?.LadderRank is > 0 ? player.LadderRank : null,
            LadderRating = player?.LadderRank is > 0 ? player.LadderRating : null,
        };
    }

    private string LobbyIdFor(TournamentDetail t, TournamentMatch m)
    {
        // A fresh code every time a room opens, so a room opened again after a replay is a
        // different room — which it is, on the server.
        // Crockford base32, the alphabet the server's shortId uses.
        const string alphabet = "0123456789ABCDEFGHJKMNPQRSTVWXYZ";
        int n = ++_seq;
        ulong h = ((ulong)TournamentRules.StableHash($"{t.Id}|{m.Id}|{n}") << 32)
                  | TournamentRules.StableHash($"{n}|{m.Id}|{t.Id}");
        var chars = new char[8];
        for (int i = 0; i < chars.Length; i++)
        {
            chars[i] = alphabet[(int)(h % 32)];
            h /= 32;
        }
        return new string(chars);
    }

    private TournamentDetail? Find(string? id)
        => string.IsNullOrEmpty(id)
            ? null
            : _store.FirstOrDefault(t => string.Equals(t.Id, id, StringComparison.Ordinal));

    private TournamentDetail Get(string id) => Find(id) ?? throw NotFound("Tournament");

    private TournamentDetail AsManager(string id)
    {
        var t = Get(id);
        if (!Runs(t, ViewerOf(id))) throw Forbidden();
        return t;
    }

    private TournamentDetail AsOwner(string id)
    {
        var t = Get(id);
        if (!string.Equals(t.OwnerUserId, ViewerOf(id), StringComparison.Ordinal)) throw Forbidden();
        return t;
    }

    private static bool Runs(TournamentDetail t, string userId)
        => string.Equals(t.OwnerUserId, userId, StringComparison.Ordinal)
           || (t.ManagerUserIds?.Contains(userId) ?? false);

    private static bool IsMember(TournamentDetail t, string userId)
        => (t.Entrants ?? new List<TournamentEntrant>()).Any(e => IsMemberOf(e, userId));

    private static bool IsMemberOf(TournamentEntrant e, string userId)
        => e.MemberIds?.Contains(userId) ?? false;

    private bool KnowsUser(string userId)
        => _userNames.ContainsKey(userId)
           || _store.Any(t => IsMember(t, userId));

    private static List<TournamentEntrant> Entrants(TournamentDetail t) => t.Entrants ??= new();

    private static List<TournamentMatch> Matches(TournamentDetail t) => t.Matches ??= new();

    private static TournamentEntrant? EntrantOf(TournamentDetail t, string? entrantId)
        => string.IsNullOrEmpty(entrantId)
            ? null
            : Entrants(t).FirstOrDefault(e => string.Equals(e.Id, entrantId, StringComparison.Ordinal));

    private static TournamentMatch? MatchOf(TournamentDetail t, string matchId)
        => Matches(t).FirstOrDefault(m => string.Equals(m.Id, matchId, StringComparison.Ordinal));

    private static IEnumerable<string> SidesOf(TournamentDetail t, TournamentMatch m)
        => (EntrantOf(t, m.Entrant1Id)?.MemberIds ?? new List<string>())
            .Concat(EntrantOf(t, m.Entrant2Id)?.MemberIds ?? new List<string>());

    private static HashSet<string> DisqualifiedOf(TournamentDetail t)
        => new(Entrants(t).Where(e => e.Status == "disqualified").Select(e => e.Id), StringComparer.Ordinal);

    private static string EntrantName(TournamentDetail t, string? entrantId)
        => EntrantOf(t, entrantId)?.DisplayName ?? "?";

    private string NameOf(string userId)
        => _userNames.TryGetValue(userId, out var name) ? name : userId;

    /// <summary>A person's name as THIS tournament knows them; two samples reuse user ids.</summary>
    private string NameIn(TournamentDetail t, string userId)
    {
        foreach (var e in Entrants(t))
        {
            var member = e.Members?.FirstOrDefault(x => x.UserId == userId);
            if (!string.IsNullOrEmpty(member?.DisplayName)) return member!.DisplayName!;
            if (e.MemberIds is { Count: 1 } ids && ids[0] == userId && !string.IsNullOrEmpty(e.DisplayName))
                return e.DisplayName!;
        }
        return NameOf(userId);
    }

    private long RegisteredAt(TournamentDetail t, string entrantId)
        => _registeredAt.TryGetValue(Key(t, entrantId), out var at) ? at : long.MaxValue;

    private static string Key(TournamentDetail t, string entrantId) => t.Id + "/" + entrantId;

    private static TournamentDetail Clone(TournamentDetail t)
        => JsonSerializer.Deserialize<TournamentDetail>(JsonSerializer.Serialize(t))!;

    private static string OneOf(string value, string[] allowed, string field)
        => allowed.Contains(value) ? value : throw BadRequest($"{field} must be one of: {string.Join(", ", allowed)}");

    private static PreviewOutcome Stuck() => new(Array.Empty<TournamentUpdateNotice>(), Stuck: true);

    // ---------------------------------------------------------------- the server's refusals

    private static LobbyApiException Error(
        int status, string code, string message, Dictionary<string, object?>? details = null)
        => new(status, code, message, details);

    private static LobbyApiException NotFound(string what) => Error(404, "not_found", $"{what} not found.");

    private static LobbyApiException Forbidden() => Error(403, "forbidden", "Action not allowed for this user.");

    private static LobbyApiException Conflict(string message) => Error(409, "conflict", message);

    private static LobbyApiException BadRequest(string message) => Error(400, "bad_request", message);

    private static LobbyApiException NotTeamCaptain()
        => Error(403, "not_team_captain", "Only the captain of this team can do that.");

    private static LobbyApiException RosterInvalid(string reason)
        => Error(400, "roster_invalid", "That line-up cannot enter this tournament.",
                 new Dictionary<string, object?> { ["reason"] = reason });

    private static LobbyApiException TournamentClosed()
        => Error(409, "tournament_closed", "Registration for this tournament is not open.");

    private static LobbyApiException MatchNotReady()
        => Error(409, "tournament_match_not_ready", "This match is not ready to be played.");
}
