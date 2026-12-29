using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher;

/// <summary>The matches of the two between their messages (design 168b), with "Rematch" on the last one.
/// Which ones, in what order and with what words is <see cref="TalkMatches"/>'s.</summary>
public partial class SocialWindow
{
    /// <summary>What the matches said when the conversation was last drawn.</summary>
    private string _talkStamp = "";

    /// <summary>The matches a rematch was opened from here, by their id: they say so while that room is
    /// the one this player is in.</summary>
    private readonly HashSet<string> _rematched = new(StringComparer.Ordinal);

    private List<TalkMatch> TalkedMatches(SocialPerson person)
        => TalkMatches.For(_host.History(), _hub.Me, person.UserId, MessagesView.NameOf(person), DateTime.Now);

    private TalkMatch? RematchNow(List<TalkMatch> matches, SocialPerson person)
        => _host.Rematch == null || _hub.IsBlocked(person.UserId) ? null
            : TalkMatches.RematchOf(matches, _hub.PresenceOf(person.UserId), _hub.IsFriend(person.UserId), row => _host.MayOpen && _host.CanRematch(row), DateTime.Now);

    private bool WasAsked(TalkMatch match, SocialPerson person) => _rematched.Contains(match.Row.Id) && _host.Invited(person.UserId);

    private string TalkStamp()
    {
        if (_open is not { } person) return "";
        var matches = TalkedMatches(person);
        return KeyOf(person.UserId, RematchNow(matches, person)?.Row.Id, string.Join(",", matches.Select(m => m.Row.Id + m.Delta + WasAsked(m, person))));
    }

    private FrameworkElement BuildMatchLine(TalkMatch match, SocialPerson person, bool offer, bool asked)
    {
        var colour = Hex(match.Won == false ? "#F0A6A6" : "#7FE0A8");
        var title = SocialParts.Text("", "SetRowTitleSize", "#FFFFFF", strong: true);
        if (match.Lead.Length > 0) title.Inlines.Add(new Run(match.Lead) { Foreground = colour });
        title.Inlines.Add(new Run(match.Rest));
        // The number follows the words and stays whole: it is a long name that gives way.
        var first = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        first.ColumnDefinitions.Add(new ColumnDefinition());
        first.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        first.Children.Add(title);
        if (match.Delta.Length > 0)
        {
            var delta = SocialParts.Text(match.Delta, "DialogBodySize", "#FFFFFF", strong: true);
            delta.Foreground = colour;
            delta.FontFamily = new FontFamily(FigureFont);
            delta.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(delta, 1);
            first.Children.Add(delta);
        }
        var words = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(first);
        words.Children.Add(SocialParts.Text(match.Under, "SetControlSize", "#A8BCD2"));

        var line = new Grid();
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.ColumnDefinitions.Add(new ColumnDefinition());
        line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        line.Children.Add(ModTile(match.Row.ModId, 32, 8));
        Grid.SetColumn(words, 1);
        line.Children.Add(words);
        FrameworkElement? end = asked ? SocialParts.Done("FrInviteSent", 14, "SetRowDescSize") : null;
        if (offer && !asked)
        {
            var again = PlainButton("RoomBtnRematch", 30, 14, "SetRowDescSize", () => _ = WhileBusyAsync(async () =>
            {
                _rematched.Add(match.Row.Id);
                await _host.Rematch!(person, match.Row);
            }));
            AutomationProperties.SetName(again, Strings.Format("FrTalkRematchOf", MessagesView.NameOf(person)));
            AutomationProperties.SetAutomationId(again, "Rematch");
            end = again;
        }
        if (end != null)
        {
            end.Margin = new Thickness(11, 0, 0, 0);
            Grid.SetColumn(end, 2);
            line.Children.Add(end);
        }
        return new Border
        {
            Child = line, Tag = MatchLineTag, MaxWidth = 470, Margin = new Thickness(0, 12, 0, 8), Padding = new Thickness(11, 8, 9, 8), CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1), Background = Hex("#8C0A1321"), BorderBrush = Hex("#17FFFFFF"),
        };
    }

    internal const string MatchLineTag = "TalkMatch";
}
