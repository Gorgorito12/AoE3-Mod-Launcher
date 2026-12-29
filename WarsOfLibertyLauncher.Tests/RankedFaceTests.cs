using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Controls;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// The photo with the rank badge mounted on its edge (<see cref="RankedFace"/>), the one way a badge
/// stands beside a photo in the whole launcher since 2026-12-24.
/// </summary>
[Collection("wpf-and-language")]
public class RankedFaceTests
{
    /// <summary>Photo, badge and gap to the name of every place that has one.</summary>
    public static IEnumerable<object[]> Places() => new[]
    {
        (24d, 16d, 7d), (20, 16, 7), (32, 24, 11), (28, 22, 7), (22, 20, 6), (26, 20, 7), (24, 20, 7), (22, 16, 8), (22, 18, 8),
        (36, 24, 10), (46, 34, 13), (24, 16, 8), (34, 28, 10), (40, 30, 10), (34, 16, 12), (53, 20, 12), (44, 20, 12), (32, 26, 10),
        (32, 21, 10), (18, 15, 6), (20, 17, 8), (30, 20, 10), (30, 26, 11), (17, 17, 6), (44, 19, 10), (38, 19, 12), (26, 18, 10), (26, 16, 10),
    }.Select(p => new object[] { p.Item1, p.Item2, p.Item3 });

    [Theory]
    [MemberData(nameof(Places))]
    public void TheBadgeLeavesTheFaceWholeAndTouchesNeitherTheNameNorTheDot(double size, double badgeWidth, double gap) => OnSta(() =>
    {
        foreach (var scale in new[] { 1, 1.25, 1.5 })
        foreach (var kind in new[] { BadgeKind.Solo, BadgeKind.Team })
        foreach (var mirrored in new[] { false, true })
        foreach (var age in Enum.GetValues<RankAge>())
        {
            var what = $"{size}/{badgeWidth} {kind} {age} mirrored={mirrored} x{scale}";
            var shown = new ShownBadge(kind, age, 5, age, 5);
            var photo = new Border { Width = size, Height = size, Background = Brushes.SteelBlue, CornerRadius = new CornerRadius(size / 2) };
            var dot = new Ellipse { Width = Math.Round(size / 3), Height = Math.Round(size / 3), Fill = Brushes.Green };
            // In the frame a list keeps it in, which is what clipped it once.
            var worn = RankBadge.BuildFor(shown, badgeWidth, "test", animated: false, halo: true);
            var badge = new RankBadge.Slot { Child = worn, Width = worn.Width, Height = worn.Height };
            var face = RankedFace.Build(photo, size, badge, badgeWidth, mirrored: mirrored, dot: dot);
            var space = RankedFace.GapAfter(shown, badgeWidth, gap);
            var name = new TextBlock { Text = "Nombre", Margin = mirrored ? new Thickness(0, 0, space, 0) : new Thickness(space, 0, 0, 0) };
            var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Left };
            line.Children.Add(mirrored ? name : face);
            line.Children.Add(mirrored ? face : name);
            var host = new Grid { UseLayoutRounding = true };
            host.Children.Add(line);
            ScaledLayout.Lay(host, scale, 600, 200);

            Rect Of(FrameworkElement e) => new(e.TranslatePoint(new Point(0, 0), host), new Size(e.ActualWidth, e.ActualHeight));
            Rect p = Of(photo), b = Of(badge), d = Of(dot), n = Of(name);
            // The front shield is the right part of a badge; the back one of a team is at its left.
            var front = new Rect(b.Right - badgeWidth, b.Y, badgeWidth, b.Height);
            double px = 1 / scale, on = mirrored ? front.Right - p.Left : p.Right - front.Left;
            // A third of it, or the fifth of the photo that leaves its letter whole. Up to one pixel less
            // from the face's whole width, and the rounding of each of the two edges.
            var wanted = Math.Min(badgeWidth / 3, size * 0.22);
            if (kind == BadgeKind.Team && !mirrored)
            {
                // The two shields of a team badge leave the letter whole too: the front one gives way.
                Assert.True(p.Right - b.Left <= size * 0.32 + 2 * px, $"{what}: {p.Right - b.Left} of the photo");
                wanted = Math.Min(wanted, Math.Max(0, size * 0.32 - (b.Width - badgeWidth)));
            }
            Assert.InRange(on, wanted - 1 - 2 * px, wanted + 2 * px);

            // Under the middle of the photo, and never on the dot.
            Assert.InRange(b.Y + b.Height / 2 - (p.Y + p.Height / 2), RankedFace.Drop(size) - 1 - px, RankedFace.Drop(size) + 1 + px);
            Assert.False(Rect.Inflate(front, -px, -px).IntersectsWith(d), $"{what}: badge on the dot");

            // Whatever sticks out of the shield stays off the name.
            var o = RankBadgeArt.Overhang(age, badgeWidth);
            var free = mirrored ? b.Left - n.Right : n.Left - b.Right;
            Assert.True(free >= (mirrored ? o.Left : o.Right) + RankBadgeArt.ClearOfText - 1 - px, $"{what}: {free} to the name");

            // It grows neither the row nor anything's clip.
            Assert.InRange(face.ActualHeight, size - px, size + px);
            for (DependencyObject? e = worn; e is FrameworkElement f && !ReferenceEquals(f, line); e = LogicalTreeHelper.GetParent(e))
                Assert.True(LayoutInformation.GetLayoutClip(f) == null && !f.ClipToBounds, $"{what}: {f.GetType().Name} clips");
        }
    });

    /// <summary>The photo opens the profile and the badge the guide of ranks, as when they stood apart: each
    /// answers where it is seen, and the badge's own room takes nothing from the rest of the photo.</summary>
    [Theory]
    [MemberData(nameof(Places))]
    public void ThePhotoAndTheBadgeAnswerEachItsOwnClick(double size, double badgeWidth, double gap) => OnSta(() =>
    {
        Assert.True(gap > 0);
        foreach (var kind in new[] { BadgeKind.Solo, BadgeKind.Team })
        foreach (var mirrored in new[] { false, true })
        foreach (var age in new[] { RankAge.Fortress, RankAge.Sovereign })
        {
            var what = $"{size}/{badgeWidth} {kind} {age} mirrored={mirrored}";
            var photo = new Border { Width = size, Height = size, Background = Brushes.SteelBlue, CornerRadius = new CornerRadius(size / 2) };
            var badge = RankBadge.BuildFor(new ShownBadge(kind, age, 5, age, 5), badgeWidth, "test", animated: false, halo: true);
            var slot = new RankBadge.Slot { Child = badge, Width = badge.Width, Height = badge.Height, Background = Brushes.Transparent };
            var face = RankedFace.Build(photo, size, slot, badgeWidth, mirrored: mirrored);
            var host = new Canvas();
            host.Children.Add(face);
            Canvas.SetLeft(face, 60);
            Canvas.SetTop(face, 60);
            ScaledLayout.Lay(host, 1, 300, 200);

            FrameworkElement? At(FrameworkElement e, double x, double y)
            {
                // As the pointer asks, by hand: InputHitTest finds nothing without a window.
                DependencyObject? hit = null;
                VisualTreeHelper.HitTest(host,
                    v => v is UIElement { IsHitTestVisible: false } ? HitTestFilterBehavior.ContinueSkipSelfAndChildren : HitTestFilterBehavior.Continue,
                    r => { hit = r.VisualHit; return HitTestResultBehavior.Stop; },
                    new PointHitTestParameters(e.TranslatePoint(new Point(x, y), host)));
                while (hit != null && !ReferenceEquals(hit, photo) && !ReferenceEquals(hit, slot)) hit = VisualTreeHelper.GetParent(hit);
                return hit as FrameworkElement;
            }
            // The half of the photo the badge is not on, its middle included.
            foreach (var part in new[] { 0.1, 0.3, 0.5 })
                Assert.True(ReferenceEquals(photo, At(photo, mirrored ? size * (1 - part) : size * part, size / 2)), $"{what}: the photo at {part}");
            // The middle of the front shield.
            Assert.True(ReferenceEquals(slot, At(slot, slot.Width - badgeWidth / 2, slot.Height / 2)), $"{what}: the badge");
        }
    });

    /// <summary>In a column of names every face is as wide as the widest badge it can show needs, and the
    /// badge stays on the photo's edge.</summary>
    [Fact]
    public void TheFacesOfAColumnAreAllAsWide() => OnSta(() =>
    {
        FrameworkElement Badge(BadgeKind kind) => RankBadge.BuildFor(new ShownBadge(kind, RankAge.Sovereign, 1, RankAge.Sovereign, 1), 22, "x");
        Grid Face(FrameworkElement? badge, BadgeKind? keep) => RankedFace.Build(new Border { Width = 28 }, 28, badge, 22, keep);
        Assert.Equal(28, Face(null, null).Width);
        foreach (var kind in new[] { BadgeKind.Solo, BadgeKind.Team })
        {
            Assert.Equal(RankedFace.WidthOf(28, 22, kind), Face(null, kind).Width);
            Assert.Equal(RankedFace.WidthOf(28, 22, kind), Face(Badge(kind), null).Width);
            Assert.Equal(RankedFace.WidthOf(28, 22, BadgeKind.Team), Face(Badge(kind), BadgeKind.Team).Width);
        }
        Assert.True(RankedFace.WidthOf(28, 22, BadgeKind.Team) > RankedFace.WidthOf(28, 22));
        var alone = Badge(BadgeKind.Solo);
        Face(alone, BadgeKind.Team);
        Assert.Equal(RankedFace.WidthOf(28, 22) - 22, alone.Margin.Left);
    });

    /// <summary>
    /// A new list does not go back to gaps of its own: whoever builds a photo AND a rank badge uses
    /// <see cref="RankedFace"/>. Out of it are the places where the badge is an emblem (the profile's
    /// header, the podium) or goes with another fact (the rank beside a rival's ELO in the history).
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_NoPhotoStandsBesideABadgeWithoutIt()
    {
        var apart = new[] { "BuildProfileHero", "BuildPodiumCard", "BuildHistoryRivals" };
        var photo = new Regex(@"\b(BuildAvatarDisc|BuildRankingAvatar|LetterWithPhoto|BuildMemberFace|BuildRingedAvatar)\(");
        var badge = new Regex(@"\b(BuildListBadge|RankBadge\.Build(For|Team)?|EntrantBadge|MemberBadge|BuildLeaderBadge|BuildShownBadge|BuildRoomHostBadge|BuildStripBadge)\(");
        var method = new Regex(@"^    (?:internal|private|public|protected)\b[^=;]*?(\w+)\(");
        var wrong = new List<string>();
        int seen = 0;
        foreach (var file in Directory.EnumerateFiles(LauncherFolder(), "*.cs", SearchOption.AllDirectories)
                     .Where(f => !f.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}") && !f.Contains($"{System.IO.Path.DirectorySeparatorChar}bin{System.IO.Path.DirectorySeparatorChar}")))
        {
            string name = "";
            var body = new System.Text.StringBuilder();
            void Check()
            {
                var text = body.ToString();
                if (!photo.IsMatch(text) || !badge.IsMatch(text)) return;
                seen++;
                if (!text.Contains("RankedFace.") && !apart.Contains(name)) wrong.Add($"{System.IO.Path.GetFileName(file)}: {name}");
            }
            foreach (var line in File.ReadLines(file))
            {
                if (method.Match(line) is { Success: true } m)
                {
                    Check();
                    name = m.Groups[1].Value;
                    body.Clear();
                }
                if (!line.TrimStart().StartsWith("//", StringComparison.Ordinal)) body.AppendLine(line);
            }
            Check();
        }
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
        Assert.True(seen >= 20, $"only {seen} places found: the names this test looks for have changed");
    }

    /// <summary>Every line of the chat starts at one place: who wears a badge, who does not, the lines
    /// that go on, and the one that mentions the viewer, whose rim comes out of the photo's column (it
    /// kept a width of its own, and the badge was painted over the name).</summary>
    [Fact]
    public void TheChatsLinesStartAtOnePlace() => OnSta(() =>
    {
        var tab = new MultiplayerTab();
        var flags = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
        var users = (System.Collections.IList)typeof(MultiplayerTab).GetField("_globalOnlineUsers", flags)!.GetValue(tab)!;
        users.Add(new MultiplayerTab.OnlinePlayer("u1", "ranked", null, "idle", 1900.0, 80.0, 1));
        var row = typeof(MultiplayerTab).GetMethod("AppendGlobalChatRow", flags)!;
        var args = row.GetParameters();
        void Say(string login, string id, string text, long at)
            => row.Invoke(tab, args.Select(p => p.Name switch
            {
                "login" => login, "body" => text, "atMs" => (object)at, "userId" => id, "mentionsMe" => text == "cuatro", _ => p.HasDefaultValue ? p.DefaultValue : null,
            }).ToArray());
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Say("ranked", "u1", "uno", now);
        Say("ranked", "u1", "dos", now + 1000);
        Say("nobody", "u9", "tres", now + 2000);
        Say("ranked", "u1", "cuatro", now + 3000);

        var panel = tab.GlobalChatPanel;
        panel.Measure(new Size(260, double.PositiveInfinity));
        panel.Arrange(new Rect(0, 0, 260, panel.DesiredSize.Height));
        panel.UpdateLayout();
        var bodies = Walk(panel).OfType<TextBoxBase>().ToList();
        Assert.Equal(4, bodies.Count);
        // The photos too: the rim of a mention is outside of theirs.
        Assert.Single(Walk(panel).OfType<Grid>().Where(g => Equals(g.Tag, RankedFace.FaceTag)).Select(f => Math.Round(f.TranslatePoint(new Point(0, 0), panel).X)).Distinct());
        Assert.Single(bodies.Select(b => Math.Round(b.TranslatePoint(new Point(0, 0), panel).X)).Distinct());

        var lines = tab.GlobalChatPanel.Children.OfType<Grid>().Where(g => Walk(g).OfType<TextBoxBase>().Any() || Walk(g).OfType<TextBlock>().Any(b => b.Text is "uno" or "dos" or "tres")).ToList();
        Assert.Equal(3, lines.Count);
        Assert.All(lines, l => Assert.Equal(MultiplayerTab.ChatTextStart, l.ColumnDefinitions[0].Width.Value));
        Assert.Single(Walk(lines[0]).OfType<FrameworkElement>(), e => e.Tag is RankAge);
        Assert.DoesNotContain(Walk(lines[2]).OfType<FrameworkElement>(), e => e.Tag is RankAge);
    });

    /// <summary>One share of the photo in every list (the maintainer, 2026-12-29): each had its own, from 47 %
    /// to 91 %. No list writes a size of its own; only the big pictures do.</summary>
    [Fact]
    public void ABadgeIsThreeQuartersOfItsPhotoInEveryList()
    {
        Assert.All(new[] { 20.0, 22, 24, 26, 28, 30, 32, 34, 36, 38, 40, 46 }, photo => Assert.InRange(RankBadgeArt.WidthOn(photo) / photo, 0.72, 0.78));
        Assert.Equal(15, RankBadgeArt.WidthOn(18));

        var own = new Regex(@"\w*BadgeWidth\s*=\s*\d|RankedFace\.(?:Build\([^;]*,\s*\d+\s*(?:,\s*\w+:[^;]*)?\)+;|GapAfter\([^,;]*,\s*\d)");
        var big = new[] { "MultiplayerTab.Matchmaking.cs", "MultiplayerTab.RankingHighlights.cs", "ToastCard.cs" };
        var wrong = Directory.EnumerateFiles(LauncherFolder(), "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{System.IO.Path.DirectorySeparatorChar}obj{System.IO.Path.DirectorySeparatorChar}") && !big.Contains(System.IO.Path.GetFileName(f)))
            .SelectMany(f => own.Matches(File.ReadAllText(f)).Select(m => $"{System.IO.Path.GetFileName(f)}: {m.Value}")).ToList();
        Assert.True(wrong.Count == 0, string.Join("; ", wrong));
    }

    /// <summary>The name stands near its photo, and what sticks out of the widest badge ends before it.</summary>
    [Fact]
    public void AChatNameIsNearItsPhotoAndClearOfEveryBadge()
    {
        const double face = 24;
        var badge = MultiplayerTab.ChatBadgeWidth;
        Assert.InRange(MultiplayerTab.ChatTextStart - RankedFace.WidthOf(face, badge), 8, 9);
        // Every picture ends in 19 empty units: a tip is that much nearer to its shield than the picture is.
        var empty = 19 * badge / RankBadgeArt.WidthUnits;
        Assert.All(from age in Enum.GetValues<RankAge>() from kind in new[] { BadgeKind.Solo, BadgeKind.Team } select (age, kind), b =>
            Assert.True(MultiplayerTab.ChatTextStart - RankedFace.WidthOf(face, badge, b.kind) - RankBadgeArt.Overhang(b.age, badge).Right + empty >= 1, b.ToString()));
    }

    // ---- helpers ----

    private static void OnSta(Action act)
    {
        var error = DialogXamlTests.RunOnStaThread(act);
        Assert.Null(error);
    }

    private static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        foreach (var under in Walk(child)) yield return under;
    }

    private static string LauncherFolder()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            if (Directory.Exists(System.IO.Path.Combine(d.FullName, "WarsOfLibertyLauncher", "Controls")))
                return System.IO.Path.Combine(d.FullName, "WarsOfLibertyLauncher");
        throw new DirectoryNotFoundException("the launcher's sources");
    }
}
