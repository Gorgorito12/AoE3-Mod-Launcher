using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// TEAM tournaments, from the player's side: entering a 2v2 or 3v3 in each of its three modes,
/// the organiser forming the teams of a draft, and "My teams".
///
/// <para><b>Why this file exists.</b> The Enter button posted an empty body for every format,
/// with a comment promising a team picker that did not exist — so the server refused every
/// registered and every ad-hoc entry, a draft could never be turned into teams, and the launcher
/// had the whole team API and no screen for any of it. No team tournament could be played from
/// the launcher at all.</para>
///
/// <para><b>Every call goes through <see cref="TournamentApi"/></b>, the teams' included, so the
/// preview answers them from its simulator and never reaches the real server — the rule
/// <c>TournamentPreviewTests.NoTournamentCallGoesAroundTheSwappableServer</c> enforces.</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>Team invitations waiting for me, for the "My teams" button.</summary>
    private int _teamInviteCount;

    /// <summary>The server answered 404 to a search: it predates it, so stop offering the box.</summary>
    private bool _playerSearchUnavailable;

    // ---------------------------------------------------------------- entering

    /// <summary>Shows the enrol window. Tests swap it: a modal would stop their thread.</summary>
    internal Action<EnrollDialog> EnrollHost = dialog => dialog.ShowDialog();

    /// <summary>
    /// The enrol window of a tournament: entering, or "my entry" for somebody already in. It sends
    /// the entry itself and stays open to say what came of it; the page behind asks again after.
    /// </summary>
    internal async Task OpenEnrollAsync(TournamentDetail t)
    {
        var me = TournamentViewerId(t);
        var saved = t.Format != "1v1" && t.TeamSource == "registered"
                    && TournamentPermissions.MyEntrant(t, me) == null;
        var teams = saved ? (await TournamentApi.GetMyTeamsAsync()).Teams : null;
        var mod = string.IsNullOrEmpty(t.ModId) ? null : ModRegistry.Find(t.ModId);
        var search = PlayerSearch();
        var dialog = new EnrollDialog(t, me, mod, mod == null || !string.IsNullOrEmpty(GetInstallPath(mod)), teams,
            RecentTeammates(me), OnlinePlayerCandidates().Select(c => new EnrollPlayer(c.Id, c.Label, true)).ToList(),
            new EnrollActions
            {
                Enter = body => TournamentApi.EnterTournamentAsync(t.Id, body),
                Withdraw = entrant => TournamentApi.WithdrawFromTournamentAsync(t.Id, entrant),
                Reload = () => TournamentApi.GetTournamentAsync(t.Id),
                ErrorText = TournamentErrorText,
                OpenMyTeams = () => _ = OpenMyTeamsAsync(),
                OpenModInLibrary = mod == null || _openModInLibrary == null ? null : () => GoToLibrary(mod),
                Search = search == null ? null : async q =>
                {
                    var online = new HashSet<string>(_globalOnlineUsers.Select(u => u.UserId), StringComparer.Ordinal);
                    return (await search(q)).Select(c => new EnrollPlayer(c.Id, c.Label, online.Contains(c.Id))).ToList();
                },
            });
        var name = me == null ? null : MyDisplayName(me);
        if (name != null) dialog.KnowName(me!, name);
        try { dialog.Owner = OwnerWindow(); } catch { /* off-tree */ }
        EnrollHost(dialog);
    }

    /// <summary>Who played with this player lately, from the history already loaded. Nothing is
    /// fetched for it: without the history the group is simply not there.</summary>
    private IReadOnlyList<EnrollPlayer> RecentTeammates(string? me)
    {
        if (_historyRows == null) return Array.Empty<EnrollPlayer>();
        var online = new HashSet<string>(_globalOnlineUsers.Select(u => u.UserId), StringComparer.Ordinal);
        var now = DateTimeOffset.UtcNow;
        var players = new List<EnrollPlayer>();
        foreach (var row in _historyRows.Take(20))
        {
            string? ago = DateTimeOffset.TryParse(row.EndedAt, out var ended) ? RoomAgeFormat.Coarse(now - ended) : null;
            foreach (var other in row.Participants)
            {
                if (other.UserId == me || players.Any(p => p.Id == other.UserId)) continue;
                var name = string.IsNullOrEmpty(other.DisplayName) ? other.DiscordUsername : other.DisplayName;
                players.Add(new EnrollPlayer(other.UserId, name, online.Contains(other.UserId), ago));
            }
        }
        return players.Take(5).ToList();
    }

    // ---------------------------------------------------------------- draft

    /// <summary>The solo entrants of a draft that are still waiting for a team.</summary>
    internal static List<TournamentEntrant> DraftPlayersWithoutTeam(TournamentDetail t)
        => (t.Entrants ?? new List<TournamentEntrant>())
            .Where(e => string.Equals(e.Kind, "solo", StringComparison.Ordinal)
                        && e.Status is "pending" or "confirmed" or "waitlist")
            .ToList();

    /// <summary>The tag of the draft bar, so the tests find it.</summary>
    internal const string DraftTeamsBarTag = "TournamentDraftTeamsBar";

    /// <summary>
    /// "N players without a team" and the organiser's button to form one, above the entrant
    /// table of a draft tournament.
    /// </summary>
    private UIElement BuildDraftTeamsBar(TournamentDetail t, int withoutTeam)
    {
        var grid = new System.Windows.Controls.Grid();
        grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = GridLength.Auto });

        var text = new System.Windows.Controls.TextBlock
        {
            Text = Strings.Format("MpTournamentWithoutTeam", withoutTeam, TournamentPermissions.RosterSizeOf(t)),
            TextWrapping = TextWrapping.Wrap,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 12, 0),
        };
        text.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "MpCautionText");
        text.SetResourceReference(System.Windows.Controls.TextBlock.FontSizeProperty, "MpLabelSize");
        grid.Children.Add(text);

        var button = new System.Windows.Controls.Button { Content = Strings.Get("MpTournamentFormTeam") };
        button.SetResourceReference(FrameworkElement.StyleProperty, "MpPrimaryButton");
        // Enabled only when there are enough players for one team.
        button.IsEnabled = withoutTeam >= TournamentPermissions.RosterSizeOf(t);
        button.Click += (_, _) => { _ = RunTournamentActionAsync(() => FormDraftTeamAsync(t)); };
        System.Windows.Controls.Grid.SetColumn(button, 1);
        grid.Children.Add(button);

        var bar = new System.Windows.Controls.Border
        {
            Child = grid,
            Tag = DraftTeamsBarTag,
            Margin = new Thickness(0, 0, 0, 14),
            Padding = new Thickness(12, 9, 12, 9),
            CornerRadius = (CornerRadius)Application.Current.FindResource("RadiusRow"),
            MaxWidth = 760,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        bar.SetResourceReference(System.Windows.Controls.Border.BackgroundProperty, "MpField");
        return bar;
    }

    /// <summary>The organiser folds exactly one side's worth of solo players into a team.</summary>
    private async Task FormDraftTeamAsync(TournamentDetail t)
    {
        int size = TournamentPermissions.RosterSizeOf(t);
        var solos = DraftPlayersWithoutTeam(t);
        var dlg = new PlayerPickerDialog(
            Strings.Get("MpTournamentFormTeamTitle"),
            Strings.Format("MpTournamentFormTeamIntro", size),
            Strings.Get("MpPickPlayers"),
            solos.Select(e => new PickCandidate(e.Id, e.DisplayName ?? e.Id)).ToList(),
            required: size,
            okLabel: Strings.Get("MpTournamentFormTeamOk"),
            nameLabel: Strings.Get("MpTournamentFormTeamName"),
            nameRequired: false);
        if (!Show(dlg)) return;
        var name = string.IsNullOrWhiteSpace(dlg.EnteredName) ? null : dlg.EnteredName;
        await TournamentApi.MergeTournamentEntrantsAsync(t.Id, dlg.SelectedIds.ToList(), name);
    }

    // ---------------------------------------------------------------- my teams

    private async void TournamentsMyTeams_Click(object sender, RoutedEventArgs e) => await OpenMyTeamsAsync();

    /// <summary>"My teams" while it is open. It holds the launcher's other windows until it is closed.</summary>
    private MyTeamsWindow? _myTeams;

    /// <summary>Open "My teams" on the tournament server in use, on an invitation if one is named.</summary>
    internal async Task OpenMyTeamsAsync(string? invite = null)
    {
        if (TournamentApiOrNull is not { } api) return;
        var online = new HashSet<string>(_globalOnlineUsers.Select(u => u.UserId), StringComparer.Ordinal);
        var window = new MyTeamsWindow(api, TournamentViewerId(null), OnlinePlayerCandidates, PlayerSearch(),
            online.Contains, () => _ = RunSignInDialogAsync(), invite)
        {
            LinkPlayer = _demoTournaments ? null
                : (face, name, member) => LinkPerson(face, name, member.UserId, MyTeamsView.NameOf(member), null, member.AvatarUrl),
        };
        try { window.Owner = OwnerWindow(); } catch { /* off-tree */ }
        _ = window.LoadAsync();
        _myTeams = window;
        try { window.ShowDialog(); }
        finally { _myTeams = null; }
        await RefreshTeamInvitesAsync();
        if (window.Changed) await RefreshTournamentsAsync(force: true);
    }

    /// <summary>How many team invitations are waiting, for the button's label. Silent on failure:
    /// a server older than teams simply has none.</summary>
    internal async Task RefreshTeamInvitesAsync()
    {
        if (TournamentApiOrNull is not { } api) return;
        if (!_demoTournaments && _session?.CurrentUser == null)
        {
            _teamInviteCount = 0;
            UpdateMyTeamsButton();
            return;
        }
        try
        {
            var mine = await api.GetMyTeamsAsync();
            if (!ReferenceEquals(api, TournamentApiOrNull)) return;
            _teamInviteCount = mine.Invites?.Count ?? 0;
        }
        catch
        {
            _teamInviteCount = 0;
        }
        UpdateMyTeamsButton();
    }

    /// <summary>Who the presence socket says is connected, for the connection menu.</summary>
    internal int OnlinePlayerCount => _globalOnlineUsers.Count;

    /// <summary>How many team invitations are waiting, for the account menu.</summary>
    internal int TeamInviteCount => _teamInviteCount;

    /// <summary>
    /// Somebody invited me to a team (<c>team_invite</c> on the global socket). Only a doorbell:
    /// the invitation itself is a row, waiting in "My teams" whether or not this arrives.
    /// </summary>
    private void HandleTeamInviteFrame(string json)
    {
        TeamInviteNotice? n;
        try { n = JsonSerializer.Deserialize<TeamInviteNotice>(json); }
        catch { return; }
        if (n == null) return;

        var invite = n.InviteId;
        void Open()
        {
            _bringMultiplayerToFront?.Invoke();
            _ = OpenMyTeamsAsync(invite);
        }
        // Without the invitation's id there is nothing to answer here, only somewhere to look.
        var acts = string.IsNullOrEmpty(invite)
            ? new[] { new AppToast.ToastAction(Strings.Get("MtToastView"), AppToast.ToastButton.Solid, Open) }
            : new[]
            {
                new AppToast.ToastAction(Strings.Get("MtToastDecline"), AppToast.ToastButton.Solid,
                    () => _ = AnswerTeamInviteAsync(invite, n.TeamName ?? "", accept: false)),
                new AppToast.ToastAction(Strings.Get("MtToastAccept"), AppToast.ToastButton.Action,
                    () => _ = AnswerTeamInviteAsync(invite, n.TeamName ?? "", accept: true)),
            };
        _showAppToast?.Invoke(TeamInviteToast(n.TeamName ?? "", acts, Open));
        _ = RefreshTeamInvitesAsync();
    }

    /// <summary>News on purpose: unlike a room invitation it does not expire, it waits in My teams, so
    /// "Do not disturb" silences the card and loses nothing. A click on the card opens it there.</summary>
    internal static AppToast.ToastOptions TeamInviteToast(string team, IReadOnlyList<AppToast.ToastAction> actions, Action? open = null) => new(
        AppToast.ToastTone.Info,
        AppToast.ToastIcon.Plus,
        Strings.Format("MpTeamsInviteToastTitle", team),
        Strings.Get("MpTeamsInviteToastBody"),
        actions,
        AutoDismissMs: 20000,
        PreferDesktop: true,
        Crest: new AppToast.ToastCrest(EnrollView.CrestOf(team), team),
        OnOpen: open);

    internal static AppToast.ToastOptions TeamJoinedToast(string team, IReadOnlyList<AppToast.ToastAction> actions) => new(
        AppToast.ToastTone.Ok,
        AppToast.ToastIcon.Check,
        Strings.Format("MtToastJoinedTitle", team),
        Strings.Get("MtToastJoinedBody"),
        actions,
        PreferDesktop: true,
        Cause: ToastCause.Answer,
        Crest: new AppToast.ToastCrest(EnrollView.CrestOf(team), team));

    internal static AppToast.ToastOptions TeamDeclinedToast(string team) => new(
        AppToast.ToastTone.Neutral,
        AppToast.ToastIcon.Stop,
        Strings.Get("MtToastDeclinedTitle"),
        Strings.Format("MtToastDeclinedBody", team),
        Array.Empty<AppToast.ToastAction>(),
        PreferDesktop: true,
        Cause: ToastCause.Answer,
        Crest: new AppToast.ToastCrest(EnrollView.CrestOf(team), team));

    /// <summary>The invitation answered from its card, without opening the window.</summary>
    private async Task AnswerTeamInviteAsync(string invite, string team, bool accept)
    {
        if (TournamentApiOrNull is not { } api) return;
        try
        {
            if (accept) await api.AcceptTeamInviteAsync(invite);
            else await api.DeclineTeamInviteAsync(invite);
        }
        catch (LobbyApiException ex)
        {
            _showAppToast?.Invoke(new AppToast.ToastOptions(AppToast.ToastTone.Warn, AppToast.ToastIcon.Warn, Strings.Get("MpTournamentActionFailed"), TournamentErrorText(ex), Array.Empty<AppToast.ToastAction>(),
                PreferDesktop: true, Cause: ToastCause.Answer));
            return;
        }
        catch (Exception ex) when (ex is System.Net.Http.HttpRequestException or TaskCanceledException)
        {
            _showAppToast?.Invoke(new AppToast.ToastOptions(AppToast.ToastTone.Warn, AppToast.ToastIcon.Warn, Strings.Get("MpTournamentActionFailed"), Strings.Get("ToastNoServer"), Array.Empty<AppToast.ToastAction>(),
                PreferDesktop: true, Cause: ToastCause.Answer));
            return;
        }
        _showAppToast?.Invoke(accept
            ? TeamJoinedToast(team, new[]
            {
                new AppToast.ToastAction(Strings.Get("MtToastView"), Kind: AppToast.ToastButton.Solid, OnClick: () =>
                {
                    _bringMultiplayerToFront?.Invoke();
                    _ = OpenMyTeamsAsync();
                }),
            })
            : TeamDeclinedToast(team));
        await RefreshTeamInvitesAsync();
    }

    // ---------------------------------------------------------------- players to choose from

    /// <summary>Everybody online right now, as picker candidates.</summary>
    internal IReadOnlyList<PickCandidate> OnlinePlayerCandidates()
        => _globalOnlineUsers
            .Where(u => !string.IsNullOrEmpty(u.UserId))
            .Select(u => new PickCandidate(u.UserId, string.IsNullOrEmpty(u.Login) ? u.UserId : u.Login))
            .ToList();

    /// <summary>
    /// The search the pickers offer, or null when the server cannot search (it answered 404
    /// once) — a box that never finds anybody reads as broken.
    /// </summary>
    private Func<string, Task<IReadOnlyList<PickCandidate>>>? PlayerSearch()
    {
        if (_playerSearchUnavailable || TournamentApiOrNull is not { } api) return null;
        return async q =>
        {
            try
            {
                var found = await api.SearchPlayersAsync(q);
                return (found.Users ?? new List<PlayerSearchResult>())
                    .Select(u => new PickCandidate(u.UserId, u.DisplayName ?? u.UserId))
                    .ToList();
            }
            catch (LobbyApiException ex) when (ex.Status == 404)
            {
                _playerSearchUnavailable = true;
                return Array.Empty<PickCandidate>();
            }
        };
    }

    private string MyDisplayName(string me)
    {
        var online = _globalOnlineUsers.FirstOrDefault(u => string.Equals(u.UserId, me, StringComparison.Ordinal));
        if (online != null && !string.IsNullOrEmpty(online.Login)) return online.Login;
        var user = _session?.CurrentUser;
        if (user != null && string.Equals(user.Id, me, StringComparison.Ordinal))
            return string.IsNullOrEmpty(user.DisplayName) ? me : user.DisplayName!;
        return Strings.Get("MpTeamsYou");
    }

    private static string TeamLabel(string? name, string? tag)
        => string.IsNullOrWhiteSpace(tag) ? name ?? "" : $"{name} [{tag}]";

    private Window? OwnerWindow()
    {
        try { return Window.GetWindow(this); } catch { return null; }
    }

    private bool Show(Window dialog)
    {
        try { dialog.Owner = OwnerWindow(); } catch { /* off-tree */ }
        return dialog.ShowDialog() == true;
    }
}
