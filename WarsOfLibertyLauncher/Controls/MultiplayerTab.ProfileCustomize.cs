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
/// "Customize" (designs 140 and 153): the picture behind the name, of any mod or among the paintings of the
/// wars the player has won, and which badge goes beside their name. A panel of the profile's own window, over
/// a veil that closes it.
///
/// <para>Each half is there only when the server can store it.</para>
/// </summary>
public partial class MultiplayerTab
{
    private bool _customizing;

    /// <summary>What the open panel was drawn from, so a read that changes nothing leaves it alone.</summary>
    private string? _customizeKey;

    /// <summary>Which group of covers shows all of them; both start folded every time the panel opens.</summary>
    private bool _coverModsOpen, _coverWarsOpen;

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
        // The two are drawn in the same place, and what closes one closes the other.
        ForgetMedal();
        _customizing = false;
        _customizeKey = null;
        _coverError = null;
        _coverModsOpen = _coverWarsOpen = false;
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
            window.ActualWidth, window.ActualHeight, _profileSection, _coverModsOpen, _coverWarsOpen,
            string.Join(",", CoverMods(standing).Select(m => m.Id + "=" + ModHero(m.Id))));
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

        var wars = ProfileCoverView.All(standing);
        var mods = CoverMods(standing);
        // One line of text under the pictures, about the one the pointer is on, or the one that is up.
        var about = StatsProse("", "StatsNoteSize", "StatsSoft");
        void Tell(string words, bool locked = false)
        {
            about.Text = words;
            about.SetResourceReference(TextBlock.ForegroundProperty, locked ? "ProfileAmber" : "StatsSoft");
        }
        void TellWar(WarCover cover) => Tell(cover.Won ? AchievementArt.CreditOf(cover.Id) ?? ""
            : Strings.Format("MpCoverLocked", AchievementsView.NameOf(cover.Id, cover.Id)), locked: !cover.Won);
        void TellUp()
        {
            if (wars.FirstOrDefault(c => c.Shown) is { } war) TellWar(war);
            else Tell(Strings.Format("MpCoverOfMod", ModName(mods.FirstOrDefault(m => m.Shown)?.Id ?? ModRegistry.WolId)));
        }

        void Group<T>(string title, FrameworkElement note, IReadOnlyList<T> all, Func<T, bool> up, bool open, string seeAll, string linkId, double top,
            Action turn, Func<T, Button> tile, Action<T> tell) where T : class
        {
            Button? link = all.Count <= CoversFolded ? null
                : ProfileLink(linkId, open ? Strings.Get("MpCoverSeeLess") : Strings.Format(seeAll, all.Count), turn);
            var head = new Grid { Margin = new Thickness(0, top, 0, 7) };
            foreach (var width in new[] { GridLength.Auto, new GridLength(1, GridUnitType.Star), GridLength.Auto })
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            head.Children.Add(StatsText(Strings.Get(title), "StatsBodySize", "StatsFigure", FontWeights.SemiBold));
            note.Margin = new Thickness(8, 0, 10, 0);
            head.Children.Add(WithColumn(note, 1));
            if (link != null) head.Children.Add(WithColumn(link, 2));
            stack.Children.Add(head);
            var grid = new UniformGrid { Columns = CoversFolded, Margin = new Thickness(-5, 0, -5, 0) };
            foreach (var one in ProfileCoverView.Folded(all, up, CoversFolded, open))
            {
                var button = tile(one);
                button.MouseEnter += (_, _) => tell(one);
                button.MouseLeave += (_, _) => TellUp();
                button.GotKeyboardFocus += (_, _) => tell(one);
                grid.Children.Add(button);
            }
            stack.Children.Add(grid);
        }
        if (mods.Count > 0)
        {
            var free = StatsText(Strings.Get("MpCoverModsNote"), "StatsNoteSize", "StatsNote", FontWeights.Normal);
            free.TextTrimming = TextTrimming.CharacterEllipsis;
            Group("MpCoverMods", free, mods, m => m.Shown, _coverModsOpen, "MpCoverSeeMods", "CoverMods", 12,
                () => { _coverModsOpen = !_coverModsOpen; RenderProfileTab(); }, BuildModTile,
                m => Tell(Strings.Format("MpCoverOfModFree", ModName(m.Id))));
        }
        Group("MpCoverWars", StatsMono(wars.Count(c => c.Won) + "/" + wars.Count, "StatsNoteSize", "StatsNote", FontWeights.Normal),
            wars, c => c.Shown, _coverWarsOpen, "MpCoverSeeWars", "CoverWars", mods.Count > 0 ? 8 : 12,
            () => { _coverWarsOpen = !_coverWarsOpen; RenderProfileTab(); }, BuildCoverTile, TellWar);
        TellUp();
        var box = new Border { Child = about, MinHeight = 36, Padding = new Thickness(11, 8, 11, 8), CornerRadius = new CornerRadius(8) };
        box.SetResourceReference(Border.BackgroundProperty, "StatsChipFill");
        stack.Children.Add(box);

        if (standing.ProfileCover == ProfileCoverView.Auto) Say(Strings.Get(wars.Any(c => c.Won) ? "MpCoverAutoOn" : "MpCoverAutoNone"), "StatsNote", 8);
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

    /// <summary>How many covers of each group are shown while it is folded: a row.</summary>
    private const int CoversFolded = 4;

    /// <summary>The mods whose picture can be a cover, or none with a server that would refuse them. A mod is
    /// here by being in the catalog with a picture: nothing is listed by name.</summary>
    private static IReadOnlyList<ModCover> CoverMods(EloSnapshot standing)
        => !ProfileCoverView.CanChooseMods(standing) ? Array.Empty<ModCover>()
            : ProfileCoverView.Mods(standing, ModRegistry.All.Where(m => ModHero(m.Id) != null).Select(m => (m.Id, m.DisplayName)), ModRegistry.WolId);

    private static string ModName(string id) => ModRegistry.KnownDisplayName(id) ?? id;

    /// <summary>One mod's picture, ringed while it is up.</summary>
    private Button BuildModTile(ModCover cover)
        => BuildCoverButton(ProfileCoverView.ModPrefix + cover.Id, ModScene(cover.Id, 240, new CornerRadius(7)), cover.Name, ModName(cover.Id), won: true, cover.Shown);

    /// <summary>One painting: ringed while it is up, under a veil with a padlock until its war is won.</summary>
    private Button BuildCoverTile(WarCover cover)
    {
        string words = AchievementsView.NameOf(cover.Id, cover.Id);
        var painting = AchievementArt.Of(cover.Id) is { } art && AchievementPictures.Scene(cover.Id, true, 200) is { } scene
            ? new ScenePicture(scene, art.FocusX, art.FocusY, new CornerRadius(7)) : null;
        return BuildCoverButton(cover.Id, painting, Strings.TryGet("MpCoverName_" + cover.Id, out var brief) ? brief : words, words, cover.Won, cover.Shown);
    }

    private Button BuildCoverButton(string cover, ScenePicture? scene, string brief, string words, bool won, bool shown)
    {
        var picture = new Grid { Height = 56 };
        // Under the picture, for one that has not come yet.
        var blank = new Border { CornerRadius = new CornerRadius(7) };
        blank.SetResourceReference(Border.BackgroundProperty, "StatsChipFill");
        picture.Children.Add(blank);
        if (scene != null) picture.Children.Add(scene);
        if (!won)
        {
            picture.Children.Add(new Border { CornerRadius = new CornerRadius(7), Background = new SolidColorBrush(Color.FromArgb(0xBD, 13, 22, 36)) });
            var lockIcon = new Path { Data = Geometry.Parse("M1,6 H11 V13 H1 Z M3,6 V4 A3,3 0 0 1 9,4 V6"), StrokeThickness = 1.4, Width = 12, Height = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            lockIcon.SetResourceReference(Shape.StrokeProperty, "StatsProse");
            picture.Children.Add(lockIcon);
        }
        var ring = new Border { Child = picture, Padding = new Thickness(2), BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(11), BorderBrush = Brushes.Transparent };
        if (shown) ring.SetResourceReference(Border.BorderBrushProperty, "ProfileTabLine");
        var name = StatsText(brief, "StatsNoteSize", shown ? "StatsStrong" : won ? "StatsFigure" : "StatsNote", shown ? FontWeights.SemiBold : FontWeights.Normal);
        name.TextTrimming = TextTrimming.CharacterEllipsis;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        name.Margin = new Thickness(2, 4, 2, 0);
        var stack = new StackPanel();
        stack.Children.Add(ring);
        stack.Children.Add(name);
        var tile = StatsSoftButton("Profile:Cover:" + cover, words, stack, 9);
        tile.Padding = new Thickness(1, 1, 1, 6);
        tile.Margin = new Thickness(0, 0, 0, 4);
        tile.ToolTip = TooltipHelper.Wrap(words);
        // Not disabled: the pointer on it says which medal unlocks it.
        if (won) tile.Click += (_, _) => _ = ChooseCoverAsync(cover);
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
