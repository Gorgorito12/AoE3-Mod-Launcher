using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The tournament's one row of tools (design 155): the tabs, the rounds, "Go to my match", the zoom,
/// "?" with the legend, and the search.
///
/// <para>Every part is built once and only shown or hidden as the window changes
/// (<see cref="TournamentToolRow"/>), so resizing keeps what is typed in the search and in the zoom,
/// with the caret where it was.</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The shape the page is drawn in; the head is rebuilt when it changes.</summary>
    internal TournamentPageLayout _tournamentLayout;

    private FrameworkElement? _toolTabs, _toolRounds, _toolRoundsMenu, _toolMine, _toolZoom, _toolHelp, _toolSearchIcon;
    private Border? _toolSearch;
    private TextBlock? _toolRoundText;
    private Ellipse? _toolRoundDot, _toolRoundLive;
    private FrameworkElement? _bracketLegend;

    /// <summary>The search was opened from its icon and nothing is written in it yet.</summary>
    private bool _tournamentSearchOpen;

    /// <summary>The round picked in the menu, by tournament: what the closed menu says.</summary>
    private readonly Dictionary<string, int> _tournamentRound = new();

    private const double ToolGap = 10, SearchWidth = 220, SearchMin = 110, SearchIconWidth = 34;

    /// <summary>The detail's width in the page's own units. Computed, not read from the detail: its own
    /// size comes a layout later, and the first drawing would use the one before.</summary>
    private double TournamentDetailWidth()
    {
        double content = TournamentsView.ActualWidth > 0 ? TournamentsView.ActualWidth + 40 : FrameSize().Width;
        return TournamentPageLayout.DetailWidth(content, FrameSize().Width, _tournamentListOpen);
    }

    private TournamentPageLayout TournamentLayoutNow()
    {
        var frame = FrameSize();
        return TournamentPageLayout.For(frame.Width, frame.Height, TournamentDetailWidth());
    }

    private FrameworkElement BuildTournamentTools(TournamentDetail t)
    {
        var line = new FlexLine { Gap = ToolGap, LineGap = 8 };
        _tournamentTabRow = line;
        line.Loaded += (_, _) => { if (ReferenceEquals(line, _tournamentTabRow)) ApplyTournamentMetrics(); };
        line.Children.Add(_toolTabs = BuildTournamentTabs(t));
        line.Children.Add(_toolRounds = BuildRoundChips(t));
        line.Children.Add(_toolRoundsMenu = BuildRoundsMenu(t));
        var mine = Secondary(Strings.Get("TpGoMine"), GoToMyMatch);
        Spoken(mine, "TournamentGoMine", Strings.Get("TpGoMine"));
        line.Children.Add(_toolMine = mine);

        var spring = new Border();
        FlexLine.SetSpring(spring, true);
        line.Children.Add(spring);

        line.Children.Add(_toolZoom = BuildZoomTools());
        line.Children.Add(_toolHelp = BuildLegendButton(t));
        line.Children.Add(_toolSearchIcon = BuildSearchIcon());
        line.Children.Add(_toolSearch = BuildTournamentSearch(t));
        return line;
    }

    // ---------------------------------------------------------------- the tabs

    private Border BuildTournamentTabs(TournamentDetail t)
    {
        var me = TournamentViewerId(t);
        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
        int pending = (t.Entrants ?? new()).Count(e => e.Status == "pending");
        int people = (t.Entrants ?? new()).Count(e => e.Status == "confirmed");
        bool organises = TournamentPermissions.IsOwnerOrManager(t, me);
        var active = _tournamentTabs[t.Id];

        void Tab(TournamentTab tab, string key, string? count)
        {
            bool on = tab == active;
            var words = new StackPanel { Orientation = Orientation.Horizontal };
            var caption = Say(Strings.Get(key), "SetRowTitleSize", on ? "#FFFFFF" : "#A8BCD2", on ? FontWeights.SemiBold : FontWeights.Medium);
            caption.FontSize = 13;
            words.Children.Add(caption);
            if (count != null)
            {
                bool caution = tab == TournamentTab.People && pending > 0 && organises;
                words.Children.Add(Say(count, "SetCaptionSize", caution ? "#F5BD76" : on ? "#C3D2E5" : "#8C9CB1", FontWeights.SemiBold, new Thickness(7, 0, 0, 0), mono: true));
            }
            var button = new Button
            {
                Content = words,
                Height = 30,
                Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(tab == TournamentTab.Bracket ? 0 : 3, 0, 0, 0),
                Background = on ? ActiveChipFill() : Brushes.Transparent,
                BorderBrush = on ? ActiveChipRim() : Brushes.Transparent,
                Tag = 7d,
            };
            button.SetResourceReference(StyleProperty, "TournamentChip");
            Spoken(button, "TournamentTab:" + tab, caption.Text);
            button.Click += (_, _) =>
            {
                _tournamentTabs[t.Id] = tab;
                RenderTournamentDetail();
            };
            tabs.Children.Add(button);
        }

        Tab(TournamentTab.Bracket, "TpTabBracket", null);
        var peopleCount = people == 0 ? null : people.ToString();
        if (pending > 0 && organises) peopleCount = Strings.Format("TpToDecide", people, pending);
        Tab(TournamentTab.People, "TpTabPeople", peopleCount);
        if (organises) Tab(TournamentTab.Organise, "TpTabOrganise", null);

        return new Border
        {
            Padding = new Thickness(3),
            CornerRadius = new CornerRadius(9),
            Background = Frozen(0x9E, 0x0A, 0x13, 0x21),
            BorderBrush = Frozen(0x14, 0xFF, 0xFF, 0xFF),
            BorderThickness = new Thickness(1),
            Child = tabs,
        };
    }

    // ---------------------------------------------------------------- the rounds

    private static List<int> RoundsOf(TournamentDetail t) => (t.Matches ?? new()).Select(m => m.Round).Distinct().OrderBy(r => r).ToList();

    private static bool IsRoundNow(TournamentDetail t, int round) => t.Status == "running" && round == TournamentPage.CurrentRound(t);

    private StackPanel BuildRoundChips(TournamentDetail t)
    {
        var anchors = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var round in RoundsOf(t))
        {
            bool now = IsRoundNow(t, round);
            var words = new StackPanel { Orientation = Orientation.Horizontal };
            if (now)
            {
                var beat = Dot(6, Solid(StateColors.Blue), 6);
                AttachChipPulse(beat);
                words.Children.Add(beat);
            }
            words.Children.Add(Say(TournamentPage.RoundName(t, round), "SetDescSize", now ? "#FFFFFF" : "#C3D2E5", FontWeights.SemiBold));
            var anchor = new Button
            {
                Content = words,
                Height = 30,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(anchors.Children.Count == 0 ? 0 : 6, 0, 0, 0),
                Background = Frozen(0x8C, 0x0A, 0x13, 0x21),
                BorderBrush = now ? Tint(StateColors.Blue, .7) : Frozen(0x1F, 0xFF, 0xFF, 0xFF),
                Tag = 15d,
            };
            anchor.SetResourceReference(StyleProperty, "TournamentChip");
            Spoken(anchor, "TournamentRound:" + round, TournamentPage.RoundName(t, round));
            int target = round;
            anchor.Click += (_, _) => GoToRound(t, target);
            anchors.Children.Add(anchor);
        }
        return anchors;
    }

    /// <summary>The rounds in a menu: the round on show, and under it all of them with how many
    /// matches each has. Its first line is the viewer's match where that has no button of its own.</summary>
    private Button BuildRoundsMenu(TournamentDetail t)
    {
        _toolRoundDot = Dot(7, Ink("#61779A"), 8);
        // Two dots, so the one that beats stops when it is not on show.
        _toolRoundLive = Dot(7, Solid(StateColors.Blue), 8);
        AttachChipPulse(_toolRoundLive);
        _toolRoundText = Say("", "SetRowDescSize", "#DCE7F5", FontWeights.SemiBold);
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(_toolRoundDot);
        line.Children.Add(_toolRoundLive);
        line.Children.Add(_toolRoundText);
        line.Children.Add(new Path
        {
            Data = Geometry.Parse("M1,1 L5,5 L9,1"),
            Stroke = Ink("#A8BCD2"),
            StrokeThickness = 1.5,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8, 1, 0, 0),
        });
        var button = Secondary("", () => { });
        button.Content = line;
        button.MinWidth = 0;
        button.Padding = new Thickness(11, 0, 11, 0);
        button.ToolTip = TooltipHelper.Wrap(Strings.Get("TpGoRound"));
        Spoken(button, "TournamentRounds", Strings.Get("TpGoRound"));
        button.Click += (_, _) =>
        {
            var items = new StackPanel();
            var popup = TournamentPopup(button, items, 0, new Thickness(4), 0, 6);
            void Item(string id, string caption, string ink, string? count, Action go)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                row.Children.Add(Say(caption, "DialogBodySize", ink));
                if (count != null)
                {
                    var figure = Say(count, "SetDescSize", "#8C9CB1", margin: new Thickness(14, 0, 0, 0), mono: true);
                    Grid.SetColumn(figure, 1);
                    row.Children.Add(figure);
                }
                var item = new Button
                {
                    Content = row, Height = 34, MinWidth = 182, Padding = new Thickness(10, 0, 10, 0),
                    HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Tag = 7d,
                };
                item.SetResourceReference(StyleProperty, "TournamentChip");
                Spoken(item, id, caption);
                item.Click += (_, _) =>
                {
                    popup.IsOpen = false;
                    go();
                };
                items.Children.Add(item);
            }
            if (_mineBox != null && _toolMine?.Visibility != Visibility.Visible)
                Item("TournamentRoundsMine", Strings.Get("TpGoMine"), ToHex(ModAccent.TextOn(_pageAccent)), null, GoToMyMatch);
            foreach (var round in RoundsOf(t))
                Item("TournamentRoundItem:" + round, TournamentPage.RoundName(t, round), "#E8F0FA",
                    t.Matches!.Count(m => m.Round == round).ToString(Strings.Culture), () => GoToRound(t, round));
            OpenTournamentPopup(popup, button);
        };
        PaintRoundsMenu(t);
        return button;
    }

    /// <summary>What the closed menu says: the round picked, or the one being played.</summary>
    private void PaintRoundsMenu(TournamentDetail t)
    {
        if (_toolRoundText == null || _toolRoundDot == null || _toolRoundLive == null || TournamentPage.CurrentRound(t) is not int current) return;
        int round = _tournamentRound.TryGetValue(t.Id, out var picked) && RoundsOf(t).Contains(picked) ? picked : current;
        _toolRoundText.Text = TournamentPage.RoundName(t, round);
        bool now = IsRoundNow(t, round);
        _toolRoundDot.Visibility = now ? Visibility.Collapsed : Visibility.Visible;
        _toolRoundLive.Visibility = now ? Visibility.Visible : Visibility.Collapsed;
    }

    private void GoToRound(TournamentDetail t, int round)
    {
        _tournamentRound[t.Id] = round;
        PaintRoundsMenu(t);
        ScrollBracketToRound(round);
    }

    // ---------------------------------------------------------------- the zoom

    private Border BuildZoomTools()
    {
        var zoom = new StackPanel { Orientation = Orientation.Horizontal };
        Button Step(string glyph, string tip, int direction)
        {
            var button = new Button { Content = glyph, Width = 28, Height = 30, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Ink("#DCE7F5"), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, ToolTip = TooltipHelper.Wrap(Strings.Get(tip)), Tag = 7d };
            button.SetResourceReference(StyleProperty, "TournamentChip");
            Spoken(button, direction > 0 ? "TournamentZoomIn" : "TournamentZoomOut", Strings.Get(tip));
            button.Click += (_, _) => ChooseBracketZoom(BracketZoom.Step(_bracketZoom, direction));
            return button;
        }
        _zoomText = BuildZoomBox();
        zoom.Children.Add(Step("−", "TpZoomOut", -1));
        zoom.Children.Add(_zoomText);
        zoom.Children.Add(Step("+", "TpZoomIn", 1));
        var fit = new Button
        {
            Content = Say(Strings.Get("TpZoomFit"), "SetDescSize", "#DCE7F5", FontWeights.SemiBold),
            Height = 30, Padding = new Thickness(9, 0, 9, 0),
            Background = Brushes.Transparent, BorderBrush = Brushes.Transparent,
            ToolTip = TooltipHelper.Wrap(Strings.Get("TpZoomFitTip")), Tag = 7d,
        };
        fit.SetResourceReference(StyleProperty, "TournamentChip");
        Spoken(fit, "TournamentZoomFit", Strings.Get("TpZoomFit"));
        fit.Click += (_, _) => FitBracketZoom();
        zoom.Children.Add(new Border { Width = 1, Margin = new Thickness(1, 7, 1, 7), Background = Frozen(0x1F, 0xFF, 0xFF, 0xFF) });
        zoom.Children.Add(fit);
        _zoomBox = new Border
        {
            Height = 32, CornerRadius = new CornerRadius(7), Background = Ink("#1A2C48"),
            BorderBrush = _ambient is { } tone ? Solid(tone.ToolRim) : SecondaryRim, BorderThickness = new Thickness(1), Child = zoom,
        };
        return _zoomBox;
    }

    /// <summary>
    /// The zoom's figure, which can be typed over: Enter or leaving the box applies it, Esc puts the
    /// current one back.
    /// </summary>
    private TextBox BuildZoomBox()
    {
        var box = new TextBox
        {
            Text = _bracketZoom + " %",
            Width = TextScale.Widened(46),
            MaxLength = 6,
            FontWeight = FontWeights.SemiBold,
            FontFamily = MonoFont,
            TextAlignment = TextAlignment.Center,
            VerticalAlignment = VerticalAlignment.Stretch,
            Cursor = Cursors.IBeam,
            ToolTip = TooltipHelper.Wrap(Strings.Format("TpZoomTypeTip", BracketZoom.Min, BracketZoom.Max)),
        };
        box.SetResourceReference(StyleProperty, "DialogBareText");
        box.SetResourceReference(Control.FontSizeProperty, "SetDescSize");
        box.Foreground = Ink("#C3D2E5");
        Spoken(box, "TournamentZoomValue", Strings.Get("TpZoomValue"));
        void Show() => box.Text = _bracketZoom + " %";
        void Apply()
        {
            if (box.Text != _bracketZoom + " %" && BracketZoom.Parse(box.Text) is { } asked) ChooseBracketZoom(asked);
            Show();
        }
        box.GotKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(box.SelectAll);
        box.LostKeyboardFocus += (_, _) => Apply();
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            e.Handled = true;
            if (e.Key == Key.Enter) Apply(); else Show();
            box.SelectAll();
        };
        return box;
    }

    // ---------------------------------------------------------------- the legend

    /// <summary>"?", on a short window: the legend in a card, instead of taking 40 px from the bracket.</summary>
    private Button BuildLegendButton(TournamentDetail t)
    {
        var button = Secondary("?", () => { });
        button.Width = button.MinWidth = 32;
        button.Padding = new Thickness(0);
        button.FontWeight = FontWeights.Bold;
        button.SetResourceReference(Control.FontSizeProperty, "SetRowTitleSize");
        button.ToolTip = TooltipHelper.Wrap(Strings.Get("TpLegendTip"));
        Spoken(button, "TournamentLegend", Strings.Get("TpLegendTip"));
        button.Click += (_, _) =>
        {
            var column = new StackPanel();
            foreach (var item in LegendItems(t))
            {
                item.Margin = new Thickness(0, column.Children.Count == 0 ? 0 : 10, 0, 0);
                column.Children.Add(item);
            }
            // Against the button's right edge: from its left it would cover the search.
            OpenTournamentPopup(TournamentPopup(button, column, 216, new Thickness(16, 14, 16, 14), 32 - TextScale.Widened(216), 6), button);
        };
        return button;
    }

    // ---------------------------------------------------------------- the search

    private static Path SearchGlass(string ink) => new()
    {
        Data = Geometry.Parse("M5.5,1.3 A4.2,4.2 0 1 1 5.49,1.3 Z M8.7,8.7 L12,12"),
        Stroke = Ink(ink),
        StrokeThickness = 1.5,
        StrokeStartLineCap = PenLineCap.Round,
        StrokeEndLineCap = PenLineCap.Round,
        Width = 13,
        Height = 13,
        VerticalAlignment = VerticalAlignment.Center,
    };

    private Button BuildSearchIcon()
    {
        var button = Secondary("", () =>
        {
            _tournamentSearchOpen = true;
            ApplyTournamentMetrics();
            _tournamentSearch?.Focus();
        });
        button.Content = SearchGlass("#DCE7F5");
        button.Width = button.MinWidth = SearchIconWidth;
        button.Padding = new Thickness(0);
        var tip = Strings.Get(_pageTournament is { } t && TournamentPage.IsTeam(t) ? "TpSearchTeam" : "TpSearchPlayer");
        button.ToolTip = TooltipHelper.Wrap(tip);
        Spoken(button, "TournamentSearchOpen", tip);
        return button;
    }

    private Border BuildTournamentSearch(TournamentDetail t)
    {
        var search = new TextBox { Text = _tournamentQuery, VerticalAlignment = VerticalAlignment.Center };
        _tournamentSearch = search;
        search.SetResourceReference(StyleProperty, "DialogBareText");
        search.SetResourceReference(Control.FontSizeProperty, "SetRowDescSize");
        var hint = Strings.Get(TournamentPage.IsTeam(t) ? "TpSearchTeam" : "TpSearchPlayer");
        Spoken(search, "TournamentSearch", hint);
        var placeholder = Say(hint, "SetRowDescSize", "#8C9CB1");
        placeholder.IsHitTestVisible = false;
        placeholder.TextTrimming = TextTrimming.CharacterEllipsis;
        placeholder.Visibility = _tournamentQuery.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var field = new Grid { Margin = new Thickness(8, 0, 8, 0) };
        field.Children.Add(search);
        field.Children.Add(placeholder);
        Grid.SetColumn(field, 1);

        _tournamentSearchCount = Say("", "SetCaptionSize", "#A8BCD2", FontWeights.SemiBold, mono: true);
        var close = new Button { Content = "✕", Width = 18, Height = 18, Foreground = Ink("#8C9CB1"), Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Tag = 4d, Margin = new Thickness(6, 0, 0, 0) };
        close.SetResourceReference(StyleProperty, "TournamentChip");
        close.SetResourceReference(Control.FontSizeProperty, "SetControlSize");
        Spoken(close, "TournamentSearchClear", Strings.Get("TpClose"));
        close.Click += (_, _) =>
        {
            search.Text = "";
            if (!search.IsKeyboardFocusWithin) CloseEmptySearch();
        };
        var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        end.Children.Add(_tournamentSearchCount);
        end.Children.Add(close);
        end.Visibility = _tournamentQuery.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        Grid.SetColumn(end, 2);

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition());
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.Children.Add(SearchGlass("#8C9CB1"));
        grid.Children.Add(field);
        grid.Children.Add(end);

        var box = new Border
        {
            Width = SearchWidth,
            Height = 32,
            Padding = new Thickness(9, 0, 9, 0),
            CornerRadius = new CornerRadius(7),
            Background = Ink("#0D1828"),
            BorderBrush = SecondaryRim,
            BorderThickness = new Thickness(1),
            Child = grid,
        };
        search.TextChanged += (_, _) =>
        {
            _tournamentQuery = search.Text.Trim();
            bool has = _tournamentQuery.Length > 0;
            placeholder.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            end.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
            box.BorderBrush = has ? Ink("#2F7FE0") : SecondaryRim;
            ApplyTournamentSearch(t);
        };
        // Opened from the icon and left empty, it goes back to being the icon.
        search.LostKeyboardFocus += (_, _) => { if (ReferenceEquals(search, _tournamentSearch)) CloseEmptySearch(); };
        search.PreviewKeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            search.Text = "";
            Keyboard.ClearFocus();
            CloseEmptySearch();
        };
        return box;
    }

    private void CloseEmptySearch()
    {
        if (!_tournamentSearchOpen || _tournamentQuery.Length > 0) return;
        _tournamentSearchOpen = false;
        ApplyTournamentMetrics();
    }

    // ---------------------------------------------------------------- what has room

    /// <summary>
    /// Everything of the page that follows the window: the title's size, the head's shape, the gaps
    /// and which tools have room. Writes nothing that can move the size that triggered it: the
    /// detail's width comes from the window and the list, never from what the detail holds.
    /// </summary>
    private void ApplyTournamentMetrics()
    {
        if (_tournamentListOpen)
        {
            TournamentsListColumn.Width = new GridLength(ListWidth());
            TournamentCreateColumn.MinWidth = ToolWidth(TournamentCreateButton);
        }
        if (_pageTournament is not { } t || _tournamentHead == null) return;
        var now = TournamentLayoutNow();
        if (now.Wide != _tournamentLayout.Wide || now.Low != _tournamentLayout.Low)
        {
            _tournamentLayout = now;
            FillTournamentHead(t);
            _setTournamentBackdrop?.Invoke(_activeSubtab != Subtab.Tournaments || string.IsNullOrEmpty(t.ModId) ? null : ModRegistry.Find(t.ModId));
        }
        _tournamentLayout = now;
        if (_tournamentTitle != null) _tournamentTitle.FontSize = now.TitleSize;
        _tournamentHead.Margin = new Thickness(0, 0, 0, now.Gap);
        if (_tournamentTabRow != null) _tournamentTabRow.Margin = new Thickness(0, 0, 0, now.Gap);
        if (_bracketLegend != null) _bracketLegend.Visibility = now.Low ? Visibility.Collapsed : Visibility.Visible;
        ApplyTournamentToolRow(t);
    }

    private void FillTournamentHead(TournamentDetail t)
    {
        if (_tournamentHead == null) return;
        _tournamentHead.Children.Clear();
        _tournamentHead.Children.Add(BuildTournamentHeader(t, TournamentViewerId(t)));
    }

    private void ApplyTournamentToolRow(TournamentDetail t)
    {
        if (_tournamentTabRow == null || _toolSearch == null || !_tournamentTabs.TryGetValue(t.Id, out var tab)) return;
        bool hasBracket = t.Matches is { Count: > 0 };
        bool bracket = tab == TournamentTab.Bracket && hasBracket;
        bool canSearch = tab == TournamentTab.People || bracket;
        bool organises = TournamentPermissions.IsOwnerOrManager(t, TournamentViewerId(t));
        double detail = TournamentDetailWidth();
        bool searching = _tournamentSearchOpen || _tournamentQuery.Length > 0 || _toolSearch.IsKeyboardFocusWithin;

        double W(FrameworkElement? part) => ToolWidth(part);
        double Sum(params double[] widths) => widths.Where(w => w > 0).Sum(w => w + ToolGap) - ToolGap;
        double mine = _mineBox != null && !(organises && detail < TournamentToolRow.MineInMenuUnder) ? W(_toolMine) : 0;
        double help = _tournamentLayout.Low ? W(_toolHelp) : 0;
        double common = Sum(W(_toolTabs), mine, W(_toolZoom), help, SearchIconWidth) + ToolGap;
        var row = TournamentToolRow.For(detail, organises, _mineBox != null, bracket, searching,
            common + W(_toolRounds), common + W(_toolRoundsMenu), SearchWidth - SearchIconWidth);

        static void Show(FrameworkElement? part, bool on)
        {
            if (part != null) part.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
        Show(_toolRounds, bracket && row.RoundChips);
        Show(_toolRoundsMenu, bracket && !row.RoundChips);
        Show(_toolMine, row.GoMine);
        Show(_toolZoom, bracket && row.Zoom);
        Show(_toolHelp, bracket && _tournamentLayout.Low);
        Show(_toolSearchIcon, canSearch && !row.SearchBox);
        Show(_toolSearch, canSearch && row.SearchBox);

        // The box gives way before the row breaks in two: 220 with room, never under 110.
        double others = Sum(W(_toolTabs), bracket ? W(row.RoundChips ? _toolRounds : _toolRoundsMenu) : 0,
            row.GoMine ? W(_toolMine) : 0, bracket && row.Zoom ? W(_toolZoom) : 0, bracket ? help : 0) + ToolGap;
        _toolSearch.Width = Math.Clamp(detail - others, SearchMin, SearchWidth);
    }

    /// <summary>What a tool takes, shown or not: a hidden one measures nothing.</summary>
    internal static double ToolWidth(FrameworkElement? part)
    {
        // Measured by hand before its first layout, text keeps a width that is not the one it is drawn
        // with, and ran over the edge of its button. The row asks again once it is loaded.
        if (part == null || (!part.IsLoaded && Window.GetWindow(part) != null)) return 0;
        var was = part.Visibility;
        if (was != Visibility.Visible) part.Visibility = Visibility.Visible;
        part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double width = part.DesiredSize.Width;
        if (was != Visibility.Visible) part.Visibility = was;
        return width;
    }
}
