using System;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The two ladders of a standing as the profile reads them: each its own rating and its own placement,
/// which are the SERVER's. A field it did not send leaves its part of the page out.
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The ladders the page reads, or — from a backend older than them — the 1v1 ladder
    /// put together from the top-level fields, with nothing the old payload did not carry.</summary>
    private static (LadderStandings Ladders, bool Legacy) ProfileLadders(EloSnapshot standing)
    {
        if (standing.Ladders != null) return (standing.Ladders, false);
        return (new LadderStandings
        {
            Default = new LadderStanding
            {
                Rating = standing.Rating,
                Rd = standing.Rd,
                GamesPlayed = standing.GamesPlayed,
                LadderRank = standing.LadderRank,
                LadderSize = standing.LadderSize,
                Wins = standing.Wins,
                Losses = standing.Losses,
            },
        }, true);
    }

    /// <summary>How many rated matches a ladder's placement takes, from the ladder itself, then the
    /// payload's own table, then the rule (10 in 1v1, 5 in teams).</summary>
    private int PlacementRequiredFor(LadderStanding? ladder, bool team)
    {
        if (ladder is { PlacementRequired: > 0 }) return ladder.PlacementRequired;
        var table = _cachedStanding?.PlacementRequired;
        var fromTable = team ? table?.Team : table?.Default;
        return fromTable is > 0 ? fromTable.Value : team ? 5 : 10;
    }

    private static string ModeName(bool team)
        => Strings.Get(team ? "MpRankingModeTeam" : "MpModeOneVsOne");

    /// <summary>The amber notice of an inactive ladder (55f): the sentence, and the date of the last rated match when it sent it.</summary>
    private static FrameworkElement BuildInactiveNotice(LadderStanding ladder, string sentence)
    {
        var text = new StackPanel();
        text.Children.Add(new TextBlock
        {
            Text = sentence,
            FontSize = (double)Application.Current.FindResource("MpBodySize"),
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)Application.Current.FindResource("MpCautionTextAlt"),
            TextWrapping = TextWrapping.Wrap,
        });
        if (ShortDate.Parse(ladder.LastRatedAt) is { } last)
        {
            text.Children.Add(new TextBlock
            {
                Text = Strings.Format("MpInactiveLast", ShortDate.Format(last)),
                Margin = new Thickness(0, 3, 0, 0),
                FontSize = (double)Application.Current.FindResource("MpLabelSize"),
                Foreground = (Brush)Application.Current.FindResource("MpCautionText"),
                TextWrapping = TextWrapping.Wrap,
            });
        }

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.Children.Add(new TextBlock
        {
            Text = "i",
            Margin = new Thickness(0, 0, 10, 0),
            FontSize = 13,
            FontWeight = FontWeights.Bold,
            Foreground = (Brush)Application.Current.FindResource("MpCaution"),
        });
        Grid.SetColumn(text, 1);
        grid.Children.Add(text);

        return new Border
        {
            Child = grid,
            Tag = "InactiveNotice",
            Margin = new Thickness(0, 10, 0, 0),
            Padding = new Thickness(12, 10, 12, 10),
            CornerRadius = (CornerRadius)Application.Current.FindResource("RadiusRow"),
            Background = (Brush)Application.Current.FindResource("MpCautionBg"),
            BorderBrush = (Brush)Application.Current.FindResource("MpInactiveNoticeRim"),
            BorderThickness = new Thickness(1),
        };
    }

    /// <summary>
    /// Fills a TextBlock from a string-table template, each <c>{n}</c> becoming the Run the caller
    /// builds for it — so one figure inside a translated sentence can be monospaced without the
    /// sentence being cut into halves that cannot be translated.
    /// </summary>
    private static void AddTemplateRuns(TextBlock target, string template, Func<int, Run> placeholder)
    {
        var at = 0;
        foreach (Match m in Regex.Matches(template, @"\{(\d+)\}"))
        {
            if (m.Index > at) target.Inlines.Add(new Run(template[at..m.Index]));
            target.Inlines.Add(placeholder(int.Parse(m.Groups[1].Value)));
            at = m.Index + m.Length;
        }
        if (at < template.Length) target.Inlines.Add(new Run(template[at..]));
    }
}
