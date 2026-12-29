using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>
/// A friend's match under way, unfolded in "Right now" and in their conversation (design 168f). It is
/// asked for as it unfolds and every 30 s after, and only while it can be seen; the minutes are counted
/// here. What it says is <see cref="FriendMatch"/>'s.
/// </summary>
public partial class SocialWindow
{
    private readonly Grid _match = new();

    /// <summary>What the server answered of each room, and when it was asked.</summary>
    private readonly Dictionary<string, (LobbyLiveResponse? Live, DateTime AskedUtc)> _live = new(StringComparer.Ordinal);
    private readonly HashSet<string> _asking = new(StringComparer.Ordinal);

    /// <summary>The rooms whose match is unfolded in what is on screen.</summary>
    private readonly HashSet<string> _matchesInSight = new(StringComparer.Ordinal);

    /// <summary>What the player folded or unfolded, by room and friend: it holds until the window closes.</summary>
    private readonly Dictionary<string, bool> _foldChoice = new(StringComparer.Ordinal);

    private static string FoldKey(SocialPerson friend, string room) => room + "|" + friend.UserId;

    /// <summary>
    /// Whether a match has an arrow, and what is unfolded of it now. Unfolded from the start when there is
    /// one friend playing and room for it. With nothing to say of it there is no arrow; until the server
    /// has answered there is one, so the button does not come and go.
    /// </summary>
    private (bool Arrow, FriendMatch? Open) FoldOf(SocialPerson friend, string room, int playing)
    {
        if (_host.Live == null) return (false, null);
        var open = _foldChoice.TryGetValue(FoldKey(friend, room), out var chosen) ? chosen : Wide && playing == 1;
        if (open) _matchesInSight.Add(room);
        if (!_live.TryGetValue(room, out var known)) return (true, null);
        var match = FriendMatch.Of(known.Live, friend.UserId, DateTime.UtcNow);
        return (match != null, open ? match : null);
    }

    private Button FoldButton(SocialPerson friend, string room, bool open, double gap)
    {
        var arrow = SocialParts.Icon(SocialParts.ChevronIcon, 16, "#A8BCD2", 1.9);
        arrow.HorizontalAlignment = HorizontalAlignment.Center;
        if (open)
        {
            arrow.RenderTransformOrigin = new Point(.5, .5);
            arrow.RenderTransform = new RotateTransform(180);
        }
        var button = new Button { Style = (Style)FindResource("FriendsHeadButton"), Tag = new CornerRadius(7), Width = 30, Height = 30, Padding = new Thickness(0), Margin = new Thickness(gap, 0, 0, 0), Content = arrow };
        var words = Strings.Get(open ? "FrHideMatch" : "LinkMatch");
        button.ToolTip = TooltipHelper.Wrap(words);
        AutomationProperties.SetName(button, FriendsView.Dotted(words, MessagesView.NameOf(friend)));
        AutomationProperties.SetAutomationId(button, "Fold:" + friend.UserId);
        button.Click += (_, _) =>
        {
            _foldChoice[FoldKey(friend, room)] = !open;
            RefreshPresence();
        };
        return button;
    }

    /// <summary>Asks for the matches unfolded on screen that were asked for long enough ago.</summary>
    private void AskMatches()
    {
        if (_host.Live is not { } read || !IsVisible || WindowState == WindowState.Minimized) return;
        foreach (var room in _matchesInSight.ToList())
        {
            if (_live.TryGetValue(room, out var known) && DateTime.UtcNow - known.AskedUtc < FriendMatch.AskEvery) continue;
            if (_asking.Add(room)) _ = AskMatchAsync(read, room);
        }
    }

    private async Task AskMatchAsync(Func<string, Task<LobbyLiveResponse>> read, string room)
    {
        LobbyLiveResponse? live = null;
        try { live = await read(room); }
        catch (Exception ex) when (ex is LobbyApiException or HttpRequestException or TaskCanceledException)
        {
            DiagnosticLog.Write($"Friends: the match of {room} could not be read: {ex.Message}");
        }
        _asking.Remove(room);
        // One that failed keeps what was known, and is asked again in its turn.
        _live[room] = (live ?? _live.GetValueOrDefault(room).Live, DateTime.UtcNow);
        if (IsVisible) RefreshPresence();
    }

    // ------------------------------------------------------------------- drawing

    /// <summary>Everything the match shows, so it is drawn again when any of it changes.</summary>
    private string MatchKey(FriendMatch m)
    {
        string Side(IReadOnlyList<MatchPlayer> side) => string.Join(",", side.Select(p => KeyOf(p.Who.Id, p.Name, p.Rating, p.Left, p.Who.AvatarUrl, _host.MatchBadge(p.Who.Id, m.Format))));
        return KeyOf(Side(m.Near), Side(m.Far), m.Minutes, m.Usual, m.LeftSays, m.NearOdds, m.NoOdds, m.Between);
    }

    private FrameworkElement BuildMatch(FriendMatch m)
    {
        var stack = new StackPanel();
        void Row(FrameworkElement row)
        {
            row.Margin = new Thickness(0, stack.Children.Count == 0 ? 0 : 14, 0, 0);
            stack.Children.Add(row);
        }

        var clock = BuildClock(m);
        if (m.Near.Count > 0 || clock != null)
        {
            var sides = new Grid();
            sides.ColumnDefinitions.Add(new ColumnDefinition());
            sides.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sides.ColumnDefinitions.Add(new ColumnDefinition());
            sides.Children.Add(BuildSide(m, m.Near, right: false));
            if (clock != null)
            {
                Grid.SetColumn(clock, 1);
                sides.Children.Add(clock);
            }
            var far = BuildSide(m, m.Far, right: true);
            Grid.SetColumn(far, 2);
            sides.Children.Add(far);
            Row(sides);
        }

        if (m.LeftSays.Length > 0)
        {
            var words = SocialParts.Text(m.LeftSays, "SetRowDescSize", "#F5BD76");
            words.TextWrapping = TextWrapping.Wrap;
            words.TextAlignment = TextAlignment.Center;
            words.Margin = new Thickness(7, 0, 0, 0);
            var line = new Grid { HorizontalAlignment = HorizontalAlignment.Center };
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition());
            line.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = Hex("#F5BD76"), VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(words, 1);
            line.Children.Add(words);
            Row(line);
        }

        if (m.NearOdds is { } near)
        {
            var odds = BuildOdds(near);
            odds.Margin = new Thickness(0, m.LeftSays.Length > 0 ? 8 : 14, 0, 0);
            stack.Children.Add(odds);
        }
        else if (m.NoOdds.Length > 0)
        {
            var none = SocialParts.Text(m.NoOdds, "SetRowDescSize", "#C3D2E5");
            none.TextWrapping = TextWrapping.Wrap;
            none.TextAlignment = TextAlignment.Center;
            Row(none);
        }
        if (m.NearOdds != null || (m.NoOdds.Length == 0 && m.Between != null))
        {
            var under = new Grid { Margin = new Thickness(0, 6, 0, 0) };
            under.ColumnDefinitions.Add(new ColumnDefinition());
            under.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (m.NearOdds != null)
            {
                // Never without "before it started": alone, the number reads as how the match is going.
                var when = SocialParts.Text(Strings.Get("FrOddsWhen"), "SetControlSize", "#A8BCD2");
                when.TextWrapping = TextWrapping.Wrap;
                under.Children.Add(when);
            }
            if (m.Between is { } b)
            {
                var between = SocialParts.Text("", "SetControlSize", "#A8BCD2");
                between.Margin = new Thickness(12, 0, 0, 0);
                between.Inlines.Add(new Run(Strings.Get("FrBetween") + " "));
                between.Inlines.Add(new Run($"{b.Near}\u2013{b.Far}") { FontFamily = new FontFamily(FigureFont), FontWeight = FontWeights.SemiBold, Foreground = Hex("#F0F5FB") });
                Grid.SetColumn(between, 1);
                under.Children.Add(between);
            }
            stack.Children.Add(under);
        }
        return stack;
    }

    private StackPanel BuildSide(FriendMatch m, IReadOnlyList<MatchPlayer> side, bool right)
    {
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = right ? HorizontalAlignment.Right : HorizontalAlignment.Left };
        foreach (var p in side)
        {
            var person = PersonOf(p);
            var badge = _host.MatchBadge(p.Who.Id, m.Format);
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = SocialParts.Text(p.Name, "SetRowTitleSize", "#FFFFFF", strong: true);
            var rating = SocialParts.Text(p.Rating, "SetControlSize", "#A8BCD2");
            if (p.Left) (name.Foreground, rating.Foreground) = (Hex("#73FFFFFF"), Hex("#73A8BCD2"));
            if (right) name.HorizontalAlignment = rating.HorizontalAlignment = HorizontalAlignment.Right;
            words.Children.Add(name);
            if (p.Rating.Length > 0) words.Children.Add(rating);
            var width = RankBadgeArt.WidthOn(36);
            var face = RankedFace.Build(MultiplayerTab.BuildAvatarDisc(p.Name, p.Who.AvatarUrl, 36), 36,
                badge is { } shown ? RankBadge.BuildFor(shown, width, p.Who.Id, TipOf(badge), animated: false, halo: true) : null, width, mirrored: right);
            var gap = RankedFace.GapAfter(badge, width, 10);
            words.Margin = right ? new Thickness(0, 0, gap, 0) : new Thickness(gap, 0, 0, 0);
            var line = new Grid();
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = right ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = right ? GridLength.Auto : new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(right ? face : words, 1);
            line.Children.Add(face);
            line.Children.Add(words);
            FrameworkElement row = line;
            if (_host.OpenProfile is { } profile && p.Who.Id != _hub.Me)
            {
                var button = new Button { Style = (Style)FindResource("FriendsHeadButton"), Tag = new CornerRadius(8), Content = line, Padding = new Thickness(5, 3, 5, 3), HorizontalContentAlignment = HorizontalAlignment.Stretch };
                button.ToolTip = TooltipHelper.Wrap(Strings.Format("MpProfileOpenTip", p.Name));
                AutomationProperties.SetName(button, FriendsView.Dotted(p.Name, p.Rating));
                AutomationProperties.SetAutomationId(button, "MatchPlayer:" + p.Who.Id);
                button.Click += (_, _) => profile(person);
                row = button;
            }
            // The button's own room comes out of the gaps, so the photos stay in line with the rest.
            row.Margin = new Thickness(row is Button ? -6 : 0, (column.Children.Count == 0 ? 0 : 9) - (row is Button ? 4 : 0), row is Button ? -6 : 0, row is Button ? -4 : 0);
            column.Children.Add(row);
        }
        return column;
    }

    private SocialPerson PersonOf(MatchPlayer p) => _hub.Friends.FirstOrDefault(f => f.UserId == p.Who.Id)
        ?? new SocialPerson { UserId = p.Who.Id, Login = p.Who.DiscordUsername, DisplayName = p.Name, AvatarUrl = p.Who.AvatarUrl };

    /// <summary>How long it has been, beside how long they usually are.</summary>
    private FrameworkElement? BuildClock(FriendMatch m)
    {
        if (m.Minutes is not { } minutes) return null;
        var clock = new StackPanel { Width = Math.Round(132 * TextScale.CurrentFactor), VerticalAlignment = VerticalAlignment.Center };
        var figure = SocialParts.Text(Strings.Format("MpWatchMinutes", minutes), "RoomClockSize", "#FFFFFF");
        figure.FontFamily = new FontFamily(FigureFont);
        figure.FontWeight = FontWeights.Bold;
        figure.HorizontalAlignment = HorizontalAlignment.Center;
        clock.Children.Add(figure);
        if (m.Usual is not { } usual) return clock;
        AutomationProperties.SetName(clock, Strings.Format("FrMatchClock", minutes, usual));
        var bar = new Grid { Width = 112, Height = 4, Margin = new Thickness(0, 6, 0, 6), HorizontalAlignment = HorizontalAlignment.Center };
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Hex("#2E82AFFF") });
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(2), Background = Hex(m.Overtime ? "#F5BD76" : "#8CBCF5"), HorizontalAlignment = HorizontalAlignment.Left, Width = Math.Max(4, 112 * m.Share) });
        clock.Children.Add(bar);
        var says = SocialParts.Text(Strings.Format(m.Overtime ? "FrLonger" : "FrUsually", usual), "SetControlSize", m.Overtime ? "#F5BD76" : "#A8BCD2");
        says.TextWrapping = TextWrapping.Wrap;
        says.TextAlignment = TextAlignment.Center;
        clock.Children.Add(says);
        return clock;
    }

    private static Grid BuildOdds(int near)
    {
        TextBlock Figure(int share, string colour)
        {
            var t = SocialParts.Text(Strings.Format("MpPercentValue", share), "RmListTitleSize", colour);
            t.FontFamily = new FontFamily(FigureFont);
            t.FontWeight = FontWeights.Bold;
            return t;
        }
        var bar = new Grid { Height = 8, Margin = new Thickness(10, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(near, 1, 99), GridUnitType.Star) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
        bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Clamp(100 - near, 1, 99), GridUnitType.Star) });
        bar.Children.Add(new Border { CornerRadius = new CornerRadius(4, 1, 1, 4), Background = Hex("#2F7FE0") });
        var rest = new Border { CornerRadius = new CornerRadius(1, 4, 4, 1), Background = Hex("#4A5E7C") };
        Grid.SetColumn(rest, 2);
        bar.Children.Add(rest);
        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(Figure(near, "#8CBCF5"));
        Grid.SetColumn(bar, 1);
        line.Children.Add(bar);
        var far = Figure(100 - near, "#C3D2E5");
        Grid.SetColumn(far, 2);
        line.Children.Add(far);
        return line;
    }
}
