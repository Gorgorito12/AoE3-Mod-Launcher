using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The profile's Civilizations (design 140): the ones a player uses, and the same matches seen from the
/// rival's. A row leads to its matches in the History.
/// </summary>
public partial class MultiplayerTab
{
    private CivOrder _civsMineOrder, _civsRivalOrder;

    private void RenderProfileCivs(Panel page)
    {
        var shape = ShapeOfProfile();
        if (_historyRows is not { Count: > 0 })
        {
            RenderProfileHistory(page);
            return;
        }
        EnsureProfileFlags();
        bool them = _renderingOtherProfile;
        var mine = BuildCivTable("Mine", Strings.Get(them ? "MpProfileCivsMineThem" : "MpProfileCivsMine"),
            Strings.Format("MpProfileCivsMineNote", CivStatsView.MinDecidedForPercent),
            ProfileCivsView.Mine(_historyRows, _civsMineOrder), _civsMineOrder, o => _civsMineOrder = o, HistoryPickKind.Civ);
        var rivals = BuildCivTable("Rival", Strings.Get(them ? "MpProfileCivsRivalsThem" : "MpProfileCivsRivals"),
            Strings.Get("MpProfileCivsRivalsNote"),
            ProfileCivsView.Against(_historyRows, ProfileViewerId, _civsRivalOrder), _civsRivalOrder, o => _civsRivalOrder = o, HistoryPickKind.RivalCiv);

        double gap = ProfileLayout.Gap(shape);
        if (shape.OneColumn)
        {
            mine.Margin = new Thickness(0, 0, 0, gap);
            page.Children.Add(mine);
            page.Children.Add(rivals);
            return;
        }
        var pair = new Grid();
        foreach (var width in new[] { new GridLength(1, GridUnitType.Star), new GridLength(gap), new GridLength(1, GridUnitType.Star) })
            pair.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        mine.VerticalAlignment = rivals.VerticalAlignment = VerticalAlignment.Top;
        pair.Children.Add(mine);
        pair.Children.Add(WithColumn(rivals, 2));
        page.Children.Add(pair);
    }

    private Border BuildCivTable(string id, string title, string note, IReadOnlyList<CivStatRow> rows, CivOrder order, Action<CivOrder> sort, HistoryPickKind kind)
    {
        var stack = new StackPanel();
        stack.Children.Add(ProfileCardTitle(title));
        var under = StatsProse(note, "StatsNoteSize", "StatsNote");
        under.Margin = new Thickness(0, 3, 0, 10);
        stack.Children.Add(under);
        if (rows.Count == 0)
        {
            var none = StatsProse(Strings.Get("MpProfileCivsNothing"), "StatsBodySize");
            none.Margin = new Thickness(0, 4, 0, 8);
            stack.Children.Add(none);
        }
        else
        {
            var head = ProfileCivGrid();
            head.MinHeight = 30;
            head.Children.Add(StatsText(Strings.Get("MpProfileCivsColCiv"), "StatsNoteSize", "StatsProse", FontWeights.SemiBold));
            foreach (var (by, words, column) in new[]
                     {
                         (CivOrder.Played, Strings.Get("MpProfileCivsColPlayed"), 1),
                         (CivOrder.Record, Strings.Get("MpProfileCivsColRecord"), 3),
                         (CivOrder.Percent, "%", 4),
                     })
            {
                var button = new Button { Content = words, Tag = order == by ? "active" : null, HorizontalAlignment = by == CivOrder.Played ? HorizontalAlignment.Left : HorizontalAlignment.Right };
                button.SetResourceReference(StyleProperty, "ProfileSortHead");
                AutomationProperties.SetAutomationId(button, $"Profile:Civs{id}:{by}");
                button.Click += (_, _) =>
                {
                    sort(by);
                    RenderProfileTab();
                };
                head.Children.Add(WithColumn(button, column));
            }
            // The column of "Card", when a row of this table has one: the heads stay over what they name.
            double card = rows.Any(r => MayOpenCiv(ModOfCiv(r.Civ), r.Civ)) ? Math.Round(56 * Math.Max(1, TextScale.CurrentFactor)) : 0;
            head.Margin = new Thickness(0, 0, card, 0);
            var strip = new Border { Child = head, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(-10, 0, -10, 6) };
            strip.SetResourceReference(Border.BackgroundProperty, "StatsChipFill");
            stack.Children.Add(strip);
            foreach (var row in rows)
            {
                var line = ProfileRow($"Profile:Civs{id}:Row:{row.Civ}", row.Civ, BuildProfileCivRow(row, ProfileCivFlag(ModOfCiv(row.Civ), row.Civ, 27, 18)),
                    42, Strings.Get("MpProfileCivsOpenTip"), () => OpenHistory(new HistoryPick(kind, row.Civ, row.Civ)));
                if (card > 0) AddCivCardLink(line, card, id, row);
                stack.Children.Add(line);
            }
        }
        var table = ProfileGlass(stack, new Thickness(18, 14, 18, 10));
        table.Tag = "ProfileCivs:" + id;
        return table;
    }

    /// <summary>"Card" at the end of a row, beside the button that is the row: that one keeps leading to the
    /// player's matches with this civilization.</summary>
    private void AddCivCardLink(Border row, double width, string table, CivStatRow civ)
    {
        var press = (Button)row.Child;
        row.Child = null;
        var both = new Grid();
        both.ColumnDefinitions.Add(new ColumnDefinition());
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(width) });
        both.Children.Add(press);
        row.Child = both;
        if (ModOfCiv(civ.Civ) is not { } mod || !MayOpenCiv(mod, civ.Civ)) return;
        // The row's wash goes 8 px past its words: the link starts clear of it.
        var link = new Button { Content = Strings.Get("LinkCivCard"), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        link.SetResourceReference(StyleProperty, "LinkWordButton");
        var says = Strings.Format("LinkCivCardOf", CivShown(mod, civ.Civ));
        link.ToolTip = TooltipHelper.Wrap(says);
        AutomationProperties.SetName(link, says);
        AutomationProperties.SetAutomationId(link, $"Profile:Civs{table}:Card:{civ.Civ}");
        link.Click += (_, _) => _ = OpenCivCard(mod, civ.Civ, team: false);
        both.Children.Add(WithColumn(link, 1));
    }

    /// <summary>Civilization, matches, the bar, the record and the percentage. The bar goes first where the
    /// cards are narrow.</summary>
    private static Grid ProfileCivGrid()
    {
        double text = Math.Max(1, TextScale.CurrentFactor);
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Round(78 * text)) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Round(74 * text)) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Round(62 * text)) });
        return grid;
    }

    /// <summary>One civilization; a percentage only when there is enough behind it to state one.</summary>
    internal static Grid BuildProfileCivRow(CivStatRow row, FrameworkElement? flag = null)
    {
        var grid = ProfileCivGrid();
        var who = new Grid { Margin = new Thickness(0, 0, 12, 0) };
        who.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        who.ColumnDefinitions.Add(new ColumnDefinition());
        if (flag != null)
        {
            flag.Margin = new Thickness(0, 0, 10, 0);
            who.Children.Add(flag);
        }
        var name = StatsText(row.Civ, "StatsRowNameSizeCompact", "StatsStrong", FontWeights.SemiBold);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        who.Children.Add(WithColumn(name, 1));
        grid.Children.Add(who);
        grid.Children.Add(WithColumn(StatsMono(row.Played.ToString(CultureInfo.InvariantCulture), "StatsBodySize", "StatsSoft", FontWeights.SemiBold), 1));
        grid.Children.Add(WithColumn(SplitBar(row.Wins, row.Losses, 6), 2));
        var record = BuildRecordCell(row.Wins, row.Losses);
        record.FontWeight = FontWeights.SemiBold;
        grid.Children.Add(WithColumn(record, 3));
        // Below the bar NOTHING is drawn: not a dash where a number would go.
        if (CivStatsView.WinPercent(row) is { } percent)
        {
            var share = StatsMono(percent + " %", "StatsBodySize", ProfilePercentInk(percent), FontWeights.SemiBold);
            share.HorizontalAlignment = HorizontalAlignment.Right;
            grid.Children.Add(WithColumn(share, 4));
        }
        return grid;
    }
}
