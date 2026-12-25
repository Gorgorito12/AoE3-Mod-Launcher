using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The Clasificación with its rank badges (docs/design/design_insignias_rango 45a, and rating v3's design
/// handoff 55a). What can go wrong silently is a row that does not line up with the header: a
/// wrapper that narrows its rows by a pixel misaligns every column, and nothing throws.
/// </summary>
// Serialised with the other WPF tests: RankBadge.AnimationsOverride is a STATIC, and tests
// that set it true and false in parallel read each other's value.
[Collection("wpf-and-language")]
public class RankingBadgesLayoutTests
{
    /// <summary>
    /// THE ONE THAT MATTERS. The header and every row — ranked and placement — start at the same X
    /// and have the same fixed column widths. That is what RankingTableLayout exists for.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_EveryRowLinesUpWithTheHeader()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RenderedRanking();
            var header = (Grid)((Border)tab.RankingHeaderHost.Children[0]).Child;
            var rows = RowGrids(tab.RankingBody).ToList();
            // Twelve ranked less the three on the podium: the players being placed are tiles in a
            // grid of their own since design 107, under no column.
            Assert.True(rows.Count >= 9);

            var headerX = header.TranslatePoint(new Point(0, 0), tab.RankingHeaderHost).X;
            var specs = RankingTableLayout.All;
            foreach (var row in rows)
            {
                Assert.Equal(headerX, row.TranslatePoint(new Point(0, 0), tab.RankingHeaderHost).X, 1);
                // Every column of the table and a gap column between each two (design 59's gap).
                Assert.Equal(2 * specs.Count - 1, row.ColumnDefinitions.Count);
                Assert.Equal(header.ColumnDefinitions.Count, row.ColumnDefinitions.Count);
                // EVERY column, the flexible ones and the gaps included, and the right edge with
                // them. Comparing only the fixed widths and the left edge passed over a header that
                // sat 8 px to the right of its figures: the rows live inside the ScrollViewer,
                // which keeps a gutter (and its bar) the header outside it does not.
                for (var c = 0; c < row.ColumnDefinitions.Count; c++)
                    Assert.Equal(header.ColumnDefinitions[c].ActualWidth, row.ColumnDefinitions[c].ActualWidth, 1);
                Assert.Equal(header.ActualWidth, row.ActualWidth, 1);
            }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// Design 93: the table starts at the fourth place (the first three are the podium), in the
    /// server's order; the placement rows come AFTER every ranked row, in the same table, each with
    /// the Discovery badge and no place.
    /// </summary>
    [Fact]
    public void PlacementRowsFollowTheRankedOnes_WithTheDiscoveryBadge()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RenderedRanking();
            var children = tab.RankingBody.Children.OfType<FrameworkElement>().ToList();
            var lastRanked = children.FindLastIndex(c => c.Tag is Models.Multiplayer.LeaderboardRow);
            var tiles = children.FindIndex(c => Equals(c.Tag, MultiplayerTab.PlacementTilesTag));
            Assert.True(lastRanked >= 0 && tiles > lastRanked);
            Assert.Equal(
                StatsDemoData.Community().Leaderboard.Skip(RankingGroups.PodiumPlaces).Select(r => r.Rank),
                children.Select(c => c.Tag).OfType<Models.Multiplayer.LeaderboardRow>().Select(r => r.Rank));
            // Design 107: blue tiles, each a player being placed - the heading above them carries
            // the Discovery shield, the tile itself no place and no badge.
            var grid = (Panel)children[tiles];
            Assert.NotEmpty(grid.Children);
            foreach (var tile in grid.Children.OfType<Border>())
            {
                Assert.IsType<Models.Multiplayer.PlacementRow>(tile.Tag);
                Assert.Null(BadgeOf((Grid)((Grid)tile.Child).Children[1]));
            }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The badge follows the ELO of the row. Rating v3 draws the rows plain,
    /// as the handoff does: no age banner behind the full table (the strip keeps its own).
    /// </summary>
    [Fact]
    public void EachRankedRowWearsTheBadgeOfItsElo()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RenderedRanking();
            var rows = tab.RankingBody.Children.OfType<Border>()
                .Where(b => b.Tag is Models.Multiplayer.LeaderboardRow).ToList();
            var ladder = StatsDemoData.Community().Leaderboard.Count;
            Assert.Equal(ladder - RankingGroups.PodiumPlaces, rows.Count);
            for (var i = 0; i < rows.Count; i++)
            {
                var elo = ((Models.Multiplayer.LeaderboardRow)rows[i].Tag).Rating;
                Assert.Equal(RankAges.ForElo(elo), (RankAge)BadgeOf((Grid)rows[i].Child)!.Tag);
                Assert.DoesNotContain(Walk(rows[i]).OfType<FrameworkElement>(), e => Equals(e.Tag, "RankBanner"));
            }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// 45e/47a/61, the community block's ranking card. Every row is the same fixed height with its
    /// banner; the place is written first, in a column two digits wide, and badges of two sizes hang
    /// from a face of FIXED width, so the face and the name start at the same x on every row; the player's face is back (61 had dropped it; the maintainer asked
    /// for it as in the full table) at a size that never makes the row taller; and nothing on the
    /// way up from a badge clips — only the Sovereign's light does, and only itself. The banner's
    /// edge is the age's own glow colour, never the white bar.
    /// </summary>
    [Fact]
    public void THE_STRIP_ONE_BannerRowsKeepTheirHeightTheirFaceAndTheirHalo()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            RankBadge.AnimationsOverride = true;
            try
            {
                var tab = new MultiplayerTab();
                var stats = StatsDemoData.Community();
                typeof(MultiplayerTab).GetField("_communityStats", BindingFlags.Instance | BindingFlags.NonPublic)!
                    .SetValue(tab, stats);
                var build = typeof(MultiplayerTab).GetMethod("BuildStripLeaderboardRow", BindingFlags.Instance | BindingFlags.NonPublic)!;

                var host = new StackPanel { Width = 300 };
                foreach (var row in stats.Leaderboard.Take(5))
                    host.Children.Add((UIElement)build.Invoke(tab, new object[] { row, false })!);
                host.Measure(new Size(300, double.PositiveInfinity));
                host.Arrange(new Rect(0, 0, 300, host.DesiredSize.Height));
                host.UpdateLayout();

                double? avatarX = null, nameX = null;
                var avatarSize = RoomsActivityLayout.Fluid(0).RankAvatarSize;
                for (var i = 0; i < host.Children.Count; i++)
                {
                    var layers = (Grid)host.Children[i];
                    Assert.Equal(MultiplayerTab.StripRowHeight, layers.ActualHeight, 1);

                    var content = layers.Children.OfType<Grid>().Last();
                    Assert.Equal(4, content.ColumnDefinitions.Count);   // place, face with its badge, name, rating
                    var place = Assert.Single(Walk(content).OfType<TextBlock>(), e => Equals(e.Tag, MultiplayerTab.StripPlaceTag));
                    Assert.Equal(0, Grid.GetColumn(place));
                    Assert.Equal(stats.Leaderboard[i].Rank.ToString(), place.Text);
                    Assert.Equal(MultiplayerTab.StripPlaceWidth(place.FontSize), place.ActualWidth, 1);
                    var words = content.Children.OfType<TextBlock>().Single(e => Grid.GetColumn(e) == 2);
                    var wordsX = words.TranslatePoint(new Point(0, 0), content).X;
                    nameX ??= wordsX;
                    Assert.Equal(nameX.Value, wordsX, 1);

                    // One face per row, the table's own (same Tag), at the page's size, starting at
                    // the same x on every row, with the badge on its edge.
                    var face = Assert.Single(Walk(content).OfType<FrameworkElement>(),
                        e => Equals(e.Tag, MultiplayerTab.RankingAvatarTag));
                    Assert.Equal(1, Grid.GetColumn((UIElement)face.Parent));
                    Assert.Equal(avatarSize, face.ActualWidth, 1);
                    Assert.Equal(avatarSize, face.ActualHeight, 1);
                    var faceX = face.TranslatePoint(new Point(0, 0), content).X;
                    avatarX ??= faceX;
                    Assert.Equal(avatarX.Value, faceX, 1);

                    var age = RankAges.ForElo(stats.Leaderboard[i].Rating);
                    var badge = Assert.Single(Walk(content).OfType<FrameworkElement>(), e => e.Tag is RankAge);
                    Assert.Equal(age, badge.Tag);
                    // The age's mark in the shield, the place written before it.
                    var mark = Walk(badge).OfType<TextBlock>().SingleOrDefault(e => Equals(e.Tag, RankBadge.Layer.Numeral));
                    Assert.Equal(RankGuideCard.NumeralOf(age), mark?.Text);
                    Assert.True(place.TranslatePoint(new Point(place.ActualWidth, 0), content).X
                                <= badge.TranslatePoint(new Point(0, 0), content).X + 0.5, "the place runs into the badge");

                    // Nothing between the badge and the row clips.
                    for (DependencyObject? d = badge; d != null && !ReferenceEquals(d, host); d = LogicalTreeHelper.GetParent(d))
                        Assert.False(d is UIElement { ClipToBounds: true }, $"{d.GetType().Name} clips the badge.");

                    var all = Walk(layers).OfType<FrameworkElement>().ToList();
                    Assert.DoesNotContain(all, e => Equals(e.Tag, "RankFirstAccent"));
                    var edge = (System.Windows.Shapes.Rectangle)all.Single(e => Equals(e.Tag, "RankBannerEdge"));
                    var glow = ((SolidColorBrush)Application.Current.FindResource($"RankGlow{age}")).Color;
                    Assert.Equal(glow, ((SolidColorBrush)edge.Fill).Color);

                    var lights = all.Where(e => Equals(e.Tag, "RankBannerLight")).ToList();
                    Assert.Equal(age == RankAge.Sovereign ? 1 : 0, lights.Count);
                    foreach (var light in lights) Assert.True(light.ClipToBounds);
                    // The light is the ONLY layer allowed to clip.
                    Assert.Equal(lights.Count, all.Count(e => e.ClipToBounds));
                }
            }
            finally { RankBadge.AnimationsOverride = null; }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// The Sovereign's light fades out WITH its banner: the light layer carries an opacity mask
    /// that is fully transparent by the time the colour is, so it never reaches the banner's end
    /// and cannot stop in a hard vertical line (reported on screen as "a long rectangle"). The
    /// stripe itself is a bell, not a three-stop triangle.
    /// </summary>
    [Fact]
    public void TheLightFadesOutWithItsBannerAndHasNoHardEdge()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            RankBadge.AnimationsOverride = true;
            try
            {
                var banner = RankBadge.BuildRowBanner(RankAge.Sovereign);
                var light = (Border)Walk(banner).OfType<FrameworkElement>().Single(e => Equals(e.Tag, "RankBannerLight"));
                var mask = Assert.IsType<LinearGradientBrush>(light.OpacityMask);
                var last = mask.GradientStops.OrderBy(g => g.Offset).Last();
                Assert.Equal(0, last.Color.A);
                Assert.True(last.Offset <= RankBadge.BannerFadeEnd);

                var stripe = (System.Windows.Shapes.Rectangle)light.Child;
                Assert.True(((LinearGradientBrush)stripe.Fill).GradientStops.Count > 4);
            }
            finally { RankBadge.AnimationsOverride = null; }
        });
        Assert.Null(error);
    }

    /// <summary>With the system's animations off, the Sovereign's banner keeps its colour and
    /// carries no light at all.</summary>
    [Fact]
    public void WithAnimationsOffTheBannerHasNoLight()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            RankBadge.AnimationsOverride = false;
            try
            {
                var banner = RankBadge.BuildRowBanner(RankAge.Sovereign);
                var all = Walk(banner).OfType<FrameworkElement>().ToList();
                Assert.Contains(all, e => Equals(e.Tag, "RankBannerFill"));
                Assert.DoesNotContain(all, e => Equals(e.Tag, "RankBannerLight"));
                Assert.Empty(Walk(RankBadge.BuildRowBanner(RankAge.Discovery)).OfType<Border>());
            }
            finally { RankBadge.AnimationsOverride = null; }
        });
        Assert.Null(error);
    }

    // ── helpers ──

    /// <summary>
    /// A row under the podium lights its badge while the pointer is on it, and only then: the still
    /// badge, with its halo, is swapped for a moving one on entering and put back on leaving. With
    /// Windows' animations off nothing is swapped.
    /// </summary>
    [Fact]
    public void ARowLightsItsBadgeWhileThePointerIsOnIt()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            RankBadge.AnimationsOverride = true;
            try
            {
                var tab = RenderedRanking();
                var plate = tab.RankingBody.Children.OfType<Border>()
                    .First(b => b.Tag is Models.Multiplayer.LeaderboardRow { Rank: > RankBadge.AnimatedTopPlaces });
                var slot = (Border)Walk(plate).OfType<FrameworkElement>()
                    .First(e => Equals(e.Tag, MultiplayerTab.RankingBadgeSlotTag));
                var still = (FrameworkElement)slot.Child;
                Assert.Equal(0, RankBadge.AnimationCount(still));
                // The row's badge stands out from a row of its own colour: a glow that rises with
                // its age (embers lit from Imperial up), over the brighter picture.
                var age = (RankAge)still.Tag;
                var layers = Walk(still).OfType<FrameworkElement>().ToList();
                var halo = layers.Single(e => Equals(e.Tag, RankBadge.Layer.Halo));
                Assert.Equal(RankBadgeTiming.HaloOf(age).Opacity, halo.Opacity);
                Assert.Equal(RankBadgeTiming.HaloOf(age).Heat > 0, layers.Any(e => Equals(e.Tag, RankBadge.Layer.Heat)));
                var art = (Image)layers.Single(e => Equals(e.Tag, RankBadge.Layer.Art));
                Assert.Same(RankBadgeImages.Vivid(age, still.Width).Source, art.Source);

                plate.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
                var lit = (FrameworkElement)slot.Child;
                Assert.NotSame(still, lit);
                Assert.True(RankBadge.AnimationCount(lit) > 0);
                Assert.Equal(still.Tag, lit.Tag);

                plate.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseLeaveEvent });
                Assert.Same(still, slot.Child);

                RankBadge.AnimationsOverride = false;
                plate.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, 0) { RoutedEvent = UIElement.MouseEnterEvent });
                Assert.Same(still, slot.Child);
            }
            finally { RankBadge.AnimationsOverride = null; }
        });
        Assert.Null(error);
    }

    /// <summary>
    /// No badge carries its place (the maintainer, 2026-12-22), which on the Ranking page is written
    /// beside it (the table's # column, the podium's big figure, "#6"): it carries its age's mark, I
    /// to V or a star, as the rank guide does. And the podium's is sized to its picture
    /// (the maintainer, 2026-12-22: at 20 px it was lost on a 64-px picture).
    /// </summary>
    [Fact]
    public void TheRankingPageBadgesCarryTheirAgesMark_AndThePodiumsIsSizedToItsPicture()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            var tab = RenderedRanking();
            bool IsBadge(FrameworkElement e) => e.Tag is RankAge;
            var badges = Walk(tab.RankingBody).Concat(Walk(tab.RankingPodiumHost)).Concat(Walk(tab.RankingYouHost))
                .OfType<FrameworkElement>().Where(IsBadge).ToList();
            Assert.True(badges.Count >= 12);
            foreach (var badge in badges)
            {
                var mark = Assert.Single(Walk(badge).OfType<TextBlock>(), e => Equals(e.Tag, RankBadge.Layer.Numeral));
                Assert.Equal(RankGuideCard.NumeralOf((RankAge)badge.Tag), mark.Text);
            }

            var fluid = (RankingPodiumFluid)typeof(MultiplayerTab)
                .GetField("_podiumFluid", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(tab)!;
            var podium = Walk(tab.RankingPodiumHost).OfType<FrameworkElement>().Where(IsBadge).ToList();
            Assert.Equal(3, podium.Count);
            foreach (var badge in podium) Assert.Equal(fluid.BadgeWidth, badge.Width);
            Assert.Equal(27, RankingPodiumFluid.For(0).BadgeWidth);
            Assert.Equal(48, RankingPodiumFluid.For(2700).BadgeWidth);
        });
        Assert.Null(error);
    }

    /// <summary>
    /// THE ONE THAT MATTERS for the marks. A badge built from a <see cref="ShownBadge"/>, as every
    /// screen builds one (rooms, room, chat, players panel, profile, result card, account block),
    /// carries its age's mark and never the place, on both ladders and at every place: a "12" in
    /// the shield is what the maintainer asked to be gone.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_NoBadgeCarriesItsPlace()
    {
        var error = DialogXamlTests.RunOnStaThread(() =>
        {
            // The rooms list, the room, the chat and the players panel build theirs from an age and a
            // place, through one helper.
            var tab = new MultiplayerTab();
            var outside = typeof(MultiplayerTab).GetMethod("BuildRankBadgeFor", BindingFlags.Instance | BindingFlags.NonPublic)!;
            foreach (var age in System.Enum.GetValues<RankAge>())
            {
                var badge = (FrameworkElement)outside.Invoke(tab, new object[] { age, 12, 20.0, "marks", false })!;
                var mark = Walk(badge).OfType<TextBlock>().SingleOrDefault(e => Equals(e.Tag, RankBadge.Layer.Numeral));
                Assert.Equal(RankGuideCard.NumeralOf(age), mark?.Text);
            }

            foreach (var age in System.Enum.GetValues<RankAge>())
            foreach (var kind in new[] { BadgeKind.Solo, BadgeKind.Team })
            foreach (var place in new[] { 0, 1, 7, 12 })
            {
                var badge = RankBadge.BuildFor(new ShownBadge(kind, age, place, null, 0), 30, "marks", animated: false);
                var marks = Walk(badge).OfType<TextBlock>().Where(e => Equals(e.Tag, RankBadge.Layer.Numeral)).ToList();
                var expected = RankGuideCard.NumeralOf(age);
                if (expected == null) Assert.Empty(marks);
                else Assert.All(marks, m => Assert.Equal(expected, m.Text));
                Assert.DoesNotContain(marks, m => m.Text == place.ToString());
            }
        });
        Assert.Null(error);
    }

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in Walk(child)) yield return d;
    }

    private static MultiplayerTab RenderedRanking()
    {
        var tab = new MultiplayerTab();
        typeof(MultiplayerTab)
            .GetField("_communityStats", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(tab, StatsDemoData.Community());
        typeof(MultiplayerTab)
            .GetMethod("RenderRanking", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(tab, null);

        // The ranking's own container: measured directly, so it does not matter which
        // subtab happens to be showing.
        var host = (FrameworkElement)VisualTreeHelper.GetParent(tab.RankingHeaderHost)
                   ?? (FrameworkElement)tab.RankingHeaderHost.Parent;
        host.Measure(new Size(1100, 700));
        host.Arrange(new Rect(0, 0, 1100, 700));
        host.UpdateLayout();
        return tab;
    }

    /// <summary>The Grid of every ranked and placement row under <paramref name="root"/>, in order.</summary>
    private static IEnumerable<Grid> RowGrids(Panel root)
    {
        foreach (UIElement child in root.Children)
            if (child is Border { Child: Grid g } b && b.Tag is Models.Multiplayer.LeaderboardRow)
                yield return g;
    }

    private static FrameworkElement? BadgeOf(Grid row)
        => Walk(row).OfType<FrameworkElement>().FirstOrDefault(e => e.Tag is RankAge);
}
