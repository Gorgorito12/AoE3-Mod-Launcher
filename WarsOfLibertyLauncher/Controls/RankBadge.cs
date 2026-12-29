using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Localization;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// The rank badge: the picture of an AoE3 age with the ladder position inside its shield. ONE builder
/// for every screen that shows it — the Ranking table, the rooms, a room's roster, the players panel,
/// the profile, the guide — so they cannot drift apart. See <c>docs/design/design_insignias_imagenes</c>.
///
/// <para><b>The badge's box is the SHIELD's, not the picture's.</b> It takes width × width·7/6 in its
/// row, and the crown, the laurel and the rays are painted past it (<see cref="RankBadgeArt"/>). So
/// nothing that contains a badge may clip, and there is <b>no <c>Clip</c> here, anywhere</b>.</para>
///
/// <para><b>The numeral is text</b>, monospaced with aligned figures (<c>MonoFont</c>, the same font
/// the ranking's numbers use), never the display serif, whose old-style figures make "1" and "14"
/// dance in height down a column. Its glow and its flash are SIBLINGS under and over the crisp text,
/// never an <see cref="Effect"/> on the numeral or anything above it.</para>
///
/// <para><b>The light</b> (<see cref="RankBadgeTiming"/>) rises with the age and only transforms and
/// opacities move: every shape it needs was worked out once as a bitmap
/// (<see cref="RankBadgeImages"/>). Animations run only while the badge is on screen, and not at all
/// when Windows' animations are switched off, in which case the badge keeps its picture and stays
/// still. Only the player's own badge and the top of a ladder (<see cref="AnimatedTopPlaces"/>) move;
/// a badge in a list is built still (a Ranking row's lights while the pointer is on it), and on a PC
/// measured to draw too slowly every light goes off for the session (<see cref="ReducedEffects"/>).</para>
/// </summary>
public static class RankBadge
{
    /// <summary>Width-to-height of the shield: the prototype draws it 36 x 42.</summary>
    public const double AspectHeight = 7.0 / 6.0;

    /// <summary>
    /// Forces the light on or off regardless of the system setting. Tests only: the real answer
    /// is Windows' own <see cref="SystemParameters.ClientAreaAnimation"/>.
    /// </summary>
    internal static bool? AnimationsOverride { get; set; }

    internal static bool AnimationsEnabled
        => !s_reducedEffects && (AnimationsOverride ?? SystemParameters.ClientAreaAnimation);

    /// <summary>
    /// How many places at the top of a ladder wear a moving light. Everywhere else a badge in a
    /// LIST (the chat, the players panel, the rooms, a room's roster) is drawn still: a light costs
    /// a whole frame per frame, and a dozen of them spread across the window made WPF redraw most
    /// of it 30 times a second — on a weak laptop at ~300 ms a frame, which froze the launcher.
    /// </summary>
    internal const int AnimatedTopPlaces = 3;

    /// <summary>
    /// What each layer of a badge carries in <c>Tag</c>, for the tests. Never a string: the roster
    /// finds its live line by a string <c>Tag</c>, and a badge sits in that row.
    /// </summary>
    internal enum Layer { Heat, Aura, Art, Flash, Sweep, Spark, Glint, Back, NumeralShadow, NumeralGlow, Numeral, NumeralFlash, Halo }

    /// <summary>Whether a ladder place is one that wears a moving light. See
    /// <see cref="AnimatedTopPlaces"/>.</summary>
    internal static bool AnimatesAt(int place) => place is >= 1 and <= AnimatedTopPlaces;

    // ── Reduced effects ──────────────────────────────────────────────────

    private static bool s_governorReduced;
    private static bool s_userReduced;
    private static bool s_reducedEffects => s_governorReduced || s_userReduced;

    /// <summary>
    /// Whether every light is off: because this PC was measured to draw too slowly
    /// (<see cref="Services.EffectsGovernor"/>, for the rest of the session) or because the player
    /// chose "Effects and animations: Reduced" in Settings. Badges built afterwards are still, and
    /// nothing already running keeps running. The two causes are kept apart so turning the setting
    /// back off never re-lights a PC the governor measured as slow.
    /// </summary>
    internal static bool ReducedEffects => s_reducedEffects;

    /// <summary>Raised on the UI thread when <see cref="ReducedEffects"/> changes, so other
    /// looping animations (the update pill) can follow the badges.</summary>
    internal static event Action? ReducedEffectsChanged;

    /// <summary>
    /// Turns every light off (or, for the tests, back on). Stops whatever is running on this
    /// thread; a badge built later is built still, so it carries no clocks at all.
    /// </summary>
    internal static void SetReducedEffects(bool reduced)
    {
        if (s_governorReduced == reduced) return;
        var before = s_reducedEffects;
        s_governorReduced = reduced;
        if (before != s_reducedEffects) { Reevaluate(); ReducedEffectsChanged?.Invoke(); }
    }

    /// <summary>The Settings choice "Effects and animations: Reduced" (config <c>effectsMode</c> = low).</summary>
    internal static void SetUserReducedEffects(bool reduced)
    {
        if (s_userReduced == reduced) return;
        var before = s_reducedEffects;
        s_userReduced = reduced;
        if (before != s_reducedEffects) { Reevaluate(); ReducedEffectsChanged?.Invoke(); }
    }

    /// <summary>
    /// The hover text for a badge. Discovery names the entry bar when the server told us what it
    /// is (<paramref name="minDecided"/>), and says only that the player is not ranked yet when it
    /// did not — never an invented number.
    /// </summary>
    public static string TooltipFor(RankAge age, int position, int? minDecided)
    {
        var name = Strings.Get(RankAges.NameKey(age));
        if (age == RankAge.Nomad) return Strings.Get("MpRankBadgeTipNomad");
        if (age == RankAge.Discovery)
            return minDecided is > 0
                ? Strings.Format("MpRankBadgeTipDiscovery", minDecided.Value)
                : Strings.Get("MpRankBadgeTipDiscoveryNoBar");
        return Strings.Format("MpRankBadgeTip", name, position, RankAges.RangeText(age)!);
    }

    // ── The team badge (docs/design/design_insignia_equipos, 51a) ──────────────

    /// <summary>
    /// What a team badge's root carries in <c>Tag</c>. NOT a <see cref="RankAge"/>, on purpose:
    /// every test (and every caller) that looks for "the badge" finds the element tagged with an
    /// age, and a team badge must still yield exactly ONE — the front shield, at the nominal
    /// width — or every "Assert.Single(badges)" would see two.
    /// </summary>
    public sealed record TeamBadgeTag(RankAge Age);

    /// <summary>How much further left the back shield reaches: 7/24 of the front's width.</summary>
    private const double TeamOffsetShare = 7.0 / 24.0;

    /// <summary>The room a badge takes in a row: the front's width, plus the back shield's
    /// offset for a team badge (31 x 28 for a 24-px front, 62 x 56 for a 48-px one).</summary>
    public static double FootprintWidth(double width, BadgeKind kind)
        => kind == BadgeKind.Team ? width + Math.Round(width * TeamOffsetShare, 1) : width;

    /// <summary>
    /// The badge a <see cref="ShownBadge"/> asks for: one shield or two, carrying its age's mark (I
    /// to V, a star for Sovereign: <see cref="RankGuideCard.NumeralOf"/>) as the rank guide does,
    /// NEVER the place. A badge has no number of its own (the maintainer, 2026-12-22): where the
    /// place matters it is written beside it, and the hover text always says it.
    /// </summary>
    public static FrameworkElement BuildFor(ShownBadge badge, double width, string seedKey, string? tooltip = null,
        Action? onClick = null, bool animated = true, bool halo = false)
    {
        var numeral = RankGuideCard.NumeralOf(badge.Age);
        return badge.Kind == BadgeKind.Team
            ? BuildTeam(badge.Age, numeral, width, seedKey, tooltip, onClick, animated, halo)
            : Build(badge.Age, numeral, width, seedKey, tooltip, onClick, animated, halo);
    }



    /// <summary>
    /// The TEAM badge: two shields of the same age. In front, the ordinary badge — numeral,
    /// light and all; behind it, peeking out on the left, a smaller and darker copy. Recognisable
    /// at 17 px with no text (handoff 51a; the darkening is 132's).
    ///
    /// <para><b>The back shield never animates</b>, so a team badge costs what a 1v1 badge costs.
    /// Nothing is cut out between the two: every picture carries its own dark outline.</para>
    /// </summary>
    public static FrameworkElement BuildTeam(RankAge age, string? numeral, double width, string seedKey,
        string? tooltip = null, Action? onClick = null, bool animated = true, bool halo = false)
    {
        var height = Math.Round(width * AspectHeight, 1);
        var offset = Math.Round(width * TeamOffsetShare, 1);

        var root = new Box
        {
            Width = width + offset,
            Height = height,
            Background = Brushes.Transparent,
            Tag = new TeamBadgeTag(age),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };

        var behind = Overlay();
        behind.Margin = new Thickness(0, width * 3 / 28, 0, 0);
        behind.Children.Add(Picture(RankBadgeImages.Back(age, width * TeamBackShare), Layer.Back));

        var front = Build(age, numeral, width, seedKey, animated: animated, halo: halo);
        front.HorizontalAlignment = HorizontalAlignment.Left;
        front.VerticalAlignment = VerticalAlignment.Top;
        front.Margin = new Thickness(offset, 0, 0, 0);

        root.Children.Add(behind);
        root.Children.Add(front);
        Dress(root, tooltip, onClick);
        return root;
    }

    /// <summary>
    /// The badge's box, the SHIELD's: the crown, the laurel and the rays are painted past it. When
    /// layout rounding makes the box a fraction bigger than its own Height (17.5 becomes 17.6 at
    /// 125 %), WPF cuts what it holds to that height and everything that sticks out goes with it. It
    /// depended on the size and on the screen's scale, so one list looked right and the next did not.
    /// </summary>
    private sealed class Box : Grid
    {
        protected override Geometry? GetLayoutClip(Size layoutSlotSize) => null;
    }

    /// <summary>
    /// The place of a badge that is changed for a moving one while the pointer is on its row. It is as
    /// big as the badge, so it never clips either: at 125 % a plain border of 22 rounds to 22.4, and in
    /// a room of 22 it took the sides off the laurel in the list of rooms.
    /// </summary>
    internal sealed class Slot : Border
    {
        protected override Geometry? GetLayoutClip(Size layoutSlotSize) => null;
    }

    /// <summary>The back shield is this much of the front one.</summary>
    private const double TeamBackShare = 0.875;

    /// <summary>
    /// Builds a badge. <paramref name="numeral"/> null draws an empty shield — Nomad's and
    /// Discovery's, which carry no position. <paramref name="seedKey"/> is what the sparks' pattern
    /// is drawn from (a player id or the position), never a counter: the pages that show badges are
    /// rebuilt on every payload, and a pattern that changed on each refresh would flicker.
    ///
    /// <para><paramref name="animated"/> false draws the SAME badge, still: the picture and the
    /// numeral, exactly what it is with Windows' animations switched off — no light, no clocks,
    /// and a far lighter tree. Lists pass false (see <see cref="AnimatedTopPlaces"/>).</para>
    /// </summary>
    public static FrameworkElement Build(RankAge age, string? numeral, double width, string seedKey, string? tooltip = null,
        Action? onClick = null, bool animated = true, bool halo = false)
    {
        var height = Math.Round(width * AspectHeight, 1);
        var light = RankBadgeTiming.For(age);
        var animate = animated && AnimationsEnabled && light.HasAny;
        var anims = new List<(IAnimatable Target, DependencyProperty Property, AnimationTimeline Timeline)>();

        var root = new Box
        {
            Width = width,
            Height = height,
            // Transparent, not null: a null background is not hit-testable, and the tooltip
            // belongs to the whole shield rather than to the few pixels of the numeral.
            Background = Brushes.Transparent,
            Tag = age,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        var layers = Overlay();
        var box = RankBadgeArt.Place(age, width, height);

        // ── Behind the piece: the still halo, the ember glow with its cinders, and the aura ──
        // A Ranking row's badge (halo): the rows are tinted in their age's colour, and a shield of
        // its row's colour was hard to make out at 24 px (the maintainer, 2026-12-22). So it has a
        // glow that rises with the age, Imperial's and Sovereign's embers lit and still, and the
        // picture a little brighter (RankBadgeImages.Vivid).
        var still = halo ? RankBadgeTiming.HaloOf(age) : null;
        if (still != null)
        {
            var glow = Picture(RankBadgeImages.Halo(age, width), Layer.Halo);
            glow.Opacity = still.Opacity;
            layers.Children.Add(glow);
            if (still.Heat > 0 && !(animate && light.HeatSeconds > 0))
            {
                var embers = Picture(RankBadgeImages.Heat(age, width), Layer.Heat);
                embers.Opacity = still.Heat;
                layers.Children.Add(embers);
            }
        }
        if (animate && light.HeatSeconds > 0)
        {
            var heat = Picture(RankBadgeImages.Heat(age, width), Layer.Heat);
            heat.Opacity = 0.34;
            // Irregular, like a coal.
            anims.Add((heat, UIElement.OpacityProperty, Keyframes(light.HeatSeconds, RankBadgeTiming.EaseInOut,
                (0, 0.34), (0.17, 0.6), (0.31, 0.42), (0.52, 0.72), (0.68, 0.46), (0.84, 0.62), (1, 0.34))));
            layers.Children.Add(heat);
        }
        var sparks = animate ? RankBadgeTiming.Sparks(seedKey, age, width) : Array.Empty<RankSpark>();
        if (light.Sparks == RankSparkKind.Cinder)
            foreach (var spark in sparks) layers.Children.Add(Cinder(spark, age, box, width, anims));

        if (animate && light.AuraSeconds > 0)
        {
            var aura = Picture(RankBadgeImages.Aura(age, width), Layer.Aura);
            var peak = light.AuraPeak;
            aura.Opacity = light.Strong ? 0.3 * peak : 0.2;
            // Soft: it breathes. Strong: it surges as the sweep passes and dies away slowly.
            anims.Add((aura, UIElement.OpacityProperty, light.Strong
                ? Keyframes(light.AuraSeconds, RankBadgeTiming.EaseInOut,
                    (0, 0.3 * peak), (RankBadgeTiming.HitAt, peak), (0.5, 0.5 * peak), (1, 0.3 * peak))
                : Keyframes(light.AuraSeconds, RankBadgeTiming.EaseInOut, (0, 0.2), (0.5, peak), (1, 0.2))));
            layers.Children.Add(aura);
        }

        // ── The piece ──
        layers.Children.Add(Picture(halo ? RankBadgeImages.Vivid(age, width) : RankBadgeImages.Art(age, width), Layer.Art));

        // ── The light on it ──
        if (animate && light.Strong)
        {
            var flash = Picture(RankBadgeImages.Flash(age, width), Layer.Flash);
            flash.Opacity = 0;
            anims.Add((flash, UIElement.OpacityProperty, Keyframes(light.SweepSeconds, RankBadgeTiming.EaseInOut,
                (0, 0), (0.05, 0), (RankBadgeTiming.HitAt, 1), (0.42, 0), (1, 0))));
            layers.Children.Add(flash);
        }
        if (animate)
        {
            layers.Children.Add(Sweep(age, width, box, light, light.BroadAlpha, light.FineAlpha, 0, anims));
            if (light.EchoAlpha > 0)
                layers.Children.Add(Sweep(age, width, box, light, light.EchoAlpha, 0, RankBadgeTiming.EchoDelaySeconds, anims));
            foreach (var glint in RankBadgeTiming.Glints(age, width))
                layers.Children.Add(Glint(glint, light, box, width, anims));
        }
        if (light.Sparks == RankSparkKind.Ember)
            foreach (var spark in sparks) layers.Children.Add(Ember(spark, box, width, anims));

        root.Children.Add(layers);
        if (!string.IsNullOrEmpty(numeral)) AddNumeral(root, age, numeral, width, light, animate, anims);
        Dress(root, tooltip, onClick);

        if (anims.Count > 0)
        {
            SetAnimations(root, anims);
            Arm(root);
        }
        return root;
    }

    /// <summary>
    /// The rank's picture alone, still and with no number, as tall as its shield: the mark beside a
    /// heading. It never moves and carries no <see cref="RankAge"/> tag, so nothing takes it for a
    /// player's badge.
    /// </summary>
    internal static FrameworkElement BuildMark(RankAge age, double width)
    {
        var mark = new Grid { Width = width, Height = Math.Round(width * AspectHeight, 1), IsHitTestVisible = false };
        var layers = Overlay();
        layers.Children.Add(Picture(RankBadgeImages.Art(age, width), Layer.Art));
        mark.Children.Add(layers);
        return mark;
    }

    /// <summary>
    /// The badge as the MEDAL of having reached a rank (2026-12-22): the same picture, with the
    /// rank's own roman number instead of a place, because the place changes and the medal does not.
    /// Not won, it is grey. It carries no <see cref="RankAge"/> tag: nobody wears it.
    /// </summary>
    internal static FrameworkElement BuildMedal(RankAge age, bool team, double width, bool earned, bool animated)
    {
        var numeral = RankGuideCard.NumeralOf(age)!;
        if (earned)
        {
            var badge = (Grid)(team
                ? BuildTeam(age, numeral, width, "medal", animated: animated)
                : Build(age, numeral, width, "medal", animated: animated));
            badge.Tag = null;
            foreach (var child in badge.Children.OfType<FrameworkElement>())
                if (child.Tag is RankAge) child.Tag = null;
            badge.IsHitTestVisible = false;
            return badge;
        }

        var height = Math.Round(width * AspectHeight, 1);
        var offset = team ? Math.Round(width * TeamOffsetShare, 1) : 0;
        var root = new Grid { Width = width + offset, Height = height, IsHitTestVisible = false };
        if (team)
        {
            var behind = Overlay();
            behind.Margin = new Thickness(0, width * 3 / 28, 0, 0);
            var back = Picture(RankBadgeImages.Locked(age, width * TeamBackShare), Layer.Back);
            back.Opacity = 0.55;
            behind.Children.Add(back);
            root.Children.Add(behind);
        }
        var front = new Grid
        {
            Width = width,
            Height = height,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(offset, 0, 0, 0),
        };
        var layers = Overlay();
        layers.Children.Add(Picture(RankBadgeImages.Locked(age, width), Layer.Art));
        front.Children.Add(layers);
        front.Children.Add(NumeralCopy(age, numeral, width, Layer.Numeral, LockedInk));
        root.Children.Add(front);
        return root;
    }

    private static readonly Brush LockedInk = Frozen(new SolidColorBrush(Color.FromRgb(0x8C, 0x9C, 0xB1)));

    /// <summary>What a medal's badge takes, ornaments included, from the top left of its own box.</summary>
    internal static Rect MedalExtent(RankAge age, bool team, double width)
    {
        var front = RankBadgeArt.Place(age, width, Math.Round(width * AspectHeight, 1));
        var offset = team ? Math.Round(width * TeamOffsetShare, 1) : 0;
        var extent = new Rect(front.X + offset, front.Y, front.Width, front.Height);
        if (!team) return extent;
        var w = width * TeamBackShare;
        var back = RankBadgeArt.Place(age, w, Math.Round(w * AspectHeight, 1));
        return Rect.Union(extent, new Rect(back.X, back.Y + width * 3 / 28, back.Width, back.Height));
    }

    /// <summary>
    /// The tooltip and the click. In Ranking a badge opens the rank guide (46b.3): a hand cursor and
    /// nothing else, so it does not read as a button. Everywhere else it has no click, and a press on it
    /// is about its player (design 164). Handled, so the row under it does not also fire.
    /// </summary>
    private static void Dress(FrameworkElement root, string? tooltip, Action? onClick)
    {
        if (!string.IsNullOrEmpty(tooltip))
            root.ToolTip = TooltipHelper.Wrap(tooltip);
        if (onClick == null) return;
        root.Cursor = System.Windows.Input.Cursors.Hand;
        root.MouseLeftButtonUp += (_, e) => { e.Handled = true; onClick(); };
    }

    /// <summary>
    /// The number: a hard shadow one pixel down, a short glow in the rank's colour, the crisp text,
    /// and — while the badge moves — a white copy over it whose opacity is the flash.
    /// </summary>
    private static void AddNumeral(Grid root, RankAge age, string numeral, double width, RankBadgeTiming.Layers light,
        bool animate, List<(IAnimatable, DependencyProperty, AnimationTimeline)> anims)
    {
        var size = RankBadgeArt.NumeralSize(numeral, width);
        TextBlock Copy(Layer layer, Brush ink, double down = 0) => NumeralCopy(age, numeral, width, layer, ink, down);

        root.Children.Add(Copy(Layer.NumeralShadow, NumeralShadow, Math.Max(0.6, size * 0.05)));

        // On a small still badge the glow is half a pixel of 40 % colour: not worth a blur per row.
        var pulses = animate && light.AuraSeconds > 0;
        if (pulses || width >= RankBadgeArt.SparksFromWidth)
        {
            var glow = Copy(Layer.NumeralGlow, Res($"RankInk{age}"));
            glow.Opacity = 0.4;
            glow.Effect = new BlurEffect { Radius = Math.Max(3, size * 0.3) };
            // The glow is already a blur, so a cached bitmap of it loses nothing; the crisp numeral
            // above is NOT cached and keeps its ClearType.
            glow.CacheMode = new BitmapCache();
            root.Children.Add(glow);
            if (pulses) anims.Add((glow, UIElement.OpacityProperty, Pulse(0.4, 1)));
        }

        root.Children.Add(Copy(Layer.Numeral, Res($"RankInk{age}")));

        if (pulses)
        {
            var flash = Copy(Layer.NumeralFlash, Brushes.White);
            flash.Opacity = 0;
            anims.Add((flash, UIElement.OpacityProperty, Pulse(0, light.Strong ? 0.8 : 0.25)));
            root.Children.Add(flash);
        }

        // Strong: with the hit. Soft: it rises and falls once per sweep.
        DoubleAnimationUsingKeyFrames Pulse(double rest, double peak) => light.Strong
            ? Keyframes(light.SweepSeconds, RankBadgeTiming.EaseInOut,
                (0, rest), (0.06, rest), (RankBadgeTiming.HitAt, peak), (0.44, rest), (1, rest))
            : Keyframes(light.SweepSeconds, RankBadgeTiming.EaseInOut, (0, rest), (0.5, peak), (1, rest));
    }

    /// <summary>One copy of the number, where the rank's picture wants it.</summary>
    private static TextBlock NumeralCopy(RankAge age, string numeral, double width, Layer layer, Brush ink, double down = 0)
    {
        var (dx, dy) = RankBadgeArt.NumeralOffset(age, width);
        // Room to spare on every side: a centred text wider than its slot would be cut.
        const double room = 40;
        return new TextBlock
        {
            Text = numeral,
            FontFamily = (FontFamily)Application.Current.FindResource("MonoFont"),
            FontSize = RankBadgeArt.NumeralSize(numeral, width),
            FontWeight = FontWeights.Bold,
            Foreground = ink,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(2 * dx - room, 2 * (dy + down) - room, -room, -room),
            IsHitTestVisible = false,
            Tag = layer,
        };
    }

    private static readonly Brush NumeralShadow = Frozen(new SolidColorBrush(Color.FromArgb(191, 0, 0, 0)));

    // ── Row banner (docs/design/design_ranking_card_banner, 47a) ──────────────────

    /// <summary>Peak alpha of a row banner, per age: the higher the rank, the more colour.</summary>
    internal static double BannerAlpha(RankAge age) => age switch
    {
        RankAge.Sovereign => 0.34,
        RankAge.Imperial => 0.26,
        RankAge.Industrial => 0.20,
        RankAge.Fortress => 0.15,
        RankAge.Colonial => 0.11,
        _ => 0,
    };

    /// <summary>Where a banner's colour has faded to nothing — and so, now, its light.</summary>
    internal const double BannerFadeEnd = 0.72;

    /// <summary>The Sovereign's light crosses its banner once every this many seconds.</summary>
    internal const double BannerLightSeconds = 9;

    /// <summary>
    /// The coloured banner behind one ranking row, in the age's own glow colour (the SAME
    /// <c>RankGlow*</c> brushes the rest of the row uses, never a second declaration).
    ///
    /// <para><b>What clips and what does not is the whole design.</b> The Sovereign's badge
    /// paints its crown and rays 6-14 px past the shield, so NOTHING that contains the
    /// badge may clip. The banner is therefore a sibling UNDER the row's content, and the rounded
    /// <see cref="Border"/> that paints it has no child — a Border with a CornerRadius clips its
    /// child, so giving it the content would cut the crown off. The only layer that clips is the
    /// Sovereign's light, which must stay inside the rounded corners: it lives in its own Border
    /// with <c>ClipToBounds</c>, and clips nothing but itself.</para>
    ///
    /// <para>Nomad and Discovery get no banner: they are not a place on the ladder.</para>
    /// </summary>
    internal static FrameworkElement BuildRowBanner(RankAge age, double lightDelaySeconds = 0, double? maxWidth = null)
    {
        var root = new Grid { IsHitTestVisible = false, Tag = "RankBanner" };
        // A cap for a WIDE row (the full Clasificación table): the colour fades out under the
        // name and the number, before the rating bar, as it does across the narrow strip card.
        //
        // Capped through a STAR COLUMN, and both obvious ways are wrong: a left-aligned Grid whose
        // children have no content of their own measures at ZERO width (only the 2-px edge
        // survived, measured on screen), and Stretch plus a MaxWidth is arranged CENTRED once
        // the row is wider than the cap. A star column with a MaxWidth takes min(row, cap) and
        // stays on the left; the Auto column after it is empty and absorbs nothing.
        if (maxWidth is { } cap)
        {
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = cap });
            root.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        }
        var alpha = BannerAlpha(age);
        if (alpha <= 0) return root;

        var glow = ((SolidColorBrush)Res($"RankGlow{age}")).Color;
        Color At(double a) => Color.FromArgb((byte)Math.Round(Math.Clamp(a, 0, 1) * 255), glow.R, glow.G, glow.B);

        root.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(7),
            Background = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5),
                GradientStops =
                {
                    new GradientStop(At(alpha), 0),
                    new GradientStop(At(alpha * 0.45), 0.34),
                    new GradientStop(At(0), BannerFadeEnd),
                },
            },
            // The top line fades with the fill rather than running solid edge to edge: across a
            // 1900-px table row a solid line would draw a rule under the whole ladder.
            BorderBrush = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5),
                GradientStops =
                {
                    new GradientStop(At(alpha * 0.6), 0),
                    new GradientStop(At(alpha * 0.6 * 0.45), 0.34),
                    new GradientStop(At(0), BannerFadeEnd),
                },
            },
            BorderThickness = new Thickness(0, 1, 0, 0),
            Tag = "RankBannerFill",
        });

        // The 2-px edge in the age's colour — it replaces the white bar first place used to
        // wear. Inset from the top and bottom so it never pokes out of the rounded corners.
        root.Children.Add(new System.Windows.Shapes.Rectangle
        {
            Width = 2,
            RadiusX = 1,
            RadiusY = 1,
            Fill = new SolidColorBrush(glow),
            Opacity = age == RankAge.Sovereign ? 0.95 : 0.7,
            HorizontalAlignment = HorizontalAlignment.Left,
            Margin = new Thickness(0, 4, 0, 4),
            Tag = "RankBannerEdge",
        });

        if (age != RankAge.Sovereign || !AnimationsEnabled) return root;

        // The Sovereign's light: a pale stripe ~40 % of the row wide, crossing in the first 46 %
        // of a 9-s cycle on the same curve as the badge's own sheen, then nothing until the next.
        var shift = new TranslateTransform(-0.4, 0);
        static Color Light(double strength) => Color.FromArgb((byte)Math.Round(41 * strength), 255, 190, 200);
        var stripe = new System.Windows.Shapes.Rectangle
        {
            Opacity = 0,
            Fill = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5),
                RelativeTransform = shift,
                // A BELL, not a triangle: a linear ramp up to one peak reads as two hard edges
                // once it moves. Seven stops round the shoulders off.
                GradientStops =
                {
                    new GradientStop(Light(0), 0),
                    new GradientStop(Light(0.25), 0.06),
                    new GradientStop(Light(0.75), 0.14),
                    new GradientStop(Light(1), 0.2),
                    new GradientStop(Light(0.75), 0.26),
                    new GradientStop(Light(0.25), 0.34),
                    new GradientStop(Light(0), 0.4),
                    new GradientStop(Light(0), 1),
                },
            },
        };
        root.Children.Add(new Border
        {
            CornerRadius = new CornerRadius(7),
            ClipToBounds = true,
            IsHitTestVisible = false,
            Child = stripe,
            Tag = "RankBannerLight",
            // The light FADES OUT WITH THE BANNER. Without this it crossed the whole row at full
            // strength while the colour under it had already faded at 72 %, and the layer's clip
            // ended it in a hard vertical line — the "long rectangle" the maintainer saw. Same
            // fall-off as the fill, so the light is gone before it could reach any edge.
            OpacityMask = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0.5),
                EndPoint = new Point(1, 0.5),
                GradientStops =
                {
                    new GradientStop(Colors.Black, 0),
                    new GradientStop(Color.FromArgb(140, 0, 0, 0), 0.34),
                    new GradientStop(Colors.Transparent, BannerFadeEnd),
                },
            },
        });

        var curve = RankBadgeTiming.SharpSheenCurve;
        var anims = new List<(IAnimatable Target, DependencyProperty Property, AnimationTimeline Timeline)>();
        AddTimed(anims, shift, TranslateTransform.XProperty,
            Keyframes(BannerLightSeconds, curve, (0, -0.4), (0.46, 1.0), (1, 1.0)), lightDelaySeconds);
        AddTimed(anims, stripe, UIElement.OpacityProperty,
            Keyframes(BannerLightSeconds, curve, (0, 0), (0.06, 1), (0.40, 1), (0.46, 0), (1, 0)), lightDelaySeconds);
        SetAnimations(root, anims);
        Arm(root);
        return root;
    }

    // ── Animation bookkeeping ────────────────────────────────────────────

    private sealed class AnimationSet
    {
        public required List<(IAnimatable Target, DependencyProperty Property, AnimationTimeline Timeline)> Items { get; init; }

        /// <summary>The clocks <see cref="Start"/> created, one per item, so <see cref="Stop"/>
        /// can STOP them rather than merely detach them. Null while not running.</summary>
        public List<AnimationClock>? Clocks { get; set; }

        public bool Running => Clocks != null;
    }

    private static readonly DependencyProperty AnimationsProperty = DependencyProperty.RegisterAttached(
        "RankBadgeAnimations", typeof(AnimationSet), typeof(RankBadge));

    private static void SetAnimations(DependencyObject root, List<(IAnimatable, DependencyProperty, AnimationTimeline)> items)
    {
        // Capped, because a badge's light costs a full frame per frame: WPF redraws at the
        // monitor's refresh rate while any of these clocks runs. Measured with six badges on the
        // Rooms page of a fast PC: 58 % of a CPU core at 120 Hz, 21 % at this cap. The glints and
        // sheens take seconds to cross a shield, so at 30 a second they read the same.
        foreach (var (_, _, timeline) in items)
            Timeline.SetDesiredFrameRate(timeline, FrameRate);
        root.SetValue(AnimationsProperty, new AnimationSet { Items = items });
    }

    /// <summary>The frame rate a badge's light is drawn at. See <see cref="SetAnimations"/>.</summary>
    internal const int FrameRate = 30;

    // ── Running only while somebody can see it ─────────────────────────────

    /// <summary>Whether the launcher is the foreground application. False pauses every badge:
    /// a light nobody is looking at — the player is in another program, or playing AoE3 with the
    /// launcher behind it — would still cost a frame per frame, taken from the game.</summary>
    private static bool s_appActive = true;

    /// <summary>Every badge that carries a light, weakly, so <see cref="Reevaluate"/> can pause
    /// and resume them. Pruned as it grows: the rooms, the players panel and the chat rebuild
    /// their badges on every payload.</summary>
    private static readonly List<WeakReference<FrameworkElement>> s_armed = new();
    private static int s_pruneAt = 256;

    /// <summary>Whether badges are allowed to run (the launcher is in front). Tests read it.</summary>
    internal static bool AppActive => s_appActive;

    /// <summary>Called by the application when it gains or loses the foreground.</summary>
    internal static void SetAppActive(bool active)
    {
        if (s_appActive == active) return;
        s_appActive = active;
        Reevaluate();
    }

    /// <summary>
    /// Starts every badge that can be seen and stops every one that cannot: on a change of
    /// foreground, and when a window is minimized or restored (a minimized window's content still
    /// reports itself visible, so <c>IsVisibleChanged</c> never fires for it).
    /// </summary>
    internal static void Reevaluate()
    {
        for (var i = s_armed.Count - 1; i >= 0; i--)
        {
            if (!s_armed[i].TryGetTarget(out var root)) { s_armed.RemoveAt(i); continue; }
            // Badges built on another thread (the test runner's) are left to that thread.
            if (!root.Dispatcher.CheckAccess()) continue;
            if (ShouldRun(root)) Start(root); else Stop(root);
        }
        RunConditionsChanged?.Invoke();
    }

    /// <summary>
    /// Raised after every <see cref="Reevaluate"/>: the launcher gained or lost the foreground, a
    /// window was minimised or restored, or the effects went on or off. For the few looping lights
    /// that are not badges (the podium's sheen, the quick-match card's marks), which follow the
    /// same rule: they move only while somebody can see them.
    /// </summary>
    internal static event Action? RunConditionsChanged;

    /// <summary>Whether a looping light that is not a badge may run on <paramref name="host"/>.</summary>
    internal static bool MayRunOn(FrameworkElement? host) => s_appActive && OnScreen(host);

    /// <summary>
    /// Whether anybody could see <paramref name="host"/>, another program in front or not. Its window's
    /// owner counts: Windows hides an owned window with its owner, and WPF goes on calling it visible.
    /// </summary>
    internal static bool OnScreen(FrameworkElement? host)
    {
        if (host == null || s_reducedEffects) return false;
        var window = Window.GetWindow(host);
        if (!ShouldRun(appActive: true, loaded: true, host.IsVisible, window?.WindowState)) return false;
        for (var owner = window?.Owner; owner != null; owner = owner.Owner)
            if (!owner.IsVisible || owner.WindowState == WindowState.Minimized) return false;
        return true;
    }

    /// <summary>Whether a badge's light should be running: effects not reduced, the launcher in
    /// the foreground, the badge on screen, and its window not minimized.</summary>
    private static bool ShouldRun(FrameworkElement root)
        => !s_reducedEffects
           && ShouldRun(s_appActive, root.IsLoaded, root.IsVisible, Window.GetWindow(root)?.WindowState);

    /// <summary>The rule itself, pure, for the tests.</summary>
    internal static bool ShouldRun(bool appActive, bool loaded, bool visible, WindowState? windowState)
        => appActive && loaded && visible && windowState != WindowState.Minimized;

    /// <summary>Starts and stops a badge's light with its visibility, and registers it for
    /// <see cref="Reevaluate"/>.</summary>
    private static void Arm(FrameworkElement root)
    {
        if (s_armed.Count >= s_pruneAt)
        {
            s_armed.RemoveAll(w => !w.TryGetTarget(out _));
            s_pruneAt = Math.Max(256, s_armed.Count * 2);
        }
        s_armed.Add(new WeakReference<FrameworkElement>(root));
        root.Loaded += (_, _) => { if (ShouldRun(root)) Start(root); };
        root.Unloaded += (_, _) => Stop(root);
        root.IsVisibleChanged += (_, _) => { if (ShouldRun(root)) Start(root); else Stop(root); };
    }

    /// <summary>How many animations the badge carries. Tests only.</summary>
    internal static int AnimationCount(DependencyObject badge)
        => (badge.GetValue(AnimationsProperty) as AnimationSet)?.Items.Count ?? 0;

    /// <summary>Whether the badge's light is running right now. Tests only.</summary>
    internal static bool IsRunning(DependencyObject badge)
        => (badge.GetValue(AnimationsProperty) as AnimationSet)?.Running ?? false;

    /// <summary>Starts the light. Idempotent: a badge that is already running is left alone, so
    /// Loaded and IsVisibleChanged arriving together do not restart its phase.
    ///
    /// <para><b>Each animation gets a clock this class owns</b>, applied with
    /// <c>ApplyAnimationClock</c> rather than <c>BeginAnimation</c>. <see cref="Stop"/> needs the
    /// clock to stop it: see there for what happened when it could not.</para></summary>
    internal static void Start(DependencyObject badge)
    {
        if (s_reducedEffects) return;
        if (badge.GetValue(AnimationsProperty) is not AnimationSet set || set.Running) return;
        var clocks = new List<AnimationClock>(set.Items.Count);
        foreach (var (target, property, timeline) in set.Items)
        {
            var clock = timeline.CreateClock();
            target.ApplyAnimationClock(property, clock);
            clocks.Add(clock);
        }
        set.Clocks = clocks;
        Services.PerfCounters.AddGauge("badges animating", 1);
        Services.PerfCounters.AddGauge("badge timelines", set.Items.Count);
    }

    /// <summary>Stops the light, leaving every property at its resting value.
    ///
    /// <para><b>The clock is STOPPED, not just detached — and the launcher used 40-70 % of a CPU
    /// core because it was not.</b> This used to be <c>BeginAnimation(property, null)</c>, which
    /// removes the animation from the property and leaves its clock running: a forever-repeating
    /// clock stays active in WPF's time manager until the garbage collector happens to free it,
    /// and an active clock makes WPF draw a frame every refresh. Every badge ever stopped went on
    /// costing frames — when the window went to the tray, and every time the players panel or
    /// the chat rebuilt its rows, which they do on each presence and message frame. Measured with
    /// the window in the tray, no badge "running" and 72 redraws a second still driven by these
    /// very clocks; on a weak laptop each of those frames took ~300 ms and the UI thread never
    /// rested. Pinned by <c>RankBadgeClockTests</c>.</para></summary>
    internal static void Stop(DependencyObject badge)
    {
        if (badge.GetValue(AnimationsProperty) is not AnimationSet set || set.Clocks is not { } clocks) return;
        for (var i = 0; i < set.Items.Count && i < clocks.Count; i++)
        {
            clocks[i].Controller?.Stop();
            set.Items[i].Target.ApplyAnimationClock(set.Items[i].Property, null);
        }
        set.Clocks = null;
        Services.PerfCounters.AddGauge("badges animating", -1);
        Services.PerfCounters.AddGauge("badge timelines", -set.Items.Count);
    }

    /// <summary>The clocks a running badge owns, for the tests; empty when it is not running.</summary>
    internal static IReadOnlyList<AnimationClock> ClocksOf(DependencyObject badge)
        => (badge.GetValue(AnimationsProperty) as AnimationSet)?.Clocks ?? (IReadOnlyList<AnimationClock>)Array.Empty<AnimationClock>();

    // ── Layers ───────────────────────────────────────────────────────────

    /// <summary>
    /// What holds the pictures: a Canvas, which gives each its own size and clips none, whatever the
    /// badge's box is. Layout rounding is OFF inside it, or every layer would snap to the pixels on
    /// its own and the light would sit a pixel off the piece it lights.
    /// </summary>
    private static Canvas Overlay() => new() { IsHitTestVisible = false, UseLayoutRounding = false };

    private static Image Picture(RankBadgeImages.Layer layer, Layer tag)
    {
        var image = new Image
        {
            Source = layer.Source,
            Width = layer.Box.Width,
            Height = layer.Box.Height,
            Stretch = Stretch.Fill,
            Tag = tag,
        };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        Canvas.SetLeft(image, layer.Box.X);
        Canvas.SetTop(image, layer.Box.Y);
        return image;
    }

    /// <summary>
    /// The sweep: a soft band at 45° that crosses the piece from its top left and is held inside it by
    /// the picture's own alpha. The wide sheen and the fine line in its middle move together, so they
    /// are ONE gradient: one layer and one clock instead of two.
    /// </summary>
    private static FrameworkElement Sweep(RankAge age, double width, RankArtBox box, RankBadgeTiming.Layers light,
        double broad, double fine, double delay, List<(IAnimatable, DependencyProperty, AnimationTimeline)> anims)
    {
        // The design's gradient box is 220 % of the picture and travels 32 % of itself each way.
        // Across a 45° band only the way ALONG it shows, so moving in X alone, twice as far, is the same.
        var reach = 0.55 * (box.Width + box.Height);
        var travel = 0.704 * (box.Width + box.Height);
        var shift = new TranslateTransform(-travel, 0);
        var brush = new LinearGradientBrush(SweepStops(light.Strong, broad, fine),
            new Point(box.Width / 2 - reach, box.Height / 2 - reach),
            new Point(box.Width / 2 + reach, box.Height / 2 + reach))
        {
            MappingMode = BrushMappingMode.Absolute,
            Transform = shift,
        };
        var mask = new ImageBrush(RankBadgeImages.Art(age, width).Source) { Stretch = Stretch.Fill };
        mask.Freeze();
        var band = new Rectangle
        {
            Width = box.Width,
            Height = box.Height,
            Fill = brush,
            OpacityMask = mask,
            Tag = Layer.Sweep,
        };
        Canvas.SetLeft(band, box.X);
        Canvas.SetTop(band, box.Y);
        AddTimed(anims, shift, TranslateTransform.XProperty, Keyframes(light.SweepSeconds, RankBadgeTiming.SweepCurve,
            (0, -travel), (light.SweepTravel, travel), (1, travel)), delay);
        return band;
    }

    /// <summary>The band's profile: the wide sheen, with the fine line laid over it on the ages that
    /// have one (<see cref="RankBadgeTiming.Layers.FineAlpha"/>; Imperial and Sovereign do not).</summary>
    private static GradientStopCollection SweepStops(bool strong, double broad, double fine)
    {
        // The strong band is wider and rounder than the design's: with no fine line over it, its
        // crest is what the eye follows, and a sharp crest steps at 30 frames a second.
        (double At, double Alpha)[] wide = strong
            ? new[] { (0.28, 0.0), (0.35, 0.07), (0.42, 0.30), (0.50, 0.70), (0.58, 0.30), (0.65, 0.07), (0.72, 0.0) }
            : new[] { (0.36, 0.0), (0.42, 0.08), (0.50, 0.50), (0.58, 0.08), (0.64, 0.0) };
        (double At, double Alpha)[] thin = strong
            ? new[] { (0.45, 0.0), (0.475, 0.12), (0.50, 0.60), (0.525, 0.12), (0.55, 0.0) }
            : new[] { (0.46, 0.0), (0.50, 0.40), (0.54, 0.0) };
        var at = new SortedSet<double>();
        foreach (var (x, _) in wide) at.Add(x);
        if (fine > 0) foreach (var (x, _) in thin) at.Add(x);
        var stops = new GradientStopCollection();
        foreach (var x in at)
            stops.Add(new GradientStop(White(1 - (1 - broad * Along(wide, x)) * (1 - fine * Along(thin, x))), x));
        return stops;

        static double Along((double At, double Alpha)[] line, double x)
        {
            if (x <= line[0].At || x >= line[^1].At) return 0;
            var i = 0;
            while (x > line[i + 1].At) i++;
            return line[i].Alpha + (line[i + 1].Alpha - line[i].Alpha) * (x - line[i].At) / (line[i + 1].At - line[i].At);
        }
    }

    private static readonly Geometry GlintShape =
        Frozen(Geometry.Parse("M0,-10 Q0,0 10,0 Q0,0 0,10 Q0,0 -10,0 Q0,0 0,-10Z"));

    private static readonly Brush GlintGlow = Frozen(new RadialGradientBrush
    {
        GradientStops =
        {
            new GradientStop(Color.FromArgb(200, 255, 244, 200), 0),
            new GradientStop(Color.FromArgb(90, 255, 244, 200), 0.35),
            new GradientStop(Color.FromArgb(0, 255, 244, 200), 1),
        },
    });

    /// <summary>A four-pointed glint: out in a blink as the sweep reaches its point, then dark until
    /// the next one.</summary>
    private static FrameworkElement Glint(RankGlint glint, RankBadgeTiming.Layers light, RankArtBox box, double width,
        List<(IAnimatable, DependencyProperty, AnimationTimeline)> anims)
    {
        var size = light.GlintSize * width;
        var shape = new Grid { Width = size, Height = size };
        shape.Children.Add(new Ellipse { Fill = GlintGlow, Margin = new Thickness(-size * 0.1) });
        shape.Children.Add(new Path { Data = GlintShape, Stretch = Stretch.Fill, Fill = Brushes.White });
        var scale = Place(shape, Layer.Glint, box.X + glint.X * box.Width, box.Y + glint.Y * box.Height, size, 0.15);
        var ease = RankBadgeTiming.EaseOut;
        AddTimed(anims, shape, UIElement.OpacityProperty,
            Keyframes(light.SweepSeconds, ease, (0, 0), (0.04, 1), (0.11, 0), (1, 0)), glint.DelaySeconds);
        AddScale(anims, scale, () => Keyframes(light.SweepSeconds, ease, (0, 0.15), (0.04, 1), (0.11, 0.45), (1, 0.45)),
            glint.DelaySeconds);
        return shape;
    }

    private static Brush EmberFill(int rgb1, int rgb2, int rgb3)
    {
        static Color Rgb(int hex, byte a = 255) => Color.FromArgb(a, (byte)(hex >> 16), (byte)(hex >> 8), (byte)hex);
        // The core takes the middle 40 %; the rest is its glow, painted instead of an effect per spark.
        return Frozen(new RadialGradientBrush
        {
            GradientStops =
            {
                new GradientStop(Rgb(rgb1), 0),
                new GradientStop(Rgb(rgb2), 0.18),
                new GradientStop(Rgb(rgb3), 0.32),
                new GradientStop(Rgb(rgb3, 120), 0.42),
                new GradientStop(Rgb(rgb3, 40), 0.68),
                new GradientStop(Rgb(rgb3, 0), 1),
            },
        });
    }

    private static readonly Brush ChimneyEmber = EmberFill(0xFFF2B0, 0xFFC25A, 0xFF9A2E);

    private static readonly Brush[] ImperialCinders =
        { EmberFill(0xFFF8DC, 0xFFD36A, 0xF0A52A), EmberFill(0xFBEFFF, 0xD08CFF, 0xA040F0) };

    private static readonly Brush[] SovereignCinders =
        { EmberFill(0xFFFFFF, 0xFF8A96, 0xFF2E46), EmberFill(0xFFFFFF, 0xFFB3BB, 0xFF4A5E), EmberFill(0xFFFFFF, 0xF1F4FA, 0xC9D2E2) };

    /// <summary>An ember out of a chimney: it climbs, drifts a little and shrinks away.</summary>
    private static FrameworkElement Ember(RankSpark spark, RankArtBox box, double width,
        List<(IAnimatable, DependencyProperty, AnimationTimeline)> anims)
        => Rising(spark, ChimneyEmber, box, width, RankBadgeTiming.EaseOut,
            opacity: new[] { (0.0, 0.0), (0.15, 1.0), (1.0, 0.0) },
            scale: new[] { (0.0, 0.6), (1.0, 0.25) },
            drift: new[] { (0.0, 0.0), (1.0, 1.0) },
            rise: new[] { (0.0, 0.0), (1.0, 1.0) }, anims);

    /// <summary>A cinder from behind the piece: it sways as it climbs, and dies near the top.</summary>
    private static FrameworkElement Cinder(RankSpark spark, RankAge age, RankArtBox box, double width,
        List<(IAnimatable, DependencyProperty, AnimationTimeline)> anims)
        => Rising(spark, (age == RankAge.Sovereign ? SovereignCinders : ImperialCinders)[spark.Tint], box, width,
            RankBadgeTiming.Linear,
            opacity: new[] { (0.0, 0.0), (0.10, 1.0), (0.60, 0.9), (0.82, 0.5), (1.0, 0.0) },
            scale: new[] { (0.0, 1.0), (0.35, 0.95), (0.60, 0.8), (1.0, 0.35) },
            drift: new[] { (0.0, 0.0), (0.35, 0.7), (0.60, 0.2), (1.0, 1.0) },
            rise: new[] { (0.0, 0.0), (0.35, 0.35), (0.60, 0.62), (1.0, 1.0) }, anims);

    private static FrameworkElement Rising(RankSpark spark, Brush fill, RankArtBox box, double width,
        (double, double, double, double) curve,
        (double At, double Value)[] opacity, (double At, double Value)[] scale,
        (double At, double Value)[] drift, (double At, double Value)[] rise,
        List<(IAnimatable, DependencyProperty, AnimationTimeline)> anims)
    {
        // The core is 40 % of the disc, so the disc is two and a half times the spark.
        var size = spark.Size * width * 2.5;
        var dot = new Ellipse { Width = size, Height = size, Fill = fill };
        var grow = Place(dot, Layer.Spark, box.X + spark.X * box.Width, box.Y + spark.Y * box.Height, size, scale[0].Value);
        var move = new TranslateTransform();
        dot.RenderTransform = new TransformGroup { Children = { grow, move } };

        var d = spark.DurationSeconds;
        (double, double)[] Times((double At, double Value)[] keys, double by) => Array.ConvertAll(keys, k => (k.At, k.Value * by));
        AddTimed(anims, dot, UIElement.OpacityProperty, Keyframes(d, curve, opacity), -spark.PhaseSeconds);
        AddScale(anims, grow, () => Keyframes(d, curve, scale), -spark.PhaseSeconds);
        AddTimed(anims, move, TranslateTransform.XProperty, Keyframes(d, curve, Times(drift, spark.Drift * width)), -spark.PhaseSeconds);
        AddTimed(anims, move, TranslateTransform.YProperty, Keyframes(d, curve, Times(rise, -spark.Rise * width)), -spark.PhaseSeconds);
        return dot;
    }

    /// <summary>Centres a shape on a point, dark and shrunk until its animation says otherwise.</summary>
    private static ScaleTransform Place(FrameworkElement shape, Layer tag, double x, double y, double size, double rest)
    {
        var scale = new ScaleTransform(rest, rest);
        shape.Tag = tag;
        shape.Opacity = 0;
        shape.RenderTransformOrigin = new Point(0.5, 0.5);
        shape.RenderTransform = scale;
        Canvas.SetLeft(shape, x - size / 2);
        Canvas.SetTop(shape, y - size / 2);
        return scale;
    }

    private static void AddScale(List<(IAnimatable, DependencyProperty, AnimationTimeline)> anims, ScaleTransform scale,
        Func<AnimationTimeline> timeline, double delaySeconds)
    {
        AddTimed(anims, scale, ScaleTransform.ScaleXProperty, timeline(), delaySeconds);
        AddTimed(anims, scale, ScaleTransform.ScaleYProperty, timeline(), delaySeconds);
    }

    private static T Frozen<T>(T freezable) where T : Freezable
    {
        freezable.Freeze();
        return freezable;
    }

    private static void AddTimed(List<(IAnimatable, DependencyProperty, AnimationTimeline)> anims, IAnimatable target,
        DependencyProperty property, AnimationTimeline timeline, double delaySeconds)
    {
        timeline.BeginTime = TimeSpan.FromSeconds(delaySeconds);
        anims.Add((target, property, timeline));
    }

    // ── Timelines ────────────────────────────────────────────────────────

    /// <summary>
    /// A looping key-frame animation whose segments each follow <paramref name="curve"/> — the
    /// way a CSS <c>@keyframes</c> applies its timing function between every pair of stops.
    /// Keys are (fraction of the cycle, value).
    /// </summary>
    private static DoubleAnimationUsingKeyFrames Keyframes(double seconds, (double X1, double Y1, double X2, double Y2) curve,
        params (double At, double Value)[] keys)
    {
        var cycle = TimeSpan.FromSeconds(seconds);
        var anim = new DoubleAnimationUsingKeyFrames { Duration = cycle, RepeatBehavior = RepeatBehavior.Forever };
        var spline = Spline(curve);
        for (var i = 0; i < keys.Length; i++)
        {
            var at = KeyTime.FromTimeSpan(TimeSpan.FromSeconds(seconds * keys[i].At));
            anim.KeyFrames.Add(i == 0
                ? new DiscreteDoubleKeyFrame(keys[i].Value, at)
                : new SplineDoubleKeyFrame(keys[i].Value, at, spline));
        }
        return anim;
    }

    private static KeySpline Spline((double X1, double Y1, double X2, double Y2) c)
        => new(c.X1, c.Y1, c.X2, c.Y2);

    private static Color White(double alpha) => Color.FromArgb((byte)Math.Round(Math.Clamp(alpha, 0, 1) * 255), 255, 255, 255);

    private static Brush Res(string key) => (Brush)Application.Current.FindResource(key);
}
