using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Another player's profile (2026-11-18). The page is the viewer's own page drawn for a SUBJECT:
/// his standing and history are swapped into the fields the page reads for one synchronous render
/// and put back in a <c>finally</c> — the seam the sample profile already uses
/// (<see cref="TryRenderPreviewProfile"/>). So the viewer's own cached standing, which the account
/// chip and the roster read, is never touched (pinned by <c>OtherProfileTests</c>).
///
/// <para>What another player's page leaves out: Decks and Games (local files, which exist only for
/// the viewer), the badge selector and the refund notice. What it adds: "You vs them". A rating
/// he keeps private, or one still being placed, is never drawn — the server withholds it, and the
/// page would otherwise print the missing number as 0.</para>
/// </summary>
public partial class MultiplayerTab
{
    private readonly ProfileCache _profileCache = new();

    /// <summary>The player the profile window is showing; null = the viewer himself.</summary>
    private LobbyUserSummary? _profileOther;

    private bool _renderingOtherProfile;

    /// <summary>Whether the window shows somebody else (tests).</summary>
    internal bool ProfileShowsOther => _profileOther != null;

    /// <summary>
    /// Opens a player's profile: the viewer's own when it is him (or with no id), anybody else's
    /// otherwise. The window is re-pointed when it is already open, on its Overview unless told where.
    /// </summary>
    /// <param name="medalsOf">The game its medals open on: a medal's notice names it.</param>
    /// <param name="within">Pressed inside the profile's own window: the page it leaves can be gone back to.</param>
    internal void OpenProfileOf(string? userId, string? displayName, string? login = null, string? avatarUrl = null,
        string? medalsOf = null, ProfileSection section = ProfileSection.Overview, bool within = false)
    {
        if (_eloPreview)
        {
            ShowPreviewProfile(refund: false);
            return;
        }
        var self = _session?.CurrentUser?.Id;
        var decision = ProfileLinkRule.Decide(userId, self);
        if (decision == ProfileLinkRule.Target.None) return;

        if (within) _profileTrail.Leave(CaptureProfile());
        else _profileTrail.Forget();
        _profileOther = decision == ProfileLinkRule.Target.Own ? null : new LobbyUserSummary
        {
            Id = userId!,
            DisplayName = displayName ?? "",
            DiscordUsername = login ?? "",
            AvatarUrl = avatarUrl,
        };
        _profileSection = section;
        ResetProfileChoices();
        // After the reset, which forgets it, and before the page is drawn, which would ask for another game.
        _achvModPick = medalsOf;
        DiagnosticLog.Write(_profileOther == null
            ? "Profile: own profile opened."
            : $"Profile: opened another player's profile ({userId}).");

        // "My teams" holds every window that was open before it: one opened now is over it and answers, and
        // closing it leaves the player where they were.
        if (_myTeams != null) CloseProfileWindow();
        if (_profileWindow != null || ProfileBodyOverride != null)
        {
            _profileWindow?.SetSubject(_profileOther == null ? null : SubjectName(_profileOther));
            RenderProfileTab();
            _profileWindow?.Activate();
            return;
        }
        OpenProfileWindowCore(medalsOf);
    }

    private static string SubjectName(LobbyUserSummary u)
        => string.IsNullOrEmpty(u.DisplayName) ? u.DiscordUsername : u.DisplayName;

    /// <summary>
    /// Makes a name, a photo or a whole plate open that player's profile: a hand cursor, a
    /// tooltip when the element has none, and the click — never over a click it already has
    /// (those are Buttons, which this is not attached to).
    /// </summary>
    /// <param name="keyboard">False for a photo whose name beside it leads there too: Tab stops once.</param>
    internal void AttachProfileLink(FrameworkElement element, string? userId, string? displayName,
        string? login = null, string? avatarUrl = null, bool keyboard = true)
    {
        if (ProfileLinkRule.Decide(userId, _session?.CurrentUser?.Id) == ProfileLinkRule.Target.None) return;
        if (element is System.Windows.Controls.Primitives.ButtonBase) return;
        // Signed out (and every sample screen): there is no session to ask the server with.
        if (_session?.Status != MultiplayerSession.SessionStatus.SignedIn) return;
        element.Cursor = Cursors.Hand;
        if (element.ToolTip == null)
            element.ToolTip = TooltipHelper.Wrap(ProfileTip(userId, displayName ?? login));
        element.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Open();
        };
        if (keyboard) MakeKeyboardLink(element, ProfileTip(userId, displayName ?? login), "PersonLink:" + userId, Open);
        void Open() => OpenProfileOf(userId, displayName, login, avatarUrl, within: InProfileWindow(element));
    }

    /// <summary>A photo and the name beside it, both to that player's profile.</summary>
    internal void LinkPerson(FrameworkElement face, FrameworkElement name, string? userId, string? displayName,
        string? login = null, string? avatarUrl = null)
    {
        AttachProfileLink(face, userId, displayName, login, avatarUrl, keyboard: false);
        AttachProfileLink(name, userId, displayName, login, avatarUrl);
    }

    /// <summary>What a press on it does, for whoever has no mouse: Tab reaches it, Enter opens it, and it
    /// says what it does. A name is underlined under the pointer, as every link is.</summary>
    private static void MakeKeyboardLink(FrameworkElement element, string says, string id, Action open)
    {
        System.Windows.Automation.AutomationProperties.SetName(element, says);
        if (System.Windows.Automation.AutomationProperties.GetAutomationId(element).Length == 0)
            System.Windows.Automation.AutomationProperties.SetAutomationId(element, id);
        element.SetResourceReference(FrameworkElement.FocusVisualStyleProperty, "InlineLinkFocus");
        element.Focusable = true;
        element.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter || !ReferenceEquals(e.OriginalSource, element)) return;
            e.Handled = true;
            open();
        };
        if (element is not TextBlock { Inlines.Count: <= 1 } name) return;
        name.MouseEnter += (_, _) => name.TextDecorations = TextDecorations.Underline;
        name.MouseLeave += (_, _) => name.TextDecorations = null;
    }

    /// <summary>Whether this is on the profile's page rather than on the launcher's own.</summary>
    private bool InProfileWindow(DependencyObject element)
    {
        if (Window.GetWindow(element) is ProfileWindow) return true;
        if (ProfileBodyOverride is not { } page) return false;
        for (DependencyObject? at = element; at != null; at = LogicalTreeHelper.GetParent(at) ?? (at is Visual ? VisualTreeHelper.GetParent(at) : null))
            if (ReferenceEquals(at, page)) return true;
        return false;
    }

    internal static IEnumerable<System.Windows.Documents.Run> NameRunsIn(DependencyObject root)
    {
        if (root is TextBlock text)
        {
            foreach (var run in InlineLinks.Pieces(text).OfType<System.Windows.Documents.Run>())
                if (run.Tag is MatchParticipantLine) yield return run;
            yield break;
        }
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var run in NameRunsIn(child))
                yield return run;
    }

    /// <summary>A player of a History card: his profile, except the one whose page this is.</summary>
    private void LinkHistoryPlayer(FrameworkElement element, MatchParticipantLine player)
    {
        var subject = _profileOther?.Id ?? _session?.CurrentUser?.Id;
        if (string.Equals(player.UserId, subject, StringComparison.Ordinal)) return;
        AttachProfileLink(element, player.UserId, player.Name, null, player.AvatarUrl);
    }

    /// <summary>The page drawn for another player, or false when the window shows the viewer.</summary>
    private bool TryRenderOtherProfile()
    {
        if (_renderingOtherProfile || _renderingPreviewProfile || _profileOther is not { } other) return false;

        var now = DateTime.UtcNow;
        var entry = _profileCache.Get(other.Id, now);
        bool minimized = _profileWindow?.WindowState == WindowState.Minimized;
        if (!minimized && ProfileCache.NeedsFetch(entry, now)) _ = LoadOtherProfileAsync(other);

        if (_profileSection is ProfileSection.Decks or ProfileSection.Games) _profileSection = ProfileSection.Overview;

        var (standing, history, historyError, refreshing, failed) =
            (_cachedStanding, _historyRows, _historyError, _isRefreshingHistory, _standingFailed);
        _renderingOtherProfile = true;
        _cachedStanding = entry.Standing;
        _standingFailed = entry.StandingFailed && entry.Standing == null;
        _historyRows = entry.History;
        _historyError = entry.History == null ? entry.HistoryError : null;
        _isRefreshingHistory = entry.Loading && entry.History == null;
        try
        {
            RenderProfileTab();
        }
        finally
        {
            _cachedStanding = standing;
            _historyRows = history;
            _historyError = historyError;
            _isRefreshingHistory = refreshing;
            _standingFailed = failed;
            _renderingOtherProfile = false;
        }
        return true;
    }

    private async Task LoadOtherProfileAsync(LobbyUserSummary who)
    {
        var session = _session;
        if (session == null || ConnectivityState.IsOffline) return;
        var entry = _profileCache.Get(who.Id, DateTime.UtcNow);
        entry.Loading = true;
        entry.AskedUtc = DateTime.UtcNow;

        var standingTask = session.Api.GetEloAsync(who.Id);
        var historyTask = session.Api.GetHistoryAsync(who.Id);
        try
        {
            entry.Standing = await standingTask;
            entry.StandingFailed = false;
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Profile: standing of {who.Id} not read: {ex.Message}");
            entry.StandingFailed = true;
        }
        try
        {
            entry.History = (await historyTask).Matches;
            entry.HistoryError = null;
            // An entry point that knew only the id (a link from an older payload): the history
            // names him, so the card and the title say his name rather than an id.
            if (string.IsNullOrWhiteSpace(who.DisplayName) || who.DisplayName == who.Id)
            {
                var named = entry.History?.SelectMany(m => m.Participants ?? new List<MatchHistoryParticipant>())
                    .FirstOrDefault(p => p.UserId == who.Id && !string.IsNullOrWhiteSpace(p.DisplayName));
                if (named != null)
                {
                    who.DisplayName = named.DisplayName;
                    if (string.IsNullOrWhiteSpace(who.DiscordUsername)) who.DiscordUsername = named.DiscordUsername;
                    who.AvatarUrl ??= named.AvatarUrl;
                    if (ReferenceEquals(_profileOther, who)) _profileWindow?.SetSubject(SubjectName(who));
                }
            }
        }
        catch (Exception ex)
        {
            DiagnosticLog.Write($"Profile: history of {who.Id} not read: {ex.Message}");
            entry.HistoryError = ex.Message;
        }
        entry.Loading = false;

        if (_profileOther?.Id == who.Id && (_profileWindow != null || ProfileBodyOverride != null))
            RenderProfileTab();
    }

    /// <summary>A match naming these players was stored: an open profile of one of them asks again.</summary>
    private void OtherProfilesChanged(IEnumerable<string>? userIds)
    {
        var ids = userIds?.ToList();
        _profileCache.MarkStale(ids);
        foreach (var id in ids ?? new List<string>()) _achv.MarkStale(id);
        if (_profileOther is { } other && ids != null && ids.Contains(other.Id)
            && _profileWindow != null && _profileWindow.WindowState != WindowState.Minimized)
        {
            RenderProfileTab();
        }
    }

    /// <summary>Whether the subject's number on this ladder must not be drawn: his own choice, or
    /// still being placed. Only ever for somebody else.</summary>
    private bool SubjectRatingHidden(LadderStanding? ladder)
        => _renderingOtherProfile
           && (_cachedStanding?.RatingPrivate == true || ladder?.InPlacement == true);

    /// <summary>"‹ Kaiser", before the tabs: the profile this one was opened from. With none, "‹ My
    /// profile" on somebody else's, and nothing on one's own.</summary>
    private UIElement? BuildProfileReturn()
    {
        if (_profileTrail.Last == null && !_renderingOtherProfile) return null;
        var says = _profileTrail.Last == null ? Strings.Get("ReturnMyProfile") : _profileTrail.Label;
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var back = new Button { Content = line, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0) };
        line.Children.Add(SocialParts.Icon("M12 4.5L6.5 10l5.5 5.5", 14, back, 2));
        line.Children.Add(WithColumn(new TextBlock
        {
            Text = says, Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
            // A name can be longer than the window is wide.
            MaxWidth = Math.Round(150 * TextScale.CurrentFactor), TextTrimming = TextTrimming.CharacterEllipsis,
        }, 1));
        back.SetResourceReference(FrameworkElement.StyleProperty, "ProfileReturnButton");
        System.Windows.Automation.AutomationProperties.SetName(back, Strings.Format("ReturnTo", says));
        System.Windows.Automation.AutomationProperties.SetAutomationId(back, "ProfileReturn");
        back.Click += (_, _) => ReturnInProfile();
        return back;
    }

    /// <summary>What that button does, the mouse's back button and Alt + ←.</summary>
    private void ReturnInProfile()
    {
        if (_profileTrail.Back()) return;
        if (_profileOther != null) OpenProfileOf(_session?.CurrentUser?.Id, null);
    }

    private readonly ReturnTrail _profileTrail = new();

    /// <summary>The profile on screen, as the player has it now.</summary>
    private ReturnStop CaptureProfile()
    {
        var (other, section, team, rivals) = (_profileOther, _profileSection, _profileTeam, _rivalsExpanded);
        var history = (_historyKind, _historyPick, _historySearch, _historyOpen, _historyTake);
        var (mine, theirs, medals, game) = (_civsMineOrder, _civsRivalOrder, _medalFilter, _achvModPick);
        double at = _profileWindow?.ProfileScroll.VerticalOffset ?? 0;
        return new(ReturnPage.Profile, () =>
        {
            _profileOther = other;
            ResetProfileChoices();
            (_profileSection, _profileTeam, _rivalsExpanded) = (section, team, rivals);
            (_historyKind, _historyPick, _historySearch, _historyOpen, _historyTake) = history;
            (_civsMineOrder, _civsRivalOrder, _medalFilter, _achvModPick) = (mine, theirs, medals, game);
            _profileWindow?.SetSubject(other == null ? null : SubjectName(other));
            RenderProfileTab();
            if (_profileWindow is { } window) WhenLaidOut(() => window.ProfileScroll.ScrollToVerticalOffset(at));
        }, other == null ? null : SubjectName(other));
    }

    /// <summary>"You vs them": the record between the viewer and the subject, and the last three
    /// meetings. Says "never played" only when the history page was complete.</summary>
    private Border? BuildVersusCard()
    {
        if (!_renderingOtherProfile || _profileOther is not { } other) return null;
        var summary = VersusView.For(_historyRows, _session?.CurrentUser?.Id, other.Id);
        if (summary == null) return null;

        var stack = new StackPanel();
        var title = ProfileCardTitle(Strings.Format("MpProfileVersusTitle", SubjectName(other)));
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        stack.Children.Add(title);

        string line = summary.NeverPlayed ? Strings.Get("MpProfileVersusNever")
            : summary.Played == 0 ? Strings.Get("MpProfileVersusNoneRecent")
            : Strings.Format(summary.Played == 1 ? "MpProfileVersusRecordOne" : "MpProfileVersusRecord",
                summary.Wins, summary.Losses, summary.Played);
        var record = StatsProse(line, "StatsProseSize", "StatsProse");
        record.Margin = new Thickness(0, 6, 0, 0);
        stack.Children.Add(record);

        foreach (var meeting in summary.Recent)
        {
            var when = MatchHistoryView.ParseLocal(meeting.Match.EndedAt) is { } at
                ? at.ToString("d MMM", Strings.Culture) : "";
            var map = string.IsNullOrEmpty(meeting.Match.MapName) ? "" : LocalMatchView.PrettyMap(meeting.Match.MapName);
            var verdict = meeting.ViewerWon switch
            {
                true => Strings.Get("MpProfileVersusYouWon"),
                false => Strings.Get("MpProfileVersusYouLost"),
                _ => Strings.Get("MpProfileVersusNoWinner"),
            };
            var row = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var left = StatsText(string.IsNullOrEmpty(map) ? when : $"{when} · {map}", "StatsProseSize", "StatsSoft", FontWeights.Normal);
            left.TextTrimming = TextTrimming.CharacterEllipsis;
            left.Margin = new Thickness(0, 0, 10, 0);
            var right = StatsText(verdict, "StatsProseSize", meeting.ViewerWon switch
            {
                true => "StatsWin",
                false => "StatsLoss",
                _ => "StatsNote",
            }, FontWeights.SemiBold);
            Grid.SetColumn(right, 1);
            row.Children.Add(left);
            row.Children.Add(right);
            stack.Children.Add(row);
        }
        return ProfileGlass(stack, new Thickness(18, 14, 18, 16));
    }

    /// <summary>"Keeps the rating private" — instead of a number nobody may see.</summary>
    private Border BuildPrivateRatingNotice(double gap)
    {
        var notice = ProfileGlass(StatsProse(Strings.Format("MpProfilePrivateNotice", _profileOther is { } o ? SubjectName(o) : ""), "StatsProseSize"),
            new Thickness(18, 12, 18, 12));
        notice.Margin = new Thickness(0, 0, 0, gap);
        notice.Tag = PrivateNoticeTag;
        return notice;
    }

    internal const string PrivateNoticeTag = "ProfilePrivateNotice";
}
