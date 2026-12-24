using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// "Customize" (design 140): the painting behind the name, among those of the wars the player has won, and
/// which badge goes beside their name. A panel of the profile's own window, over a veil that closes it.
///
/// <para>Each half is there only when the server can store it.</para>
/// </summary>
public partial class MultiplayerTab
{
    private bool _customizing;

    /// <summary>What the open panel was drawn from, so a read that changes nothing leaves it alone.</summary>
    private string? _customizeKey;

    /// <summary>The cover being saved, which a standing that lands meanwhile must not undo, and what the
    /// server last confirmed.</summary>
    private string? _pendingCover, _coverConfirmed, _coverShownConfirmed, _coverError;

    private int _coverSeq;

    /// <summary>"Customize" in the bar of the tabs; only its pencil where the bar is narrow.</summary>
    private FrameworkElement? BuildCustomizeButton(ProfileShape shape)
    {
        if (_cachedStanding is not { } standing || (standing.BadgeMode == null && !ProfileCoverView.CanChoose(standing))) return null;
        var pencil = new Path
        {
            Data = Geometry.Parse("M2 12l.7-3L9.5 2.2l2.3 2.3L5 11.3z"), Width = 14, Height = 14, Stretch = Stretch.None,
            StrokeThickness = 1.3, StrokeLineJoin = PenLineJoin.Round, VerticalAlignment = VerticalAlignment.Center,
        };
        pencil.SetResourceReference(Shape.StrokeProperty, "StatsProse");
        var inside = new StackPanel { Orientation = Orientation.Horizontal };
        inside.Children.Add(pencil);
        if (!shape.OneColumn)
            inside.Children.Add(new TextBlock { Text = Strings.Get("MpCustomize"), Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
        var button = new Button { Content = inside, MinWidth = 0, Padding = new Thickness(shape.OneColumn ? 8 : 13, 0, shape.OneColumn ? 8 : 13, 0) };
        button.SetResourceReference(StyleProperty, "WindowSecondaryButton");
        if (shape.OneColumn) button.ToolTip = TooltipHelper.Wrap(Strings.Get("MpCustomize"));
        AutomationProperties.SetName(button, Strings.Get("MpCustomize"));
        AutomationProperties.SetAutomationId(button, "Profile:Customize");
        button.Click += (_, _) =>
        {
            _customizing = true;
            _customizeKey = null;
            RenderProfileTab();
        };
        return button;
    }

    private void CloseCustomize()
    {
        _customizing = false;
        _customizeKey = null;
        _coverError = null;
        if (_profileWindow?.ProfilePopupHost is not { } host) return;
        host.Children.Clear();
        host.Visibility = Visibility.Collapsed;
    }

    /// <summary>Draws the panel over the page it belongs to, or takes it away. Runs inside a render, when the
    /// fields of the page are those of the player it is about.</summary>
    private void RefreshCustomize()
    {
        if (!_customizing || _profileWindow is not { } window) return;
        if (_renderingOtherProfile || _cachedStanding is not { } standing)
        {
            CloseCustomize();
            return;
        }
        string key = string.Join("|", standing.ProfileCover, standing.ProfileCoverShown, string.Join(",", standing.ProfileCoversWon ?? new()),
            standing.BadgeMode, standing.RatingPrivate, _coverError, _badgeModeError, Strings.Culture.Name, TextScale.CurrentFactor,
            window.ActualWidth, window.ActualHeight, _profileSection);
        if (key == _customizeKey) return;
        _customizeKey = key;

        var host = window.ProfilePopupHost;
        string? focused = (Keyboard.FocusedElement as DependencyObject) is { } at ? AutomationProperties.GetAutomationId(at) : null;
        double scrolled = (host.Children.OfType<Border>().LastOrDefault()?.Child as ScrollViewer)?.VerticalOffset ?? 0;
        bool opening = host.Visibility != Visibility.Visible;
        host.Children.Clear();

        var veil = new Border { Background = new SolidColorBrush(Color.FromArgb(0x59, 5, 10, 18)) };
        veil.MouseLeftButtonDown += (_, e) =>
        {
            e.Handled = true;
            CloseCustomize();
        };
        host.Children.Add(veil);

        var content = BuildCustomizePanel(standing);
        content.Measure(new Size(458, double.PositiveInfinity));
        var scroll = new ScrollViewer { Content = content, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        // Under the button that opened it, and higher where the window is too short for that.
        double height = window.ActualHeight > 0 ? window.ActualHeight : window.Height;
        double under = window.ProfileHeroHost.ActualHeight + window.ProfileTabsHost.ActualHeight + 6;
        double top = Math.Min(under, Math.Max(48, height - 16 - 2 - content.DesiredSize.Height));
        var panel = new Border
        {
            Width = 460, MaxHeight = Math.Max(200, height - top - 16), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, top, 24, 0), CornerRadius = new CornerRadius(12), BorderThickness = new Thickness(1), Child = scroll,
        };
        panel.SetResourceReference(Border.BackgroundProperty, "MpPanel");
        panel.SetResourceReference(Border.BorderBrushProperty, "MpRimMedium");
        host.Children.Add(panel);
        host.Visibility = Visibility.Visible;
        KeyboardNavigation.SetTabNavigation(panel, KeyboardNavigationMode.Cycle);
        host.PreviewKeyDown -= CustomizeKeyDown;
        host.PreviewKeyDown += CustomizeKeyDown;

        Dispatcher.BeginInvoke(new Action(() =>
        {
            scroll.ScrollToVerticalOffset(scrolled);
            var target = AllButtons(panel).FirstOrDefault(b => !opening && !string.IsNullOrEmpty(focused) && AutomationProperties.GetAutomationId(b) == focused)
                         ?? (opening ? AllButtons(panel).FirstOrDefault() : null);
            target?.Focus();
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static IEnumerable<ButtonBase> AllButtons(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is ButtonBase button) yield return button;
            foreach (var inner in AllButtons(child)) yield return inner;
        }
    }

    private void CustomizeKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != System.Windows.Input.Key.Escape) return;
        e.Handled = true;
        CloseCustomize();
    }

    internal FrameworkElement BuildCustomizePanel(EloSnapshot standing)
    {
        var stack = new StackPanel { Margin = new Thickness(20, 16, 20, 20) };
        bool covers = ProfileCoverView.CanChoose(standing);
        var close = new Button { Content = new Path { Data = Geometry.Parse("M0,0 L10,10 M10,0 L0,10"), StrokeThickness = 1.4, Width = 10, Height = 10 }, Width = 28, Height = 28 };
        ((Path)close.Content).SetResourceReference(Shape.StrokeProperty, "StatsProse");
        close.SetResourceReference(StyleProperty, "MpBareButton");
        AutomationProperties.SetName(close, Strings.Get("DlgClose"));
        AutomationProperties.SetAutomationId(close, "Profile:CustomizeClose");
        close.Click += (_, _) => CloseCustomize();
        stack.Children.Add(ProfileCardHead(Strings.Get(covers ? "MpCoverTitle" : "MpBadgeBesideName"), null, close));
        if (covers) stack.Children.Add(BuildCoverPicker(standing));
        if (standing.BadgeMode != null && ProfilePageUser() is { } user && BuildBadgeModeCard(user) is FrameworkElement badge)
        {
            if (covers)
            {
                var part = new Border { BorderThickness = new Thickness(0, 1, 0, 0), Margin = new Thickness(0, 16, 0, 0), Padding = new Thickness(0, 14, 0, 0), Child = badge };
                part.SetResourceReference(Border.BorderBrushProperty, "StatsHeadRule");
                stack.Children.Add(part);
            }
            else stack.Children.Add(badge);
        }
        return stack;
    }

    private LobbyUserSummary? ProfilePageUser() => PreviewProfileUser() ?? _session?.CurrentUser;

    // ---------------------------------------------------------------- the cover

    private FrameworkElement BuildCoverPicker(EloSnapshot standing)
    {
        var stack = new StackPanel();
        void Say(string text, string ink, double top)
        {
            var words = StatsProse(text, "StatsProseSize", ink);
            words.Margin = new Thickness(0, top, 0, 0);
            stack.Children.Add(words);
        }
        Say(Strings.Get("MpCoverBody"), "StatsProse", 5);
        if (standing.RatingPrivate == true) Say(Strings.Get("MpCoverPrivate"), "ProfileAmber", 7);

        var all = ProfileCoverView.All(standing);
        var up = all.FirstOrDefault(c => c.Shown);
        // One line of text under the paintings, about the one the pointer is on, or the one that is up.
        var about = StatsProse("", "StatsNoteSize", "StatsSoft");
        void Tell(WarCover? cover)
        {
            bool locked = cover is { Won: false };
            about.Text = cover == null ? Strings.Get("MpCoverNone")
                : locked ? Strings.Format("MpCoverLocked", AchievementsView.NameOf(cover.Id, cover.Id))
                : AchievementArt.CreditOf(cover.Id) ?? "";
            about.SetResourceReference(TextBlock.ForegroundProperty, locked ? "ProfileAmber" : "StatsSoft");
        }

        var grid = new UniformGrid { Columns = 4, Margin = new Thickness(-5, 12, -5, 0) };
        foreach (var cover in all)
        {
            var tile = BuildCoverTile(cover);
            tile.MouseEnter += (_, _) => Tell(cover);
            tile.MouseLeave += (_, _) => Tell(up);
            tile.GotKeyboardFocus += (_, _) => Tell(cover);
            grid.Children.Add(tile);
        }
        stack.Children.Add(grid);
        Tell(up);
        var box = new Border { Child = about, MinHeight = 36, Padding = new Thickness(11, 8, 11, 8), CornerRadius = new CornerRadius(8) };
        box.SetResourceReference(Border.BackgroundProperty, "StatsChipFill");
        stack.Children.Add(box);

        if (standing.ProfileCover == ProfileCoverView.Auto) Say(Strings.Get("MpCoverAutoOn"), "StatsNote", 8);
        else
        {
            var auto = ProfileLink("CoverAuto", Strings.Get("MpCoverAuto"), () => _ = ChooseCoverAsync(ProfileCoverView.Auto));
            auto.HorizontalAlignment = HorizontalAlignment.Left;
            auto.Margin = new Thickness(0, 9, 0, 0);
            stack.Children.Add(auto);
        }
        if (!string.IsNullOrEmpty(_coverError)) Say(_coverError, "MpDestructiveText", 8);
        return stack;
    }

    /// <summary>One painting: ringed while it is up, under a veil with a padlock until its war is won.</summary>
    private Button BuildCoverTile(WarCover cover)
    {
        var picture = new Grid { Height = 56 };
        if (AchievementArt.Of(cover.Id) is { } art && AchievementPictures.Scene(cover.Id, true, 200) is { } scene)
            picture.Children.Add(new ScenePicture(scene, art.FocusX, art.FocusY, new CornerRadius(7)));
        if (!cover.Won)
        {
            picture.Children.Add(new Border { CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(Color.FromArgb(0xBD, 13, 22, 36)) });
            var lockIcon = new Path { Data = Geometry.Parse("M1,6 H11 V13 H1 Z M3,6 V4 A3,3 0 0 1 9,4 V6"), StrokeThickness = 1.4, Width = 12, Height = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            lockIcon.SetResourceReference(Shape.StrokeProperty, "StatsProse");
            picture.Children.Add(lockIcon);
        }
        var ring = new Border { Child = picture, Padding = new Thickness(2), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(11), BorderBrush = Brushes.Transparent };
        if (cover.Shown) ring.SetResourceReference(Border.BorderBrushProperty, "ProfileTabLine");
        string words = AchievementsView.NameOf(cover.Id, cover.Id);
        var name = StatsText(Strings.TryGet("MpCoverName_" + cover.Id, out var brief) ? brief : words, "StatsNoteSize", cover.Shown ? "StatsStrong" : cover.Won ? "StatsFigure" : "StatsNote", cover.Shown ? FontWeights.SemiBold : FontWeights.Normal);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Margin = new Thickness(2, 4, 2, 0);
        var stack = new StackPanel();
        stack.Children.Add(ring);
        stack.Children.Add(name);
        var tile = StatsSoftButton("Profile:Cover:" + cover.Id, words, stack, 9);
        tile.Padding = new Thickness(1, 1, 1, 6);
        tile.Margin = new Thickness(0, 0, 0, 4);
        tile.ToolTip = TooltipHelper.Wrap(words);
        // Not disabled: the pointer on it says which medal unlocks it.
        if (cover.Won) tile.Click += (_, _) => _ = ChooseCoverAsync(cover.Id);
        return tile;
    }

    /// <summary>The cover of a war's medal, from the medal itself: what it does, or that it is up already.</summary>
    private FrameworkElement? BuildCoverLink(string medalId)
    {
        if (_renderingOtherProfile || _cachedStanding is not { } standing || !ProfileCoverView.CanChoose(standing)) return null;
        if (ProfileCoverView.All(standing).FirstOrDefault(c => c.Id == medalId) is not { Won: true } cover) return null;
        if (cover.Shown)
        {
            var up = StatsText(Strings.Get("AchvIsCover"), "StatsNoteSize", "StatsNote", FontWeights.Normal);
            up.HorizontalAlignment = HorizontalAlignment.Center;
            return up;
        }
        var link = ProfileLink("UseCover:" + medalId, Strings.Get("AchvUseAsCover"), () => _ = ChooseCoverAsync(medalId));
        link.HorizontalAlignment = HorizontalAlignment.Center;
        return link;
    }

    /// <summary>
    /// Puts a cover up at once and saves it. A refusal puts back what the server last confirmed and says why;
    /// with several in flight, the last click wins.
    /// </summary>
    private async Task ChooseCoverAsync(string cover)
    {
        if (_eloPreviewProfile is { } sample)
        {
            WearCover(sample.Standing, cover);
            RenderProfileTab();
            return;
        }
        if (_cachedStanding is not { } standing || _session is not { } session) return;
        if (standing.ProfileCover == cover && _pendingCover == null) return;

        if (_pendingCover == null) (_coverConfirmed, _coverShownConfirmed) = (standing.ProfileCover, standing.ProfileCoverShown);
        int seq = ++_coverSeq;
        _coverError = null;
        _pendingCover = cover;
        WearCover(standing, cover);
        RenderProfileTab();
        try
        {
            var saved = await session.Api.SetProfileCoverAsync(cover);
            if (seq != _coverSeq) return;
            _pendingCover = null;
            if (_cachedStanding is { } now)
            {
                now.ProfileCover = saved?.ProfileCover ?? cover;
                now.ProfileCoverShown = saved?.ProfileCoverShown;
            }
            DiagnosticLog.Write($"Profile cover saved: {cover}.");
        }
        catch (Exception ex)
        {
            if (seq != _coverSeq) return;
            _pendingCover = null;
            if (_cachedStanding is { } now) (now.ProfileCover, now.ProfileCoverShown) = (_coverConfirmed, _coverShownConfirmed);
            _coverError = ex is LobbyApiException { Code: "profile_cover_locked" }
                ? Strings.Format("MpCoverLocked", AchievementsView.NameOf(cover, cover)) : Strings.Get("MpCoverFailed");
            DiagnosticLog.Write($"Profile cover NOT saved ({cover}): {ex.GetType().Name}: {ex.Message}");
        }
        if (_profileWindow != null) RenderProfileTab();
    }

    private static void WearCover(EloSnapshot standing, string cover)
    {
        standing.ProfileCover = cover;
        standing.ProfileCoverShown = cover == ProfileCoverView.Auto ? standing.ProfileCoversWon?.FirstOrDefault() : cover;
    }
}
