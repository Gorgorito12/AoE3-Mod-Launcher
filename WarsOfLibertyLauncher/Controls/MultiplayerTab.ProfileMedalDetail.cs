using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A medal in big over the profile, and the painting of a war over the whole window (design 169, A to C).
/// <see cref="MedalDetailView"/> decides what the medal says and where the arrows lead.
///
/// <para>It is drawn from what the page kept when it was (<see cref="MedalPage"/>): a press comes outside a
/// render, when the fields are the viewer's own again, whoever the page is about.</para>
/// </summary>
public partial class MultiplayerTab
{
    /// <summary>The medals on the page, in their order, and whose they are.</summary>
    /// <param name="Covers">The wars whose painting the viewer may put behind their name; true = it is up.</param>
    private sealed record MedalPage(string List, IReadOnlyList<(AchievementItem Item, AchievementGroup Group)> Shown, bool Them,
        string? UserId, string? UserName, IReadOnlyDictionary<string, bool> Covers)
    {
        internal IReadOnlyList<string> Ids { get; } = Shown.Select(s => s.Item.Id).ToList();
    }

    private MedalPage? _medalPage;

    /// <summary>The tiles on screen, for the keyboard to go back to the one it left.</summary>
    private readonly Dictionary<string, PressTile> _medalTiles = new();

    /// <summary>The medal that is open, and whether its painting is.</summary>
    private string? _medalOpen;
    private bool _medalPainting;

    private string? _medalKey;

    /// <summary>The painting is on its way: nothing is pressed until it arrives.</summary>
    private PaintingFlight? _medalFlight;

    /// <summary>How long that takes. The preview slows it down to be looked at half-way.</summary>
    private double _medalFlightTime = PaintingFlight.Milliseconds;

    private FrameworkElement? _medalLayer, _medalCard, _medalPaintingLayer;
    private Border? _medalStrip;
    private FrameworkElement? _medalThumb;
    private Image? _medalWhole;

    /// <summary>Test seam: where the medal is drawn when the profile has no window.</summary>
    internal Grid? ProfilePopupOverride { get; set; }

    private Grid? MedalHost => ProfilePopupOverride ?? _profileWindow?.ProfilePopupHost;

    internal (string? Medal, bool Painting) MedalInView => (_medalOpen, _medalPainting);

    private static bool MedalsMove => !RankBadge.ReducedEffects && SystemParameters.ClientAreaAnimation;

    private MedalPage MedalPageOf(string list, IReadOnlyList<(AchievementItem, AchievementGroup)> shown)
    {
        var covers = new Dictionary<string, bool>();
        if (!_renderingOtherProfile && _cachedStanding is { } standing && ProfileCoverView.CanChoose(standing))
            foreach (var cover in ProfileCoverView.All(standing).Where(c => c.Won)) covers[cover.Id] = cover.Shown;
        return new(list, shown, _renderingOtherProfile, ProfileViewerId, _renderingOtherProfile ? _profileOther?.DisplayName : null, covers);
    }

    // ---------------------------------------------------------------- opening, moving, closing

    internal void OpenMedal(string id)
    {
        if (_medalPage?.Ids.Contains(id) != true || MedalHost == null) return;
        (_medalOpen, _medalPainting) = (id, false);
        DrawMedal(entering: true);
        _profileWindow?.Activate();
    }

    /// <summary>Takes it away and leaves the keyboard on the tile of the medal that was being looked at.</summary>
    internal void CloseMedal(bool focus = true)
    {
        if (_medalOpen is not { } id) return;
        ForgetMedal();
        if (focus && _medalTiles.TryGetValue(id, out var tile)) tile.Focus();
    }

    private void ForgetMedal()
    {
        if (_medalOpen == null) return;
        (_medalOpen, _medalPainting, _medalKey, _medalFlight) = (null, false, null, null);
        // The big paintings go with what drew them: the cache only holds them weakly.
        (_medalLayer, _medalCard, _medalPaintingLayer, _medalStrip, _medalThumb, _medalWhole) = (null, null, null, null, null, null);
        if (MedalHost is not { } host) return;
        host.Children.Clear();
        host.Visibility = Visibility.Collapsed;
    }

    private void StepMedal(int by)
    {
        if (_medalFlight != null || _medalPage is not { } page || _medalOpen is not { } from) return;
        string to = MedalDetailView.Step(page.Ids, from, by, _medalPainting);
        if (to == from) return;
        _medalOpen = to;
        DrawMedal(entering: false);
    }

    /// <summary>Escape and the arrows, wherever the keyboard is in the window. True when the key was for this.</summary>
    internal bool MedalKey(Key key)
    {
        if (_medalOpen == null) return false;
        // Every key waits for the painting, Escape too: it would close what is on its way.
        if (_medalFlight != null) return true;
        switch (key)
        {
            case System.Windows.Input.Key.Escape:
                if (_medalPainting) LeavePainting();
                else CloseMedal();
                return true;
            case System.Windows.Input.Key.Left:
                StepMedal(-1);
                return true;
            case System.Windows.Input.Key.Right:
                StepMedal(1);
                return true;
            default:
                return false;
        }
    }

    /// <summary>After the page was drawn again: the same medal with what is known now, or nothing when it is
    /// not there any more.</summary>
    private void RefreshMedal()
    {
        if (_medalOpen is not { } id) return;
        if (_medalPage?.Ids.Contains(id) != true) ForgetMedal();
        else if (_medalFlight == null) DrawMedal(entering: false);
    }

    private void DrawMedal(bool entering)
    {
        if (MedalHost is not { } host || _medalPage is not { } page || _medalOpen is not { } id) return;
        var (item, group) = page.Shown.First(s => s.Item.Id == id);
        var detail = MedalDetailView.Of(item, group, page.List, page.Them);
        bool? cover = page.Covers.TryGetValue(id, out bool up) ? up : null;
        // A record of two answers that say the same is the same, so a read that changes nothing leaves it alone.
        string key = string.Join("|", id, _medalPainting, cover, item.EarnedAt, item.Value, detail.WonIn, page.Them,
            Strings.Culture.Name, TextScale.CurrentFactor, string.Join(",", detail.Ranks.Select(r => r.When)));
        if (key == _medalKey) return;
        _medalKey = key;

        string? focused = (Keyboard.FocusedElement as DependencyObject) is { } at && host.IsKeyboardFocusWithin
            ? AutomationProperties.GetAutomationId(at) : null;
        host.Children.Clear();
        _medalLayer = BuildMedalLayer(detail, page, cover, entering);
        host.Children.Add(_medalLayer);
        _medalPaintingLayer = null;
        if (_medalPainting && BuildPaintingLayer(detail, cover) is { } painting)
        {
            _medalPaintingLayer = painting;
            _medalLayer.Visibility = Visibility.Hidden;
            host.Children.Add(painting);
        }
        host.Visibility = Visibility.Visible;
        FocusMedal(focused);
    }

    /// <summary>The keyboard stays inside: on the button it was on, or on the one that closes.</summary>
    private void FocusMedal(string? on) => Dispatcher.BeginInvoke(new Action(() =>
    {
        if ((_medalPaintingLayer ?? _medalLayer) is not { } layer) return;
        var buttons = AllButtons(layer).ToList();
        (buttons.FirstOrDefault(b => !string.IsNullOrEmpty(on) && AutomationProperties.GetAutomationId(b) == on)
         ?? buttons.FirstOrDefault(b => AutomationProperties.GetAutomationId(b) is "Medal:Close" or "Medal:Back"))?.Focus();
    }), System.Windows.Threading.DispatcherPriority.Loaded);

    // ---------------------------------------------------------------- the medal

    private const double MedalCardWidth = 400, MedalStripHeight = 212;

    /// <summary>1.75 times the tile's.</summary>
    private const double MedalBigCoin = 112;

    private static SolidColorBrush MedalInk(string hex)
    {
        var brush = new SolidColorBrush(Medal.Hex(hex));
        brush.Freeze();
        return brush;
    }

    private static TextBlock MedalWords(string text, string size, string ink, bool strong = false, bool centred = false)
    {
        var words = new TextBlock
        {
            Text = text, TextWrapping = TextWrapping.Wrap, Foreground = MedalInk(ink),
            FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal,
            TextAlignment = centred ? TextAlignment.Center : TextAlignment.Left,
        };
        words.SetResourceReference(TextBlock.FontSizeProperty, size);
        return words;
    }

    private Grid BuildMedalLayer(MedalDetail detail, MedalPage page, bool? cover, bool entering)
    {
        var layer = new Grid();
        KeyboardNavigation.SetTabNavigation(layer, KeyboardNavigationMode.Cycle);
        var veil = new Border { Background = MedalInk("#A8050A12"), Tag = "MedalVeil" };
        veil.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            CloseMedal();
        };
        layer.Children.Add(veil);

        var content = BuildMedalCard(detail, page, cover);
        var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        // The bar is over the content: the painting reaches both edges of the card.
        scroll.SetResourceReference(StyleProperty, "MpPageScrollViewer");
        var inside = new Grid { Children = { scroll } };
        var close = StatsSoftButton("Medal:Close", Strings.Get("DlgClose"), MedalGlyph("M4,4 L12,12 M12,4 L4,12"), 8);
        (close.Width, close.Height) = (32, 32);
        (close.HorizontalAlignment, close.VerticalAlignment, close.Margin) = (HorizontalAlignment.Right, VerticalAlignment.Top, new Thickness(0, 10, 10, 0));
        close.Background = MedalInk("#800A1321");
        close.ToolTip = TooltipHelper.Wrap(Strings.Get("DlgClose"));
        close.Click += (_, _) => CloseMedal();
        inside.Children.Add(close);

        bool won = detail.Tile.State == MedalTileState.Earned;
        Brush ground = detail.Painting != null ? MedalInk(won ? "#17294A" : "#121F33")
            : new LinearGradientBrush(Medal.Hex(won || detail.Ranks.Count > 0 ? "#1D3355" : "#17273F"), Medal.Hex(won || detail.Ranks.Count > 0 ? "#14233B" : "#121F33"), 90);
        var card = new Border
        {
            Width = MedalCardWidth, CornerRadius = new CornerRadius(16), Background = ground, Child = inside,
            Tag = "MedalCard:" + detail.Id,
        };
        AutomationProperties.SetName(card, detail.Tile.Name);
        // The line is over the painting, which reaches the card's edges.
        inside.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(1), IsHitTestVisible = false,
            BorderBrush = MedalInk(won ? "#6BE6C06A" : "#4282AFFF"),
        });
        var both = new Grid();
        if (MedalsMove)
        {
            // Behind and by itself: on the card it would blur its words.
            both.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(16), Background = MedalInk("#FF0B1422"), Margin = new Thickness(1), IsHitTestVisible = false,
                Effect = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = 60, ShadowDepth = 24, Direction = 270, Opacity = .6, Color = Colors.Black },
            });
        }
        both.Children.Add(card);
        _medalCard = card;

        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var previous = MedalArrow(-1, "MedalPrevious");
        previous.Margin = new Thickness(0, 0, 14, 0);
        var next = MedalArrow(1, "MedalNext");
        next.Margin = new Thickness(14, 0, 0, 0);
        row.Children.Add(previous);
        row.Children.Add(both);
        row.Children.Add(next);
        if (page.Shown.Count < 2) previous.Visibility = next.Visibility = Visibility.Hidden;
        layer.Children.Add(row);

        // It stays clear of the title bar, which is over all this; what does not fit scrolls.
        void Room(double height) => scroll.MaxHeight = Math.Max(160, height - 2 * 46);
        layer.SizeChanged += (_, e) => Room(e.NewSize.Height);
        if (MedalHost is { ActualHeight: > 0 } host) Room(host.ActualHeight);

        if (entering && MedalsMove)
        {
            var time = TimeSpan.FromMilliseconds(200);
            var curve = new KeySpline(.2, .8, .3, 1);
            DoubleAnimationUsingKeyFrames To(double from) => new() { Duration = time, KeyFrames = { new DiscreteDoubleKeyFrame(from, KeyTime.FromPercent(0)), new SplineDoubleKeyFrame(1, KeyTime.FromPercent(1), curve) } };
            var size = new ScaleTransform(1, 1);
            both.RenderTransformOrigin = new Point(.5, .5);
            both.RenderTransform = size;
            var last = To(.9);
            // Left on, a scale of 1 keeps the words off the pixels.
            last.Completed += (_, _) => both.RenderTransform = Transform.Identity;
            size.BeginAnimation(ScaleTransform.ScaleXProperty, To(.9));
            size.BeginAnimation(ScaleTransform.ScaleYProperty, last);
            both.BeginAnimation(OpacityProperty, To(0));
        }
        return layer;
    }

    private static Path MedalGlyph(string data, double size = 16, double line = 1.7, string ink = "#DCE7F5") => new()
    {
        Data = Geometry.Parse(data), Stroke = MedalInk(ink), StrokeThickness = line, Width = size, Height = size, Stretch = Stretch.None,
        StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, StrokeLineJoin = PenLineJoin.Round,
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
    };

    private SoftButton MedalArrow(int by, string says)
    {
        var arrow = StatsSoftButton(by < 0 ? "Medal:Previous" : "Medal:Next", Strings.Get(says), MedalGlyph(by < 0 ? "M10,3 L5,8 L10,13" : "M6,3 L11,8 L6,13"), 17);
        (arrow.Width, arrow.Height, arrow.VerticalAlignment) = (34, 34, VerticalAlignment.Center);
        arrow.SetResourceReference(BackgroundProperty, "WindowSecondary");
        arrow.SetResourceReference(BorderBrushProperty, "WindowSecondaryRim");
        arrow.BorderThickness = new Thickness(1);
        arrow.ToolTip = TooltipHelper.Wrap(Strings.Get(says));
        arrow.Click += (_, _) => StepMedal(by);
        return arrow;
    }

    private static Button MedalAction(string id, string says, Action click)
    {
        var button = Secondary(says, click, 30);
        button.MinWidth = 0;
        button.Padding = new Thickness(13, 0, 13, 0);
        button.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(button, "Medal:" + id);
        return button;
    }

    /// <summary>"Use as cover", "Your cover", or nothing on a war not won and on another's page.</summary>
    private FrameworkElement? MedalCover(string id, bool? cover, string size)
    {
        if (cover == null) return null;
        FrameworkElement what = cover == true ? MedalWords(Strings.Get("AchvIsCover"), size, "#8C9CB1")
            : MedalAction("Cover", Strings.Get("AchvUseAsCover"), () => _ = ChooseCoverAsync(id));
        what.VerticalAlignment = VerticalAlignment.Center;
        return what;
    }

    private FrameworkElement BuildMedalCard(MedalDetail detail, MedalPage page, bool? cover)
    {
        (_medalStrip, _medalThumb) = (null, null);
        bool won = detail.Tile.State == MedalTileState.Earned;
        var tile = detail.Tile;
        var words = new StackPanel { Margin = new Thickness(24, 18, 24, 16) };
        var medal = Medal.Build(new Medal.Look(tile.Icon, tile.Enamel, won, tile.Metal, tile.Age, tile.State == MedalTileState.Progress ? tile.Progress : -1, tile.Id), MedalBigCoin);
        medal.HorizontalAlignment = HorizontalAlignment.Center;
        words.Children.Add(medal);
        void Line(TextBlock line, double top)
        {
            line.Margin = new Thickness(0, top, 0, 0);
            words.Children.Add(line);
        }
        Line(MedalWords(tile.Name, "DialogHeadlineSize", "#F0F5FB", strong: true, centred: true), 3);
        Line(MedalWords(detail.Kind, "StatsProseSize", detail.Metal switch { "g" => "#F3D995", "s" => "#E6EDF5", "p" => "#BFE6FF", _ => "#E3A271" }, strong: true, centred: true), 4);
        Line(MedalWords(tile.Line, "StatsRowNameSize", "#C3D2E5", centred: true), 8);

        var rows = new StackPanel { Margin = new Thickness(0, 16, 0, 0) };
        words.Children.Add(rows);
        if (detail.Bar is { } bar) rows.Children.Add(BuildMedalBar(bar));
        foreach (var rank in detail.Ranks) rows.Children.Add(BuildMedalRank(rank));

        if (detail.WonOn is { } on)
        {
            Button? see = null;
            // With another player's match, their History: it is the one it is kept in.
            if (detail.MatchId is { } match && page.UserId is { } who && (LinksWork || _eloPreview))
                see = MedalAction("Match", Strings.Get("LinkMatch"), () => SeeMedalMatch(match, who, page.UserName));
            var tick = new Border
            {
                Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = MedalInk("#29E6C06A"), BorderBrush = MedalInk("#80E6C06A"), BorderThickness = new Thickness(1),
                Child = new Viewbox { Width = 11, Height = 11, Child = MedalGlyph("M2.5,7.5 L5.5,10.5 L11.5,3.5", 14, 1.8, "#F3D995") },
            };
            rows.Children.Add(MedalRow("Won", tick, on, "#F3D995", detail.WonIn, see));
        }
        if (detail.Recording is { } note)
        {
            bool needed = note == "AchvRecordingNeeded";
            var mark = RecordingMark.Build(note)!;
            rows.Children.Add(MedalRow("Recording", mark, Strings.Get(needed ? "MedalToRecord" : "MedalWithoutRecording"), "#DCE7F5",
                needed ? Strings.Get("MedalToRecordBody") : null, null));
        }
        if (detail.Painting is { } painting) rows.Children.Add(BuildMedalPaintingRow(detail.Id, painting, cover));

        if (detail.Painting == null || AchievementArt.Of(detail.Id) is not { } art || AchievementPictures.Scene(detail.Id, won, AchievementPictures.FileHeight) is not { } scene)
        {
            return words;
        }

        var ground = Medal.Hex(won ? "#17294A" : "#121F33");
        var strip = new Border { Child = new ScenePicture(scene, art.FocusX, art.FocusY, new CornerRadius(16)), Height = MedalStripHeight, VerticalAlignment = VerticalAlignment.Top };
        _medalStrip = strip;
        var fade = new LinearGradientBrush { StartPoint = new Point(0.5, 0), EndPoint = new Point(0.5, 1) };
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(77, 15, 28, 46), 0));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(31, 15, 28, 46), 0.3));
        fade.GradientStops.Add(new GradientStop(ground, 1));

        var pillWords = MedalWords(Strings.Get("MedalSeePainting"), "StatsNoteSize", "#FFFFFF", strong: true);
        pillWords.Margin = new Thickness(6, 0, 0, 0);
        pillWords.VerticalAlignment = VerticalAlignment.Center;
        var pill = new Border
        {
            MinHeight = 28, CornerRadius = new CornerRadius(14), Padding = new Thickness(9, 3, 11, 3), Margin = new Thickness(10, 10, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Background = MedalInk("#B80A1321"), BorderBrush = MedalInk("#3DFFFFFF"), BorderThickness = new Thickness(1),
            Child = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Children = { new Viewbox { Width = 13, Height = 13, Child = MedalGlyph("M9.5,2.5 L13.5,2.5 L13.5,6.5 M6.5,13.5 L2.5,13.5 L2.5,9.5 M13.5,2.5 L9.3,6.7 M2.5,13.5 L6.7,9.3", 16, 1.8, "#FFFFFF") }, pillWords },
            },
        };
        var over = StatsSoftButton("Medal:Painting", Strings.Get("MedalSeePainting"), new Grid { Children = { pill } }, 16);
        (over.Height, over.VerticalAlignment, over.VerticalContentAlignment) = (MedalStripHeight, VerticalAlignment.Top, VerticalAlignment.Top);
        // The pill is lit and not the whole painting, which is what the button is.
        over.SetResourceReference(StyleProperty, "MedalPaintingStyle");
        var lit = MedalInk("#2F7FE0");
        var plain = pill.Background;
        over.MouseEnter += (_, _) => pill.Background = lit;
        over.MouseLeave += (_, _) => pill.Background = plain;
        over.Click += (_, _) => SeePainting(fromThumb: false);

        return new Grid
        {
            Children =
            {
                strip,
                // One pixel past the picture, so no seam shows at its foot on a scaled screen.
                new Border { Height = MedalStripHeight + 1, VerticalAlignment = VerticalAlignment.Top, CornerRadius = new CornerRadius(16, 16, 0, 0), Background = fade, IsHitTestVisible = false },
                words,
                over,
            },
        };
    }

    private static FrameworkElement BuildMedalBar(MedalBar bar)
    {
        var line = new DockPanel();
        var left = MedalWords(bar.Left, "StatsBodySize", "#8CBCF5", strong: true);
        left.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(left, Dock.Right);
        line.Children.Add(left);
        line.Children.Add(MedalWords(bar.Has, "StatsBodySize", "#DCE7F5", strong: true));
        var track = new Grid { Height = 8, Margin = new Thickness(0, 6, 0, 0) };
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(bar.Share, GridUnitType.Star) });
        track.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1 - bar.Share, GridUnitType.Star) });
        var ground = new Border { CornerRadius = new CornerRadius(4), Background = MedalInk("#1AFFFFFF") };
        Grid.SetColumnSpan(ground, 2);
        track.Children.Add(ground);
        track.Children.Add(new Border { CornerRadius = new CornerRadius(4), Background = MedalInk("#5AA2F5") });
        return new StackPanel { Margin = new Thickness(0, 0, 0, 12), Tag = "MedalRow:Bar", Children = { line, track } };
    }

    private static Border MedalRule(UIElement content, string tag, double height) => new()
    {
        BorderThickness = new Thickness(0, 1, 0, 0), BorderBrush = MedalInk("#14FFFFFF"), MinHeight = height, Child = content, Tag = "MedalRow:" + tag,
    };

    private static FrameworkElement BuildMedalRank(MedalRank rank)
    {
        var line = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var dot = new Ellipse { Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center, Fill = MedalInk(rank.Won ? "#F3D995" : "#2EFFFFFF"), Margin = new Thickness(0, 0, 10, 0) };
        line.Children.Add(dot);
        var when = MedalWords(rank.When, "StatsProseSize", rank.Won ? "#F3D995" : "#8C9CB1");
        when.Margin = new Thickness(10, 0, 0, 0);
        DockPanel.SetDock(when, Dock.Right);
        line.Children.Add(when);
        line.Children.Add(MedalWords(rank.Name, "StatsBodySize", rank.Won ? "#F0F5FB" : "#8C9CB1", strong: true));
        return MedalRule(line, "Rank", 32);
    }

    private static FrameworkElement MedalRow(string tag, FrameworkElement mark, string says, string ink, string? more, FrameworkElement? action)
    {
        var line = new DockPanel();
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin = new Thickness(0, 0, 10, 0);
        line.Children.Add(mark);
        if (action != null)
        {
            action.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(action, Dock.Right);
            line.Children.Add(action);
        }
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 7, 0, 7) };
        words.Children.Add(MedalWords(says, "StatsBodySize", ink, strong: true));
        if (more != null)
        {
            var second = MedalWords(more, "StatsProseSize", "#A8BCD2");
            second.Margin = new Thickness(0, 1, 0, 0);
            words.Children.Add(second);
        }
        line.Children.Add(words);
        return MedalRule(line, tag, 38);
    }

    private FrameworkElement BuildMedalPaintingRow(string id, string credit, bool? cover)
    {
        var line = new DockPanel();
        if (MedalCover(id, cover, "StatsProseSize") is { } action)
        {
            action.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(action, Dock.Right);
            line.Children.Add(action);
        }
        var inside = new DockPanel();
        if (AchievementPictures.Scene(id, true, AchievementPictures.FileHeight) is { } scene)
        {
            var thumb = new Border
            {
                Width = 34, Height = 24, CornerRadius = new CornerRadius(4), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0),
                Background = new ImageBrush(scene) { Stretch = Stretch.UniformToFill },
            };
            RenderOptions.SetBitmapScalingMode(thumb, BitmapScalingMode.HighQuality);
            inside.Children.Add(thumb);
            _medalThumb = thumb;
        }
        var words = MedalWords(credit, "StatsProseSize", "#A8BCD2");
        words.VerticalAlignment = VerticalAlignment.Center;
        inside.Children.Add(words);
        var button = StatsSoftButton("Medal:Credit", $"{Strings.Get("MedalSeePainting")}. {credit}", inside, 6);
        button.SetResourceReference(StyleProperty, "MedalPaintingStyle");
        button.Margin = new Thickness(0, 7, 0, 7);
        button.ToolTip = TooltipHelper.Wrap(Strings.Get("MedalSeePainting"));
        button.MouseEnter += (_, _) => words.Foreground = MedalInk("#E4EBF5");
        button.MouseLeave += (_, _) => words.Foreground = MedalInk("#A8BCD2");
        button.Click += (_, _) => SeePainting(fromThumb: true);
        line.Children.Add(button);
        return MedalRule(line, "Painting", 38);
    }

    /// <summary>The match the medal was won in, in the History of whoever won it, with the way back to the
    /// medals.</summary>
    private void SeeMedalMatch(string match, string userId, string? name)
    {
        CloseMedal(focus: false);
        if (_eloPreview) OpenProfileSection(ProfileSection.History);
        else OpenMatchOf(match, userId, name, saysOlder: true, within: true);
    }

    // ---------------------------------------------------------------- the painting

    private Grid? BuildPaintingLayer(MedalDetail detail, bool? cover)
    {
        if (AchievementArt.Of(detail.Id) is not { } art || detail.Painting is not { } credit
            || AchievementPictures.Scene(detail.Id, true, AchievementPictures.FileHeight) is not { } scene) return null;
        var layer = new Grid { Background = MedalInk("#070D17"), Tag = "MedalPainting:" + detail.Id };
        KeyboardNavigation.SetTabNavigation(layer, KeyboardNavigationMode.Cycle);
        layer.RowDefinitions.Add(new RowDefinition());
        layer.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = 66 });

        _medalWhole = new Image { Source = scene, Stretch = Stretch.Uniform };
        RenderOptions.SetBitmapScalingMode(_medalWhole, BitmapScalingMode.HighQuality);
        AutomationProperties.SetName(_medalWhole, credit);
        var back = new Border { Background = Brushes.Transparent, Padding = new Thickness(64, 44, 64, 14), Child = _medalWhole, Cursor = Cursors.Hand, ToolTip = TooltipHelper.Wrap(Strings.Get("MedalBack")) };
        back.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            LeavePainting();
        };
        layer.Children.Add(back);

        var foot = new DockPanel { Margin = new Thickness(64, 0, 64, 16) };
        var leave = MedalAction("Back", Strings.Get("MedalBack"), LeavePainting);
        leave.Margin = new Thickness(16, 0, 0, 0);
        DockPanel.SetDock(leave, Dock.Right);
        foot.Children.Add(leave);
        if (MedalCover(detail.Id, cover, "StatsBodySize") is { } action)
        {
            action.Margin = new Thickness(16, 0, 0, 0);
            DockPanel.SetDock(action, Dock.Right);
            foot.Children.Add(action);
        }
        var title = MedalWords(credit, "StatsBandSize", "#F0F5FB", strong: true);
        var war = MedalWords($"{detail.Tile.Name} · {art.Years}", "StatsBodySize", "#A8BCD2");
        war.Margin = new Thickness(0, 3, 0, 0);
        foot.Children.Add(new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title, war } });
        Grid.SetRow(foot, 1);
        layer.Children.Add(foot);

        foreach (var (by, side, says) in new[] { (-1, HorizontalAlignment.Left, "MedalPrevious"), (1, HorizontalAlignment.Right, "MedalNext") })
        {
            var arrow = MedalArrow(by, says);
            arrow.HorizontalAlignment = side;
            // A little over the middle: the painting is over its title.
            arrow.Margin = new Thickness(14, 0, 14, 34);
            Grid.SetRowSpan(arrow, 2);
            layer.Children.Add(arrow);
        }
        return layer;
    }

    /// <summary>The painting grows from where it was pressed until it is whole.</summary>
    internal void SeePainting(bool fromThumb)
    {
        if (_medalFlight != null || _medalPainting || _medalOpen is not { } id || AchievementArt.Of(id) == null || MedalHost is not { } host) return;
        var small = PlaceOf(fromThumb ? _medalThumb : _medalStrip, id, fromThumb);
        bool grey = !fromThumb && !MedalIsWon(id);
        _medalPainting = true;
        DrawMedal(entering: false);
        if (_medalPaintingLayer is not { } painting)
        {
            // Its picture could not be read: the medal stays.
            _medalPainting = false;
            return;
        }
        if (!MedalsMove || small is not { } from || WholeOf(host) is not { } whole) return;

        if (_medalLayer != null) _medalLayer.Visibility = Visibility.Visible;
        painting.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, Along(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } });
        _medalWhole!.Visibility = Visibility.Hidden;
        Fly(host, id, grey, from, whole, opening: true, () =>
        {
            if (_medalWhole != null) _medalWhole.Visibility = Visibility.Visible;
            if (_medalLayer != null) _medalLayer.Visibility = Visibility.Hidden;
        });
    }

    /// <summary>Back to the medal of the painting that is being looked at.</summary>
    internal void LeavePainting()
    {
        if (_medalFlight != null || !_medalPainting || _medalOpen is not { } id || MedalHost is not { } host) return;
        void Land()
        {
            _medalPainting = false;
            _medalKey = null;
            DrawMedal(entering: false);
            FocusMedal("Medal:Close");
        }
        if (!MedalsMove || _medalPaintingLayer is not { } painting || WholeOf(host) is not { } whole || PlaceOf(_medalStrip, id, thumb: false) is not { } to)
        {
            Land();
            return;
        }
        _medalLayer!.Visibility = Visibility.Visible;
        _medalWhole!.Visibility = Visibility.Hidden;
        painting.IsHitTestVisible = false;
        painting.BeginAnimation(OpacityProperty, new DoubleAnimation(1, 0, Along(300)) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn } });
        Fly(host, id, !MedalIsWon(id), to, whole, opening: false, Land);
    }

    private TimeSpan Along(double milliseconds) => TimeSpan.FromMilliseconds(milliseconds * _medalFlightTime / PaintingFlight.Milliseconds);

    private void Fly(Grid host, string id, bool grey, PaintingFlight.Place small, Rect whole, bool opening, Action landed)
    {
        PaintingFlight? flight = null;
        flight = new PaintingFlight(AchievementPictures.Scene(id, true, AchievementPictures.FileHeight)!,
            grey ? AchievementPictures.Scene(id, false, AchievementPictures.FileHeight) : null, small, whole, opening, _medalFlightTime, () =>
            {
                // Closed or taken away meanwhile: whatever is there now is not this one's.
                if (!ReferenceEquals(_medalFlight, flight)) return;
                _medalFlight = null;
                host.Children.Remove(flight);
                landed();
                // What the page learnt while it was on its way.
                RefreshMedal();
            });
        _medalFlight = flight;
        host.Children.Add(flight);
    }

    private bool MedalIsWon(string id)
        => _medalPage?.Shown.FirstOrDefault(s => s.Item.Id == id).Item is { } item && ProfileMedalsView.WonAt(item) != null;

    private PaintingFlight.Place? PlaceOf(FrameworkElement? element, string id, bool thumb)
    {
        MedalHost?.UpdateLayout();
        if (element is not { ActualWidth: > 0 } || MedalHost is not { } host || AchievementArt.Of(id) is not { } art
            || AchievementPictures.Scene(id, true, AchievementPictures.FileHeight) is not { } scene) return null;
        var box = element.TransformToAncestor(host).TransformBounds(new Rect(element.RenderSize));
        double aspect = (double)scene.PixelWidth / scene.PixelHeight, shape = element.ActualWidth / element.ActualHeight;
        return new(box, thumb ? ScenePicture.Window(aspect, shape, .5, .5) : ScenePicture.Window(aspect, shape, art.FocusX, art.FocusY), thumb ? 4 : 16);
    }

    private Rect? WholeOf(Grid host)
    {
        host.UpdateLayout();
        if (_medalWhole is not { ActualWidth: > 0, Source: { } picture } whole) return null;
        var box = whole.TransformToAncestor(host).TransformBounds(new Rect(whole.RenderSize));
        return PaintingFlight.Whole(box, picture.Width / picture.Height);
    }
}
