using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// Ranking › Highlights, any month (design 160, <c>docs/design/design_destacados_160</c>): an arrow
/// each way, the month's name that opens a calendar of the year, and the way back to this month.
///
/// <para><b>A month is asked for once.</b> A month that is over does not change, so what came is
/// kept for the session; only this month and the last one are asked for again, by the page's own
/// request. While one is on its way the cards that were there stay, dimmed.</para>
///
/// <para><b>A server without <c>months</c> keeps the two buttons it had</b>: it can only be asked
/// for this month and the last one, and arrows that lead nowhere would look like a fault.</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>In <see cref="_rankingMonthShown"/>: the month before this one, whichever the server
    /// says that is. The bell's notice opens it before any answer has arrived.</summary>
    private const string LastMonth = "last";

    /// <summary>The month on screen, <c>yyyy-MM</c>; null is this month.</summary>
    private string? _rankingMonthShown;

    private readonly Dictionary<string, MonthHighlights> _rankingMonthsKept = new(StringComparer.Ordinal);
    private readonly HashSet<string> _rankingMonthsAsked = new(StringComparer.Ordinal);

    /// <summary>The month whose request failed last. Choosing a month again asks again.</summary>
    private string? _rankingMonthFailed;

    /// <summary>What the cards show, for the moment in which the next month is still coming.</summary>
    private MonthHighlights? _rankingMonthDrawn;

    /// <summary>The preview (160a to 160e): how many months the sample goes back, and a month that
    /// never finishes loading.</summary>
    private int _previewMonthsBack = 6;
    private bool _previewMonthLoading;

    internal const string MonthLoadingTag = "MonthLoading";

    private static string ShownMonth(MonthlyHighlights? data, HighlightMonths? months, string? wanted)
    {
        var current = data?.Current?.Month ?? "";
        if (wanted == null) return current;
        if (wanted == LastMonth) return data?.Previous?.Month ?? current;
        return months?.CanOpen(wanted) == true ? wanted : current;
    }

    private string ShownMonth(MonthlyHighlights? data, HighlightMonths? months) => ShownMonth(data, months, _rankingMonthShown);

    /// <summary>The month's lists when they are here: one of the two of every answer, or one kept.</summary>
    private MonthHighlights? HighlightsOfMonth(MonthlyHighlights? data, string month)
    {
        if (data?.Current?.Month == month) return data.Current;
        if (data?.Previous?.Month == month) return data.Previous;
        if (_eloPreview || _demoStats)
            return data == null || _previewMonthLoading ? null : EloDemoData.HighlightsOf(month);
        return _rankingMonthsKept.GetValueOrDefault(month);
    }

    /// <summary>Design 160's blocks: <c>a</c> an older server, <c>b</c> this month, <c>c</c> a past
    /// one, <c>d</c> more than a year, <c>e</c> a month still loading.</summary>
    private void PreviewHighlightMonths(char block)
    {
        _previewMonthsBack = block switch { 'a' => 0, 'd' => 15, _ => 6 };
        _previewMonthLoading = false;
        _rankingMonthShown = null;
        _rankingMonthDrawn = null;
        var months = HighlightMonths.From(RankingHighlightsData());
        if (block == 'c' || block == 'd') _rankingMonthShown = months?.First;
        if (block != 'e' || months == null) return;
        _rankingMonthDrawn = RankingHighlightsData()!.Current;
        _previewMonthLoading = true;
        _rankingMonthShown = months.First;
    }

    private void RenderMonthSelector(MonthlyHighlights? data, HighlightMonths? months, string shown)
    {
        RankingMonthNav.Visibility = months != null ? Visibility.Visible : Visibility.Collapsed;
        RankingMonthPair.Visibility = months == null ? Visibility.Visible : Visibility.Collapsed;
        if (months == null)
        {
            var (current, previous) = (data?.Current, data?.Previous);
            var showingPrevious = previous != null && shown == previous.Month;
            RankingMonthCurrent.Content = MonthLabel(current?.Month);
            RankingMonthPrevious.Content = MonthLabel(previous?.Month);
            RankingMonthCurrent.Tag = showingPrevious ? null : "active";
            RankingMonthPrevious.Tag = showingPrevious ? "active" : null;
            RankingMonthCapsule.Visibility = current != null && previous != null ? Visibility.Visible : Visibility.Collapsed;
            return;
        }

        RankingMonthCapsule.Visibility = Visibility.Visible;
        RankingMonthNameText.Text = Strings.Format("MpHlMonthTitle", MonthLabel(shown), shown[..4]);
        AutomationProperties.SetName(RankingMonthName, RankingMonthNameText.Text);
        AutomationProperties.SetHelpText(RankingMonthName, Strings.Get("MpHlMonthPick"));
        DressMonthArrow(RankingMonthBefore, months.Before(shown), "MpHlMonthPrev", "MpHlMonthFirst");
        DressMonthArrow(RankingMonthAfter, months.After(shown), "MpHlMonthNext", "MpHlMonthLast");
    }

    private static void DressMonthArrow(Button arrow, string? month, string nameKey, string endKey)
    {
        arrow.IsEnabled = month != null;
        arrow.ToolTip = TooltipHelper.Wrap(month != null ? MonthOfYear(month) : Strings.Get(endKey));
        AutomationProperties.SetName(arrow, Strings.Get(nameKey));
    }

    /// <summary>"Diciembre": a label, so it starts with a capital in Spanish too.</summary>
    private static string MonthLabel(string? month)
        => month == null ? "" : Capital(HighlightsView.MonthName(month, Strings.Culture) ?? month);

    private static string Capital(string words)
        => words.Length > 0 ? char.ToUpper(words[0], Strings.Culture) + words[1..] : words;

    /// <summary>"diciembre de 2026", as it goes inside a sentence.</summary>
    private static string MonthOfYearInSentence(string month)
        => Strings.Format("MpHlMonthOfYear", HighlightsView.MonthName(month, Strings.Culture) ?? month, month[..4]);

    private static string MonthOfYear(string month) => Capital(MonthOfYearInSentence(month));

    /// <summary>What the page is drawn from now, for the arrows and the calendar.</summary>
    private MonthlyHighlights? RankingHighlightsData()
        => _eloPreview || _demoStats ? EloDemoData.Highlights(monthsBack: _previewMonthsBack) : _rankingLeaders;

    /// <summary>Puts a month on screen, asking for it when it is not here.</summary>
    internal void ShowHighlightsMonth(string? month)
    {
        var data = RankingHighlightsData();
        _rankingMonthShown = month == data?.Current?.Month ? null : month;
        _rankingMonthFailed = null;
        var shown = ShownMonth(data, HighlightMonths.From(data));
        if (data != null && HighlightsOfMonth(data, shown) == null) _ = FetchHighlightsMonthAsync(shown);
        RenderRanking();
    }

    private async Task FetchHighlightsMonthAsync(string month)
    {
        if (_eloPreview || _demoStats || _session?.Api is not { } api || !_rankingMonthsAsked.Add(month)) return;
        try
        {
            var answer = await api.GetHighlightsMonthAsync(month);
            if (answer.Month?.Month == month) _rankingMonthsKept[month] = answer.Month;
            else _rankingMonthFailed = month;
        }
        catch (Exception ex)
        {
            _rankingMonthFailed = month;
            DiagnosticLog.Write($"Ranking highlights of {month}: {ex.Message}");
        }
        finally
        {
            _rankingMonthsAsked.Remove(month);
        }
        // Another month may be on screen by now: its own answer draws it.
        if (_rankingMonthShown == month && _rankingMode == RankingMode.Highlights && _activeSubtab == Subtab.Ranking)
            RenderRanking();
    }

    private static FrameworkElement BuildMonthLoading(string month)
    {
        var words = HlText(Strings.Format("MpHlMonthLoading", MonthOfYearInSentence(month)), "HlNameSize", "#DCE7F5", weight: FontWeights.SemiBold);
        AutomationProperties.SetLiveSetting(words, AutomationLiveSetting.Polite);
        var pill = Shaded(new Border
        {
            Tag = MonthLoadingTag,
            Child = words,
            Padding = new Thickness(18, 10, 18, 10),
            CornerRadius = new CornerRadius(19),
            Background = Solid("#0C1626"),
            BorderBrush = Solid("#24FFFFFF"),
            BorderThickness = new Thickness(1),
        }, new DropShadowEffect { BlurRadius = 24, ShadowDepth = 8, Direction = 270, Opacity = .5 });
        pill.Margin = new Thickness(0, 12, 0, 0);
        pill.HorizontalAlignment = HorizontalAlignment.Center;
        pill.VerticalAlignment = VerticalAlignment.Top;
        return pill;
    }

    /// <summary>A card over its shadow. On the card itself the effect would take ClearType from its
    /// words.</summary>
    private static Grid Shaded(Border card, DropShadowEffect shadow)
    {
        var both = new Grid();
        both.Children.Add(new Border { Background = card.Background, CornerRadius = card.CornerRadius, Effect = shadow, IsHitTestVisible = false });
        both.Children.Add(card);
        return both;
    }

    private void RankingMonthCurrent_Click(object sender, RoutedEventArgs e) => ShowHighlightsMonth(null);

    private void RankingMonthPrevious_Click(object sender, RoutedEventArgs e) => ShowHighlightsMonth(LastMonth);

    private void RankingMonthBefore_Click(object sender, RoutedEventArgs e) => StepMonth(RankingMonthBefore, (m, shown) => m.Before(shown));

    private void RankingMonthAfter_Click(object sender, RoutedEventArgs e) => StepMonth(RankingMonthAfter, (m, shown) => m.After(shown));

    private void StepMonth(Button arrow, Func<HighlightMonths, string, string?> next)
    {
        var data = RankingHighlightsData();
        if (HighlightMonths.From(data) is not { } months || next(months, ShownMonth(data, months)) is not { } month) return;
        var focused = arrow.IsKeyboardFocused;
        ShowHighlightsMonth(month);
        // At the end of the line the arrow goes off, and the keyboard would be left nowhere.
        if (focused && !arrow.IsEnabled) RankingMonthName.Focus();
    }

    // --- The calendar --------------------------------------------------------------------------

    private void RankingMonthName_Click(object sender, RoutedEventArgs e)
    {
        if (ChromePopups.ConsumeToggleOff(RankingMonthName)) return;
        var data = RankingHighlightsData();
        if (HighlightMonths.From(data) is not { } months) return;
        var shown = ShownMonth(data, months);

        var width = TextScale.Widened(332);
        var popup = new Popup
        {
            PlacementTarget = RankingMonthCapsule,
            Placement = PlacementMode.Bottom,
            HorizontalOffset = RankingMonthCapsule.ActualWidth - width,
            VerticalOffset = 8,
            StaysOpen = false,
            AllowsTransparency = true,
        };
        var card = new Border
        {
            Width = width,
            Padding = new Thickness(12),
            CornerRadius = new CornerRadius(12),
            Background = Solid("#0C1626"),
            BorderBrush = Solid("#1FFFFFFF"),
            BorderThickness = new Thickness(1),
            Focusable = true,
            FocusVisualStyle = null,
        };
        AutomationProperties.SetName(card, Strings.Get("MpHlMonthPick"));

        void Choose(string month)
        {
            popup.IsOpen = false;
            ShowHighlightsMonth(month);
            RankingMonthName.Focus();
        }
        void Fill(int year, string? focus)
        {
            card.Child = BuildMonthCalendar(months, year, shown, Choose, Fill);
            if (focus != null) FocusIn(card, focus);
        }
        Fill(HighlightMonths.YearOf(shown), null);

        card.PreviewKeyDown += (_, k) =>
        {
            if (k.Key != Key.Escape) return;
            k.Handled = true;
            popup.IsOpen = false;
            RankingMonthName.Focus();
        };
        popup.Child = Shaded(card, new DropShadowEffect { BlurRadius = 34, ShadowDepth = 14, Direction = 270, Opacity = .6 });
        ChromePopups.Track(popup, RankingMonthName);
        popup.Opened += (_, _) =>
        {
            RankingMonthNameChevron.RenderTransform = new RotateTransform(180);
            Dispatcher.BeginInvoke(() => FocusIn(card, "RankingMonth:" + shown), DispatcherPriority.Input);
        };
        popup.Closed += (_, _) => RankingMonthNameChevron.RenderTransform = Transform.Identity;
        popup.IsOpen = true;
    }

    private static void FocusIn(DependencyObject root, string automationId)
    {
        var buttons = ButtonsOf(root).ToList();
        (buttons.FirstOrDefault(b => b.IsEnabled && AutomationProperties.GetAutomationId(b) == automationId)
            ?? buttons.FirstOrDefault(b => b.IsEnabled))?.Focus();
    }

    private static IEnumerable<Button> ButtonsOf(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is Button button) yield return button;
            foreach (var inner in ButtonsOf(child)) yield return inner;
        }
    }

    /// <summary>
    /// The calendar of one year: the year (with arrows once there is more than one), its twelve
    /// months with how many matches each had, and "Back to December" while another month is shown.
    /// </summary>
    internal FrameworkElement BuildMonthCalendar(HighlightMonths months, int year, string shown,
        Action<string> choose, Action<int, string?> turnTo)
    {
        var stack = new StackPanel();

        var head = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = 30 };
        var number = HlText(year.ToString(CultureInfo.InvariantCulture), "HlNameFirstSize", "#F0F5FB", weight: FontWeights.SemiBold);
        number.MinWidth = 56;
        number.TextAlignment = TextAlignment.Center;
        number.Margin = new Thickness(10, 0, 10, 0);
        if (months.HasYears) head.Children.Add(YearArrow("RankingYearBefore", "RkArrowLeft", "MpHlYearPrev", year - 1));
        head.Children.Add(number);
        if (months.HasYears) head.Children.Add(YearArrow("RankingYearAfter", "RkArrowRight", "MpHlYearNext", year + 1));
        stack.Children.Add(head);

        var grid = new UniformGrid { Columns = 3, Margin = new Thickness(-3, 7, -3, -3) };
        foreach (var cell in months.Year(year, shown)) grid.Children.Add(BuildMonthCell(cell, choose));
        stack.Children.Add(grid);

        if (shown != months.Current)
        {
            var back = new Button
            {
                Content = Strings.Format("MpHlSeeCurrent", months.Current[..4] == shown[..4]
                    ? HighlightsView.MonthName(months.Current, Strings.Culture) ?? months.Current
                    : MonthOfYearInSentence(months.Current)),
                HorizontalAlignment = HorizontalAlignment.Center,
                FontWeight = FontWeights.SemiBold,
                Foreground = Solid("#9FC6F5"),
                Padding = new Thickness(4, 2, 4, 2),
            };
            back.SetResourceReference(StyleProperty, "MpLinkButton");
            back.SetResourceReference(FontSizeProperty, "MpBodySize");
            AutomationProperties.SetAutomationId(back, "RankingMonthBackToNow");
            back.Click += (_, _) => choose(months.Current);
            stack.Children.Add(new Border
            {
                Margin = new Thickness(0, 10, 0, 0),
                Padding = new Thickness(0, 9, 0, 0),
                BorderBrush = Solid("#14FFFFFF"),
                BorderThickness = new Thickness(0, 1, 0, 0),
                Child = back,
            });
        }
        return stack;

        Button YearArrow(string id, string art, string nameKey, int to)
        {
            var arrow = new Button { Content = FindResource(art), IsEnabled = to >= months.FirstYear && to <= months.LastYear };
            arrow.Style = (Style)FindResource("RkMonthArrow");
            arrow.ToolTip = to >= months.FirstYear && to <= months.LastYear
                ? TooltipHelper.Wrap(to.ToString(CultureInfo.InvariantCulture)) : null;
            AutomationProperties.SetAutomationId(arrow, id);
            AutomationProperties.SetName(arrow, Strings.Get(nameKey));
            arrow.Click += (_, _) => turnTo(to, id);
            return arrow;
        }
    }

    private Button BuildMonthCell(HighlightMonthCell cell, Action<string> choose)
    {
        var name = MonthLabel(cell.Month);
        var words = new StackPanel();
        var title = HlText(name, "HlNameSize", cell.Shown ? "#FFFFFF" : cell.CanOpen ? "#DCE7F5" : "#55657D", weight: FontWeights.SemiBold);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        words.Children.Add(title);
        var count = cell.Matches == 1 ? Strings.Get("MpHlMonthMatchesOne")
            : Strings.Format("MpHlMonthMatches", cell.Matches.ToString("N0", Strings.Culture));
        if (cell.CanOpen)
        {
            var matches = HlText(count, "HlDetailSize", cell.Shown ? "#CFE2F7" : "#A8BCD2");
            matches.HorizontalAlignment = HorizontalAlignment.Center;
            matches.Margin = new Thickness(0, 2, 0, 0);
            words.Children.Add(matches);
        }
        var why = cell.State switch
        {
            HighlightMonthState.Current => Strings.Get("MpHlMonthToday"),
            HighlightMonthState.Future => Strings.Get("MpHlMonthFuture"),
            HighlightMonthState.Empty => Strings.Get("MpHlMonthEmpty"),
            _ => MonthOfYear(cell.Month),
        };
        var button = new Button
        {
            Content = words,
            Margin = new Thickness(3),
            IsEnabled = cell.CanOpen,
            Tag = cell.Shown ? "active" : null,
            Style = (Style)FindResource("RkMonthCell"),
            ToolTip = TooltipHelper.Wrap(why),
        };
        AutomationProperties.SetAutomationId(button, "RankingMonth:" + cell.Month);
        AutomationProperties.SetName(button, cell.CanOpen ? $"{MonthOfYear(cell.Month)}, {count}" : $"{MonthOfYear(cell.Month)}, {why}");
        button.Click += (_, _) => choose(cell.Month);
        return button;
    }
}
