using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// "It's your turn to play" away from the tournament's page (design 155g and 155h): the number on the
/// two tabs and the notice with its two buttons.
/// </summary>
public partial class MultiplayerTab
{
    // ---- The number ----

    /// <summary>In how many tournaments a match waits for the player.</summary>
    internal int TournamentTurns { get; private set; }

    /// <summary><see cref="TournamentTurns"/> moved: the MULTIPLAYER tab belongs to the window.</summary>
    internal event Action? TournamentTurnsChanged;

    /// <summary>Counts again from the list in hand. Called wherever that list is written.</summary>
    private void CountTournamentTurns()
    {
        var turns = _demoTournaments || _session?.Status == MultiplayerSession.SessionStatus.SignedIn
            ? TournamentPage.Turns(_tournaments) : 0;
        if (turns != TournamentTurns)
        {
            TournamentTurns = turns;
            TournamentTurnsChanged?.Invoke();
        }
        PaintTournamentsTabCount();
    }

    /// <summary>The number beside TOURNAMENTS, also with the page open (design 155a).</summary>
    private void PaintTournamentsTabCount()
    {
        var shown = TournamentTurns;
        SubtabTournamentsBadge.Visibility = shown > 0 ? Visibility.Visible : Visibility.Collapsed;
        SubtabTournamentsCount.Text = MessagesView.Badge(shown);
        System.Windows.Automation.AutomationProperties.SetName(SubtabTournaments,
            shown > 0 ? FriendsView.Dotted(Strings.Get("MpSubtabTournaments"), TurnsText(shown)) : Strings.Get("MpSubtabTournaments"));
        SubtabTournaments.ToolTip = shown > 0 ? TooltipHelper.Wrap(TurnsText(shown)) : null;
    }

    /// <summary>What the number says in words, for the hover and for a screen reader.</summary>
    internal static string TurnsText(int turns)
        => turns == 1 ? Strings.Get("TpTurnsOne") : Strings.Format("TpTurnsMany", turns);

    /// <summary>Signed out, or another account: the list in hand is not theirs.</summary>
    private void ForgetTournamentTurns()
    {
        if (_demoTournaments) return;
        _tournamentsFetchedUtc = DateTime.MinValue;
        CountTournamentTurns();
    }

    // ---- The notice ----

    /// <summary>Matches the REST client's options: SQLite has no booleans, so a raw
    /// 0/1 must not throw and take a whole frame down with it.</summary>
    private static readonly JsonSerializerOptions TournamentJson = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new TolerantBoolConverter(), new TolerantNullableBoolConverter() },
    };

    /// <summary>
    /// Something in a tournament moved.
    ///
    /// <para>It arrives on the GLOBAL socket rather than the room's, because by the time a
    /// bracket advances the room has been closed for minutes. Handled the same way the
    /// rating correction is: a notice, and the list again, which the number on the tab reads.</para>
    /// </summary>
    /// <remarks><c>internal</c> for the tests: a push arriving while the preview is open has to
    /// refresh the SAMPLES, never replace them, and nothing else can deliver one.</remarks>
    internal void HandleTournamentUpdateFrame(string json)
    {
        TournamentUpdateNotice? n;
        try
        {
            n = JsonSerializer.Deserialize<TournamentUpdateNotice>(json, TournamentJson);
        }
        catch
        {
            return;
        }
        if (n == null) return;

        _showAppToast?.Invoke(TournamentToast(n));

        // Whatever it was, our copy is now stale.
        RereadTournaments();
    }

    /// <summary>The list and the open tournament again, with nothing to say: the server's
    /// <c>tournament_changed</c>, for one that was cancelled with a match of the player's waiting.</summary>
    internal void RereadTournaments()
    {
        _tournamentsFetchedUtc = DateTime.MinValue;
        _ = RefreshTournamentsAsync(force: true);
    }

    internal AppToast.ToastOptions TournamentToast(TournamentUpdateNotice n)
    {
        bool call = n.Kind is "match_ready" or "room_opened";
        bool good = n.Kind == "match_done" && n.YouWon == true || n.Kind is "entry_accepted" or "entry_promoted" or "room_opened";
        var toast = new AppToast.ToastOptions(
            good ? AppToast.ToastTone.Ok : AppToast.ToastTone.Info,
            good && !call ? AppToast.ToastIcon.Check : AppToast.ToastIcon.Swords,
            TournamentToastTitle(n),
            TournamentToastBody(n),
            Array.Empty<AppToast.ToastAction>(),
            PreferDesktop: true,
            Cause: TournamentToastCause(n));
        if (!call) return toast;

        if (n.TournamentId is { Length: > 0 } id && n.TournamentMatchId is { Length: > 0 } match)
            toast = toast with
            {
                Actions = new[]
                {
                    new AppToast.ToastAction(Strings.Get("ToastSeeTournament"), AppToast.ToastButton.Solid, () => _ = OpenTournamentFromCardAsync(id)),
                    n.Kind == "room_opened"
                        ? new AppToast.ToastAction(Strings.Get("MpToastJoin"), AppToast.ToastButton.Join, () => _ = PlayFromCardAsync(id, match))
                        : new AppToast.ToastAction(Strings.Get("ToastOpenMyRoom"), AppToast.ToastButton.Action, () => _ = PlayFromCardAsync(id, match)),
                },
                // One card per match: "the room is open" takes the place of "it's your turn".
                Key = "tournament-" + match,
            };

        // Whose face it is. A room somebody of the player's own team opened is not the rival's news.
        if (n.Rival is not { Name: { Length: > 0 } name } rival || n.OpenedByRival == false) return toast;
        if (rival.IsTeam == true)
            return toast with { Crest = new AppToast.ToastCrest(EnrollView.CrestOf(name), name, TeamShieldOf(rival.Seed)) };
        var person = ToastPersonOf(rival.UserId, name, rival.AvatarUrl);
        return toast with
        {
            Person = rival.LadderRank is > 0
                ? person with { Badge = BadgeOf(RoomFormat.OneVOne, null, rival.LadderRank, rival.LadderRating, null, null) ?? person.Badge }
                : person,
        };
    }

    /// <summary>
    /// What "Do not disturb" makes of a tournament push: a call to the player's own match — it is
    /// ready, its room opened, an organiser ordered it replayed — is a <see cref="Services.ToastCause.Request"/>
    /// and still shows, because an organiser can disqualify a no-show; the rest (a result, an
    /// entry accepted) is news, kept on the Tournaments page. <c>internal</c> for the tests.
    /// </summary>
    internal static ToastCause TournamentToastCause(TournamentUpdateNotice n) => n.Kind switch
    {
        "match_ready" or "room_opened" or "match_replay" => ToastCause.Request,
        _ => ToastCause.News,
    };

    /// <summary>What one push says, as the notice's title. <c>internal</c> so the tests can pin
    /// that every kind the server sends has words of its own.</summary>
    internal static string TournamentToastTitle(TournamentUpdateNotice n) => n.Kind switch
    {
        "match_ready" => n.Rival?.Name is { Length: > 0 } rival
            ? Strings.Format("ToastTurnAgainst", rival) : Strings.Get("MpTournamentToastReady"),
        "room_opened" when n.OpenedByRival == false => Strings.Get("ToastTeamOpenedRoom"),
        "room_opened" => n.Rival?.Name is { Length: > 0 } rival
            ? Strings.Format("ToastRivalOpenedRoom", rival) : Strings.Get("MpTournamentToastRoomOpened"),
        "match_done" => Strings.Get(n.YouWon == true
            ? "MpTournamentToastWon" : "MpTournamentToastLost"),
        "entry_accepted" => Strings.Get("MpTournamentToastAccepted"),
        "entry_promoted" => Strings.Get("MpTournamentToastPromoted"),
        // The server sends it to both sides when an organiser orders a tie replayed; it fell
        // through to the generic title, which says nothing about what happened.
        "match_replay" => Strings.Get("MpTournamentToastReplay"),
        _ => Strings.Get("MpSubtabTournaments"),
    };

    /// <summary>Which tournament, and the round when it is about a match to play.</summary>
    internal static string TournamentToastBody(TournamentUpdateNotice n)
        => n.Kind is "match_ready" or "room_opened" && n.Round is int round
            ? FriendsView.Dotted(n.TournamentName ?? "", TournamentPage.RoundName(round, n.RoundsTotal))
            : n.TournamentName ?? "";

    /// <summary>"See tournament": its page, whatever the launcher was showing.</summary>
    private async Task OpenTournamentFromCardAsync(string tournamentId)
    {
        // Samples on screen: a real tournament is not among them, and would empty the page.
        if (_demoTournaments && _tournamentPreview?.Contains(tournamentId) != true)
        {
            _bringMultiplayerToFront?.Invoke();
            return;
        }
        // The click can come from the desktop card, with the launcher minimised or in the tray: Jump
        // brings it to the front, after noting what it was showing.
        Jump(() =>
        {
            _activeSubtab = Subtab.Tournaments;
            RefreshFromSession();
        });
        await SelectTournamentAsync(tournamentId);
    }

    /// <summary>"Open my room" and "Join": the same way in as the button on the tournament's page, which
    /// checks the mod and joins the room when the rival has it open already.</summary>
    private async Task PlayFromCardAsync(string tournamentId, string matchId)
    {
        await OpenTournamentFromCardAsync(tournamentId);
        if (_tournamentDetail is { } t && t.Id == tournamentId
            && t.Matches?.FirstOrDefault(m => m.Id == matchId) is { Status: "pending" } match)
            await OpenTournamentMatchAsync(t, match);
    }
}
