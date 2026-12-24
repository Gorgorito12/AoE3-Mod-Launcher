using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The Profile's badge selector (docs/design_insignia_equipos, 51c): which of a player's two ranks
/// sits beside their name wherever no room decides it — the chat, the Players list, the account
/// block, the profile header.
///
/// <para><b>The choice lives on the SERVER</b> (<c>users.badge_mode</c>, <c>POST
/// /me/badge-mode</c>), because the people who need to see it are the OTHER players. A value kept
/// in <c>LauncherConfig</c> would change only this launcher's view of its own player.</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>Why the last save failed, shown under the tray until the next choice.</summary>
    private string? _badgeModeError;

    /// <summary>
    /// Bumped by every choice, so an answer that arrives after a later click cannot undo it —
    /// two quick clicks are two requests, and only the newest one's outcome may be applied.
    /// </summary>
    private int _badgeModeSeq;

    /// <summary>
    /// The selector card, or null when the server sent no preference (a backend older than the
    /// field): offering a choice nobody can save is worse than not offering one.
    /// </summary>
    /// <summary>The chooser for the account menu (design 79a), for whoever is signed in.</summary>
    internal UIElement? BuildAccountBadgeCard()
    {
        var standing = _cachedStanding;
        if (_session?.CurrentUser == null || standing?.BadgeMode == null) return null;

        var pref = BadgeModes.Parse(standing.BadgeMode);
        int? soloRank = standing.LadderRank;
        if (soloRank == null && MyLadderRank() is > 0 and var fromTable) soloRank = fromTable;
        var soloAge = RankAges.OfPlayer(soloRank, standing.Rating, standing.GamesPlayed);
        var teamAge = RankAges.OfPlayer(standing.LadderRankTeam, standing.RatingTeam, standing.GamesPlayedTeam);

        var stack = new StackPanel { Margin = new Thickness(6, 2, 6, 2) };
        stack.Children.Add(AccountLadderRow("MpBadgeMode1v1", soloAge, standing.Rating, standing.Rd, standing.GamesPlayed));
        stack.Children.Add(AccountLadderRow("MpBadgeModeTeams", teamAge, standing.RatingTeam, standing.RdTeam, standing.GamesPlayedTeam));

        var label = new TextBlock
        {
            Text = Strings.Get("MpBadgeAccountLabel"),
            Margin = new Thickness(0, 12, 0, 8),
            FontSize = 11,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.FindResource("UiMutedText"),
        };
        stack.Children.Add(label);

        var tray = new Grid();
        for (var i = 0; i < 3; i++)
            tray.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var teamUnlocked = RankBadgeChoice.HasTeamBadge(teamAge);
        var online = !ConnectivityState.IsOffline;
        tray.Children.Add(BuildBadgeSegment(BadgeMode.Highest, "MpBadgeModeBest", pref, enabled: online, 0));
        tray.Children.Add(BuildBadgeSegment(BadgeMode.Solo, "MpBadgeMode1v1", pref, enabled: online, 1));
        tray.Children.Add(BuildBadgeSegment(BadgeMode.Team, "MpBadgeModeTeams", pref, teamUnlocked && online, 2));
        stack.Children.Add(new Border
        {
            Child = tray,
            Padding = new Thickness(3),
            CornerRadius = new CornerRadius(8),
            Background = (Brush)Application.Current.FindResource("MpField"),
        });
        stack.Children.Add(new TextBlock
        {
            Text = Strings.Get(!online ? "MpBadgeAccountOffline"
                : teamUnlocked ? "MpBadgeAccountHint" : "MpBadgeAccountLocked"),
            Margin = new Thickness(0, 8, 0, 4),
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            Foreground = (Brush)Application.Current.FindResource(online ? "UiMutedText" : "WindowNoticeTitle"),
        });
        return stack;
    }

    private static UIElement AccountLadderRow(string modeKey, RankAge? age, double? rating, double? rd, int? games)
    {
        var row = new Grid { Height = 28 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(64) });
        row.ColumnDefinitions.Add(new ColumnDefinition());
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(new TextBlock
        {
            Text = Strings.Get(modeKey),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center,
            Foreground = (Brush)Application.Current.FindResource("UiMutedText"),
        });
        var name = new TextBlock
        {
            Text = age is { } a ? Strings.Get(RankAges.NameKey(a)) : Strings.Get("MpDash"),
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 10, 0),
            Foreground = (Brush)Application.Current.FindResource(age is { } b ? "RankLabel" + b : "MpTextFaint"),
        };
        Grid.SetColumn(name, 1);
        row.Children.Add(name);
        if (RatingDisplay.ShouldShow(rating))
        {
            var elo = new TextBlock
            {
                Text = RatingDisplay.IsUnrated(rd, games)
                    ? Strings.Get("MpEloUnrated")
                    : Strings.Format("MpChipElo", (int)Math.Round(rating!.Value)),
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                FontFamily = (FontFamily)Application.Current.FindResource("MonoFont"),
                Foreground = (Brush)Application.Current.FindResource("UiBodyText"),
            };
            Grid.SetColumn(elo, 2);
            row.Children.Add(elo);
        }
        return row;
    }

    internal UIElement? BuildBadgeModeCard(LobbyUserSummary user)
    {
        var standing = _cachedStanding;
        if (standing?.BadgeMode == null) return null;

        var pref = BadgeModes.Parse(standing.BadgeMode);
        var teamAge = RankAges.OfPlayer(standing.LadderRankTeam, standing.RatingTeam, standing.GamesPlayedTeam);
        var teamUnlocked = RankBadgeChoice.HasTeamBadge(teamAge);

        var stack = new StackPanel { Tag = "BadgeModeCard" };
        // With no cover to choose, the panel's own heading already says it.
        if (ProfileCoverView.CanChoose(standing)) stack.Children.Add(ProfileCardTitle(Strings.Get("MpBadgeBesideName")));
        var body = StatsProse(Strings.Get("MpBadgeBesideBody"));
        body.Margin = new Thickness(0, 4, 0, 0);
        stack.Children.Add(body);

        // Three equal segments: star columns, so they share the panel's width.
        var tray = new Grid();
        for (var i = 0; i < 3; i++)
            tray.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        tray.Children.Add(BuildBadgeSegment(BadgeMode.Highest, "MpBadgeModeBest", pref, enabled: true, 0));
        tray.Children.Add(BuildBadgeSegment(BadgeMode.Solo, "MpBadgeMode1v1", pref, enabled: true, 1));
        tray.Children.Add(BuildBadgeSegment(BadgeMode.Team, "MpBadgeModeTeams", pref, teamUnlocked, 2));
        // The page's own switches are light on dark; the blue one is the account menu's.
        foreach (Button segment in tray.Children) segment.SetResourceReference(StyleProperty, "ProfileSegment");
        var well = new Border { Child = tray, Margin = new Thickness(0, 12, 0, 0), Padding = new Thickness(3), CornerRadius = new CornerRadius(8) };
        well.SetResourceReference(Border.BackgroundProperty, "GlassWell");
        stack.Children.Add(well);

        if (!string.IsNullOrEmpty(_badgeModeError))
        {
            var error = StatsProse(_badgeModeError, "StatsProseSize", "MpDestructiveText");
            error.Margin = new Thickness(0, 8, 0, 0);
            stack.Children.Add(error);
        }
        stack.Children.Add(BuildBadgePreview(user, pref));
        return stack;
    }

    private Button BuildBadgeSegment(BadgeMode mode, string captionKey, BadgeMode current, bool enabled, int column)
    {
        var button = new Button
        {
            Content = Strings.Get(captionKey),
            Style = (Style)FindResource("MpBadgeSegment"),
            Tag = mode == current ? "active" : null,
            IsEnabled = enabled,
            Margin = new Thickness(column == 0 ? 0 : 1.5, 0, column == 2 ? 0 : 1.5, 0),
        };
        if (!enabled)
        {
            // A disabled control shows no tooltip unless asked to, and this one is the only
            // place that says how to unlock the option.
            button.ToolTip = TooltipHelper.Wrap(Strings.Get("MpBadgeModeTeamsLocked"));
            ToolTipService.SetShowOnDisabled(button, true);
        }
        System.Windows.Automation.AutomationProperties.SetAutomationId(button, "BadgeMode_" + mode);
        Grid.SetColumn(button, column);
        button.Click += (_, _) => _ = ChooseBadgeModeAsync(mode);
        return button;
    }

    /// <summary>How the player looks to others with the badge they chose: photo, badge and name, and which
    /// one it is. It is the same <see cref="MyBadge"/> the account block and the Players panel draw, so it
    /// cannot show one thing while they show another.</summary>
    private UIElement BuildBadgePreview(LobbyUserSummary user, BadgeMode pref)
    {
        var grid = new Grid();
        foreach (var width in new[] { GridLength.Auto, GridLength.Auto, GridLength.Auto, new GridLength(1, GridUnitType.Star) })
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = width });

        var avatar = BuildAvatarDisc(user.DisplayName, user.AvatarUrl, 26);
        avatar.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(avatar);

        var shown = MyBadge();
        double gap = 10;
        if (shown is { } badge)
        {
            var built = RankBadge.BuildFor(badge, PlayersBadgeWidth, "preview-" + user.Id);
            built.VerticalAlignment = VerticalAlignment.Center;
            built.Margin = new Thickness(10, 0, 0, 0);
            built.IsHitTestVisible = false;
            gap = RankBadgeArt.GapToText(badge.Age, PlayersBadgeWidth, 10);
            grid.Children.Add(WithColumn(built, 1));
        }

        var name = StatsText(user.DisplayName, "StatsBodySize", "StatsStrong", FontWeights.SemiBold);
        name.MaxWidth = 190;
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.Margin = new Thickness(gap, 0, 12, 0);
        grid.Children.Add(WithColumn(name, 2));

        string words = pref switch
        {
            BadgeMode.Solo => Strings.Format("MpBadgeNoteOne", ModeName(false)),
            BadgeMode.Team => Strings.Format("MpBadgeNoteOne", ModeName(true)),
            _ => shown is { } best ? Strings.Format("MpBadgeNoteBest", RankBadgeTips.ModeAndAge(best)) : "",
        };
        var note = StatsProse(words, "StatsNoteSize", "StatsNote");
        note.TextAlignment = TextAlignment.Right;
        note.VerticalAlignment = VerticalAlignment.Center;
        grid.Children.Add(WithColumn(note, 3));

        var box = new Border { Child = grid, Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(12, 9, 12, 9), CornerRadius = new CornerRadius(8) };
        box.SetResourceReference(Border.BackgroundProperty, "StatsChipFill");
        return box;
    }

    /// <summary>
    /// Applies a choice at once — the chip, the profile, the Players panel and the room repaint
    /// before the server answers — then saves it. A refused save puts the previous choice back and
    /// says why; the last click wins when several are in flight.
    /// </summary>
    private async Task ChooseBadgeModeAsync(BadgeMode mode)
    {
        var wire = BadgeModes.ToWire(mode);
        if (_eloPreviewProfile is { } sample)
        {
            sample.Standing.BadgeMode = wire;
            RenderProfileTab();
            return;
        }
        var standing = _cachedStanding;
        var session = _session;
        if (standing == null || session == null) return;

        if (string.Equals(standing.BadgeMode, wire, StringComparison.Ordinal) && _pendingBadgeMode == null)
            return;

        var previous = _pendingBadgeMode == null ? standing.BadgeMode : _badgeModeConfirmed;
        if (_pendingBadgeMode == null) _badgeModeConfirmed = standing.BadgeMode;
        var seq = ++_badgeModeSeq;
        _badgeModeError = null;
        _pendingBadgeMode = wire;
        standing.BadgeMode = wire;
        StandingChanged();

        try
        {
            var response = await session.Api.SetBadgeModeAsync(wire);
            if (seq != _badgeModeSeq) return;
            _pendingBadgeMode = null;
            var saved = string.IsNullOrWhiteSpace(response?.BadgeMode) ? wire : response!.BadgeMode!;
            _badgeModeConfirmed = saved;
            if (_cachedStanding != null) _cachedStanding.BadgeMode = saved;
            DiagnosticLog.Write($"Badge mode saved: {saved}.");
            if (!string.Equals(saved, wire, StringComparison.Ordinal)) StandingChanged();
        }
        catch (Exception ex)
        {
            if (seq != _badgeModeSeq) return;
            _pendingBadgeMode = null;
            if (_cachedStanding != null) _cachedStanding.BadgeMode = _badgeModeConfirmed ?? previous;
            _badgeModeError = ex is LobbyApiException { Code: "team_badge_locked" }
                ? Strings.Get("MpBadgeModeTeamsLocked")
                : Strings.Get("MpBadgeModeSaveFailed");
            DiagnosticLog.Write($"Badge mode NOT saved ({wire}): {ex.GetType().Name}: {ex.Message}");
            StandingChanged();
        }
    }

    /// <summary>What the server last confirmed, so a failed save goes back to THAT and not to an
    /// earlier click that was itself still in flight.</summary>
    private string? _badgeModeConfirmed;
}
