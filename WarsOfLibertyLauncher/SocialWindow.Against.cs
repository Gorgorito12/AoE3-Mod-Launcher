using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>"You against them" (design 168c): what the score in the header stands for. The totals are the
/// header's own; the last matches come from the player's history.</summary>
public partial class SocialWindow
{
    private const int AgainstShown = 3;

    private Button? _againstButton;

    internal bool AgainstOpen => AgainstOverlay.Visibility == Visibility.Visible;

    /// <summary>The score between the two and the way to its matches.</summary>
    private Button BuildAgainst(SocialPerson person, PersonFacts facts)
    {
        var stack = new StackPanel { Width = Math.Round(80 * TextScale.CurrentFactor), VerticalAlignment = VerticalAlignment.Center };
        var title = new StackPanel { Orientation = Orientation.Horizontal };
        title.Children.Add(SocialParts.Text(Strings.Get("FrAgainst"), "SetDescSize", "#A8BCD2"));
        var arrow = SocialParts.Icon(SocialParts.ChevronIcon, 11, "#A8BCD2", 2);
        arrow.Margin = new Thickness(5, 0, 0, 0);
        if (AgainstOpen)
        {
            arrow.RenderTransformOrigin = new Point(.5, .5);
            arrow.RenderTransform = new RotateTransform(180);
        }
        title.Children.Add(arrow);
        stack.Children.Add(title);
        var score = SocialParts.Text("", "MpActivityHeadlineSize", "#FFFFFF");
        score.Margin = new Thickness(0, 6, 0, 7);
        AddRecord(score, facts);
        stack.Children.Add(score);
        var bar = new Grid { Height = 5 };
        void Part(int games, string colour)
        {
            if (games == 0) return;
            if (bar.Children.Count > 0) bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(games, GridUnitType.Star) });
            var part = new Border { CornerRadius = new CornerRadius(2.5), Background = Hex(colour) };
            Grid.SetColumn(part, bar.ColumnDefinitions.Count - 1);
            bar.Children.Add(part);
        }
        Part(facts.Wins, "#4FD68A");
        Part(facts.Losses, "#D85A5A");
        stack.Children.Add(bar);

        var button = new Button { Style = (Style)FindResource("FriendsHeadButton"), Tag = new CornerRadius(9), Padding = new Thickness(8, 6, 8, 6), Content = stack };
        if (AgainstOpen) button.Background = Hex("#335AA2F5");
        var words = Strings.Format("MpProfileVersusTitle", MessagesView.NameOf(person));
        button.ToolTip = TooltipHelper.Wrap(words);
        AutomationProperties.SetName(button, FriendsView.Dotted(words, $"{facts.Wins}\u2013{facts.Losses}"));
        AutomationProperties.SetAutomationId(button, "Against");
        button.Click += (_, _) =>
        {
            if (AgainstOpen) CloseAgainst();
            else OpenAgainst();
        };
        _againstButton = button;
        return button;
    }

    private void OpenAgainst()
    {
        if (_open is not { } person) return;
        ChromePopups.CloseOpen();
        FillAgainst(person);
        AgainstOverlay.Width = TextScale.Widened(344);
        AgainstOverlay.Margin = new Thickness(0, Math.Max(0, HeadCard.ActualHeight - 2), 64, 12);
        AgainstShadow.Effect = RankBadge.ReducedEffects ? null : new DropShadowEffect { BlurRadius = 44, ShadowDepth = 16, Direction = 270, Opacity = .8 };
        AgainstOverlay.Visibility = Visibility.Visible;
        RenderHead(person);
        AgainstCard.Focus();
    }

    private void CloseAgainst()
    {
        if (!AgainstOpen) return;
        var had = AgainstOverlay.IsKeyboardFocusWithin;
        AgainstOverlay.Visibility = Visibility.Collapsed;
        AgainstRows.Children.Clear();
        if (_open is { } person) RenderHead(person);
        if (had) _againstButton?.Focus();
    }

    /// <summary>A press anywhere else closes it, and still does what it was going to.</summary>
    protected override void OnPreviewMouseDown(MouseButtonEventArgs e)
    {
        if (AgainstOpen && !AgainstCard.IsMouseOver && _againstButton?.IsMouseOver != true) CloseAgainst();
        base.OnPreviewMouseDown(e);
    }

    private void FillAgainst(SocialPerson person)
    {
        var name = MessagesView.NameOf(person);
        var facts = _host.FactsOf(person.UserId);
        // Decided and against each other, as the totals are.
        var last = (VersusView.For(_host.History(), _hub.Me, person.UserId, int.MaxValue)?.Recent ?? Array.Empty<VersusView.Meeting>())
            .Where(m => m.ViewerWon != null).Take(AgainstShown).ToList();
        Redraw(AgainstRows, new[] { new Piece(KeyOf("against", name, facts, string.Join(",", last.Select(m => m.Match.Id))), Build) });

        FrameworkElement Build()
        {
            var stack = new StackPanel();
            var title = SocialParts.Serif(Strings.Format("MpProfileVersusTitle", name), "SetSectionTitleSize");
            stack.Children.Add(title);
            var record = SocialParts.Text(Strings.Format(facts.Games == 1 ? "MpProfileVersusRecordOne" : "MpProfileVersusRecord", facts.Wins, facts.Losses, facts.Games), "SetRowDescSize", "#A8BCD2");
            record.TextWrapping = TextWrapping.Wrap;
            record.Margin = new Thickness(0, 2, 0, 9);
            stack.Children.Add(record);
            foreach (var m in last)
            {
                var when = MatchHistoryView.ParseLocal(m.Match.EndedAt) is { } at ? at.ToString("d MMM", Strings.Culture).TrimEnd('.') : "";
                var row = new Grid { MinHeight = 30 };
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(SocialParts.Text(FriendsView.Dotted(when, LocalMatchView.PrettyMap(m.Match.MapName)), "SetRowDescSize", "#C3D2E5"));
                var verdict = SocialParts.Text(Strings.Get(m.ViewerWon == true ? "MpProfileVersusYouWon" : "MpProfileVersusYouLost"), "SetRowDescSize", m.ViewerWon == true ? "#7FE0A8" : "#F0A6A6", strong: true);
                verdict.Margin = new Thickness(10, 0, 0, 0);
                Grid.SetColumn(verdict, 1);
                row.Children.Add(verdict);
                stack.Children.Add(new Border { Child = row, BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = Hex("#12FFFFFF") });
            }
            if (_host.OpenProfile is { } profile)
            {
                var see = new TextBlock { Text = Strings.Get("FrSeeProfile"), FontWeight = FontWeights.SemiBold, Foreground = Hex("#8CBCF5"), VerticalAlignment = VerticalAlignment.Center };
                see.SetResourceReference(TextBlock.FontSizeProperty, "SetRowDescSize");
                var button = new Button { Style = (Style)FindResource("FriendsHeadButton"), Tag = new CornerRadius(7), Content = see, MinHeight = 30, Padding = new Thickness(7, 0, 7, 0), Margin = new Thickness(-8, last.Count > 0 ? 7 : 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
                AutomationProperties.SetName(button, Strings.Get("FrSeeProfile"));
                AutomationProperties.SetAutomationId(button, "AgainstProfile");
                button.Click += (_, _) =>
                {
                    CloseAgainst();
                    profile(person);
                };
                stack.Children.Add(button);
            }
            return stack;
        }
    }
}
