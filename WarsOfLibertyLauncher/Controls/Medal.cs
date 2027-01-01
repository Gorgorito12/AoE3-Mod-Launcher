using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WarsOfLibertyLauncher.Models.Multiplayer;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// One medal (docs/design/design_medallas, «Medallas v3»): a struck coin hanging from a striped ribbon, with
/// a shape behind it that says its metal — bronze a plain disc, silver a laurel, gold the cross of an
/// order, platinum its eight-pointed star under a crown. Promotion wears the laurel in the colours of
/// its age. A historical war has a painting on the coin and its years on a plaque.
///
/// <para>The same builder draws every size the design uses — 34 under the player's name, 54 in the
/// small notice, 64 on a tile and among the latest, 120 in the celebration — with every measure a
/// share of the coin's diameter.</para>
///
/// <para><b>Everything that does not change is one bitmap</b> (<see cref="Struck"/>), shared by the
/// medals that look alike: a page shows a hundred of them, and each would otherwise be some thirty
/// shapes and gradients. Only the pictogram, the progress on the rim and the years are drawn
/// live, so no text is ever part of a picture.</para>
///
/// <para><b>The metal is a CONIC gradient</b>, which WPF has no brush for. It is computed once per
/// metal and size into a small bitmap (<see cref="Conic"/>) and painted as an image: the same
/// stops, the same 200° start as the prototype's <c>conic-gradient(from 200deg, …)</c>.</para>
/// </summary>
public static class Medal
{
    /// <summary>The enamels, by group: [light, base, dark]. The first seven are design 121's table; the
    /// eighth, a dark steel, is the platinum feats' (2026-11-26), so their rim stands out on it.</summary>
    internal static readonly string[][] Enamels =
    {
        new[] { "#E0605A", "#A32D2D", "#4C1012" },
        new[] { "#5B9AF0", "#2456B0", "#0D2350" },
        new[] { "#F2BD5C", "#B47A14", "#4A2C04" },
        new[] { "#EE7FB4", "#A72D6E", "#48102E" },
        new[] { "#4FC48F", "#1F7A52", "#0A3323" },
        new[] { "#A987EE", "#6238B0", "#2A154F" },
        new[] { "#4CC3D6", "#187A8C", "#08343C" },
        new[] { "#8FA3BA", "#3B4B61", "#121A26" },
    };

    /// <summary>The enamel of a medal: its group's.</summary>
    private static string[] EnamelOf(Look look)
        => Enamels[Math.Clamp(look.Enamel, 0, Enamels.Length - 1)];

    /// <summary>The conic stops of each metal, and the colour its name and dot are drawn in.</summary>
    internal static (string[] Stops, string Main) MetalOf(string? metal) => metal switch
    {
        "g" => (new[] { "#8A6420", "#F6DF9E", "#C4973D", "#FFF3CF", "#A87B2A", "#F6DF9E", "#8A6420" }, "#F3D995"),
        "s" => (new[] { "#6F7F93", "#F4F8FC", "#A9B8C9", "#FFFFFF", "#8696AA", "#E6EDF5", "#6F7F93" }, "#E6EDF5"),
        // Platinum (the feats): white with a cold cyan and lavender sheen, so it never reads as silver.
        "p" => (new[] { "#4B6A8F", "#E8F6FF", "#8FD3F0", "#FFFFFF", "#9C8FE0", "#D6F0FF", "#4B6A8F" }, "#BFE6FF"),
        _ => (new[] { "#6E3D1A", "#F0B98A", "#A8602C", "#FFD9B8", "#8A4C22", "#E3A271", "#6E3D1A" }, "#E3A271"),
    };

    public enum RimKind { Metal, Age, Progress, Faint }

    /// <summary>What stands behind the coin, which is what tells the metals apart.</summary>
    internal enum Plate { None, Laurel, Cross, Star }

    /// <summary>What one medal shows.</summary>
    /// <param name="Art">The medal's id when it may have a painting (<see cref="AchievementArt"/>).</param>
    public sealed record Look(
        string Icon,
        int Enamel,
        bool Earned,
        string Metal = "b",
        RankAge? Age = null,
        double Progress = -1,
        string? Art = null);

    /// <summary>An earned medal, as the server names it.</summary>
    internal static Look LookOf(MedalRef medal, RankAge? age)
        => new(medal.Icon, medal.Enamel, true, medal.Metal, age, Art: medal.Id);

    /// <summary>The whole medal's box, ribbon included, for a coin <paramref name="size"/> across.</summary>
    internal static Size BoxOf(double size) => new(Math.Round(size * PlateShare), Math.Round(size * 1.93));

    /// <summary>The middle of the coin inside <see cref="BoxOf"/>.</summary>
    internal static Point CoinCentre(double size)
    {
        double half = BoxOf(size).Width / 2;
        return new Point(half, size * PlateTop + half);
    }

    /// <summary>The plate behind the coin, across, over the coin's diameter.</summary>
    private const double PlateShare = 1.36;

    /// <summary>Where the plate starts, under the ribbon.</summary>
    private const double PlateTop = 0.5;

    /// <summary>Pearls and rays are mud on a small coin.</summary>
    private const double FineWorkFrom = 50;

    /// <summary>The years are not legible on a smaller plaque.</summary>
    private const double PlaqueFrom = 60;

    /// <summary>A medal whose coin is <paramref name="size"/> across, hanging from its ribbon.
    /// <paramref name="celebrated"/>: the wider golden light of the "unlocked" card.</summary>
    public static FrameworkElement Build(Look look, double size, bool celebrated = false)
    {
        if (RankMedals.RankOf(look.Art) is { } rank)
            return BuildRank(rank, RankMedals.IsTeam(look.Art), look.Earned, size, celebrated);

        var box = BoxOf(size);
        var centre = CoinCentre(size);
        bool painted = AchievementPictures.Coin(look.Art, look.Earned, PixelsFor(size)) != null;
        var root = new Grid { Width = box.Width, Height = box.Height, IsHitTestVisible = false };

        double pad = PadOf(celebrated);
        var picture = new Image
        {
            Source = Struck(look with { Icon = "", Progress = -1, Art = painted ? look.Art : null }, PlateOf(look), size, celebrated),
            Width = box.Width + 2 * pad,
            Height = box.Height + 2 * pad,
            Margin = new Thickness(-pad),
            Stretch = Stretch.Fill,
        };
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        root.Children.Add(picture);

        if (RimOf(look) == RimKind.Progress && ProgressRim(centre, size, Math.Clamp(look.Progress, 0, 1)) is { } rim)
            root.Children.Add(rim);

        if (!painted)
        {
            double iconSize = Math.Round(size * 0.44);
            var icon = Pictogram(look.Icon, iconSize, look.Earned ? TonesOf(look).Light : "#8C9CB1", relief: true, lit: look.Earned);
            icon.HorizontalAlignment = HorizontalAlignment.Left;
            icon.VerticalAlignment = VerticalAlignment.Top;
            icon.Margin = new Thickness(centre.X - iconSize / 2, centre.Y - iconSize / 2, 0, 0);
            root.Children.Add(icon);
        }
        else if (size >= PlaqueFrom)
        {
            root.Children.Add(YearsPlaque(look, size));
        }
        return root;
    }

    /// <summary>
    /// The medal of a rank is the rank's own badge, with no coin and no ribbon, in the same box as
    /// every other medal and in the middle of it. The shield has one size on every rank, as it does
    /// everywhere else, and a team's pair is drawn a little smaller so it takes the same room.
    /// </summary>
    private static FrameworkElement BuildRank(RankAge rank, bool team, bool earned, double size, bool celebrated)
    {
        var box = BoxOf(size);
        double width = Math.Round(size * (team ? 0.76 : 0.9));
        var extent = RankBadge.MedalExtent(rank, team, width);
        var badge = RankBadge.BuildMedal(rank, team, width, earned, animated: celebrated);
        badge.HorizontalAlignment = HorizontalAlignment.Left;
        badge.VerticalAlignment = VerticalAlignment.Top;
        // Negative margins are fine here: the ornaments are painted past the box, never laid out.
        badge.Margin = new Thickness(
            box.Width / 2 - (extent.X + extent.Width / 2), box.Height / 2 - (extent.Y + extent.Height / 2), 0, 0);
        var root = new Grid { Width = box.Width, Height = box.Height, IsHitTestVisible = false };
        root.Children.Add(badge);
        return root;
    }

    /// <summary>The middle of what a medal shows, inside <see cref="BoxOf"/>: where its light comes from.</summary>
    internal static Point FocusOf(Look look, double size)
        => RankMedals.RankOf(look.Art) != null ? new Point(BoxOf(size).Width / 2, BoxOf(size).Height / 2) : CoinCentre(size);

    /// <summary>What stands behind the coin. Promotion's metal changes with its age, so it always
    /// wears the laurel.</summary>
    internal static Plate PlateOf(Look look) => look.Icon == "promotion" || look.Age != null ? Plate.Laurel : look.Metal switch
    {
        "s" => Plate.Laurel,
        "g" => Plate.Cross,
        "p" => Plate.Star,
        _ => Plate.None,
    };

    /// <summary>The three tones of a medal's metal, or of its age.</summary>
    private static (string Main, string Light, string Dark) TonesOf(Look look)
    {
        if (look.Age is { } age)
        {
            var (main, light) = RankAgeColors.Of(age);
            return (main, light, main);
        }
        return (MetalOf(look.Metal).Main, look.Metal switch { "g" => "#FFF3CF", "s" or "p" => "#FFFFFF", _ => "#FFD9B8" },
            look.Metal switch { "g" => "#8A6420", "s" => "#6F7F93", "p" => "#4B6A8F", _ => "#6E3D1A" });
    }

    // ── The struck part: one bitmap for every medal that looks the same ─────

    private static readonly ConcurrentDictionary<(Look Look, Plate Plate, double Size, bool Celebrated), BitmapSource> s_struck = new();

    /// <summary>Room around the medal for the light it gives off.</summary>
    internal static double PadOf(bool celebrated) => celebrated ? 34 : 16;

    /// <summary>
    /// The ribbon, the plate and the coin without its pictogram, at twice the size it is drawn at.
    /// </summary>
    /// <remarks>The medal in big is one at a time and some 700 KB: kept, a look through all of them would
    /// leave 50 MB behind.</remarks>
    private static BitmapSource Struck(Look look, Plate behind, double size, bool celebrated)
        => size > KeptUpTo && !celebrated ? Strike(look, behind, size, celebrated)
            : s_struck.GetOrAdd((look, behind, size, celebrated), _ => Strike(look, behind, size, celebrated));

    private const double KeptUpTo = 96;

    private static BitmapSource Strike(Look look, Plate behind, double size, bool celebrated)
    {
        var box = BoxOf(size);
        double pad = PadOf(celebrated);
        var root = new ContainerVisual { Offset = new Vector(pad, pad) };
        root.Children.Add(Drawn(dc => DrawHanger(dc, look, size)));
        if (behind != Plate.None)
        {
            var plate = Drawn(dc => DrawPlate(dc, look, behind, size));
            plate.Offset = new Vector(0, size * PlateTop);
            plate.Effect = new DropShadowEffect { Color = Colors.Black, Opacity = 0.5, ShadowDepth = 2, Direction = 270, BlurRadius = 6 };
            root.Children.Add(plate);
        }
        root.Children.Add(Drawn(dc => DrawCoin(dc, look, size, celebrated)));

        var bitmap = new RenderTargetBitmap((int)Math.Ceiling((box.Width + 2 * pad) * 2), (int)Math.Ceiling((box.Height + 2 * pad) * 2),
            192, 192, PixelFormats.Pbgra32);
        bitmap.Render(root);
        bitmap.Freeze();
        return bitmap;
    }

    private static DrawingVisual Drawn(Action<DrawingContext> draw)
    {
        var visual = new DrawingVisual();
        using var dc = visual.RenderOpen();
        draw(dc);
        return visual;
    }

    private static readonly string[] GreyMetal = { "#56657A", "#3A4658" };

    /// <summary>The metal of the bars and the crown: light above, dark below.</summary>
    private static Brush MetalBrush(Look look)
    {
        if (!look.Earned) return Vertical((Hex(GreyMetal[0]), 0), (Hex(GreyMetal[1]), 1));
        var (main, light, dark) = TonesOf(look);
        return Vertical((Hex(light), 0), (Hex(main), 0.5), (Hex(dark), 1));
    }

    /// <summary>The ribbon between its two bars, and the link the coin hangs from.</summary>
    private static void DrawHanger(DrawingContext dc, Look look, double d)
    {
        double cx = BoxOf(d).Width / 2;
        var enamel = EnamelOf(look).Select(Hex).ToArray();
        var ribbon = new Rect(cx - d * 0.22, d * 0.04, d * 0.44, d * 0.41);

        dc.PushOpacity(look.Earned ? 1 : 0.3);
        var stripes = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        foreach (var (from, to, tone) in new[] { (0.0, 0.12, 2), (0.12, 0.34, 1), (0.34, 0.66, 0), (0.66, 0.88, 1), (0.88, 1.0, 2) })
        {
            stripes.GradientStops.Add(new GradientStop(enamel[tone], from));
            stripes.GradientStops.Add(new GradientStop(enamel[tone], to));
        }
        dc.DrawRectangle(stripes, null, ribbon);
        dc.DrawRectangle(Vertical((White(0.16), 0), (White(0), 0.3), (Black(0), 0.3), (Black(0.38), 1)), null, ribbon);
        dc.DrawRectangle(null, new Pen(new SolidColorBrush(Black(0.4)), 0.5), Rect.Inflate(ribbon, -0.25, -0.25));
        dc.Pop();

        var metal = MetalBrush(look);
        Bar(new Rect(cx - d * 0.27, 0, d * 0.54, d * 0.085));

        double thick = d * 0.04;
        var link = new Rect(cx - d * 0.075, d * 0.44, d * 0.15, d * 0.309);
        link.Inflate(-thick / 2, -thick / 2);
        double round = d * 0.075 - thick / 2;
        // The grey coin lets light through, so the link ends where the coin begins.
        var coin = new EllipseGeometry(CoinCentre(d), d / 2, d / 2);
        dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(BoxOf(d))), coin));
        dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Black(0.35)), thick + 0.8), Rect.Offset(link, 0, 0.8), round, round);
        dc.DrawRoundedRectangle(null, new Pen(new SolidColorBrush(Hex(look.Earned ? TonesOf(look).Main : GreyMetal[0])), thick), link, round, round);
        dc.Pop();

        Bar(new Rect(cx - d * 0.25, d * 0.43, d * 0.5, d * 0.07));

        void Bar(Rect r)
        {
            double corner = Math.Min(2, r.Height / 2);
            dc.DrawRoundedRectangle(new SolidColorBrush(Black(0.3)), null, Rect.Inflate(Rect.Offset(r, 0, 1), 0.6, 0.6), corner, corner);
            dc.DrawRoundedRectangle(metal, new Pen(new SolidColorBrush(Black(0.35)), 0.5), Rect.Inflate(r, -0.25, -0.25), corner, corner);
        }
    }

    /// <summary>The laurel, the cross or the star, in a box <see cref="PlateShare"/> coins across; the
    /// crown stands on the star's top point.</summary>
    private static void DrawPlate(DrawingContext dc, Look look, Plate plate, double d)
    {
        double w = BoxOf(d).Width;
        var box = new Rect(0, 0, w, w);
        var (main, light, dark) = TonesOf(look);
        bool on = look.Earned;
        switch (plate)
        {
            case Plate.Laurel:
                if (AchievementPictures.Laurel(LaurelOf(look), (int)Math.Ceiling(LaurelRect(w).Width * 2)) is { } laurel)
                    dc.DrawImage(laurel, LaurelRect(w));
                break;
            case Plate.Cross:
                dc.DrawGeometry(on ? CssLinear(box, 145, (main, 0), (dark, 1)) : new SolidColorBrush(White(0.09)), null, Burst(w, 24, 43.5, 39));
                var cross = new List<(double, double)>();
                foreach (double turn in new[] { 0.0, 90, 180, 270 })
                    cross.AddRange(new[] { (34, turn - 12), (50, turn - 19), (45.5, turn), (50, turn + 19), (34, turn + 12), (30, turn + 45) });
                dc.DrawGeometry(on ? CssLinear(box, 145, (light, 0), (main, 0.45), (dark, 1)) : new SolidColorBrush(Hex("#26364E")),
                    null, Polygon(w, cross));
                break;
            case Plate.Star:
                dc.DrawGeometry(on ? CssLinear(box, 145, (light, 0), (main, 0.42), (dark, 1)) : new SolidColorBrush(White(0.09)),
                    null, Burst(w, 8, 50, 40.5, 44, 40.5));
                dc.DrawGeometry(on ? CssLinear(box, 325, (light, 0), (main, 0.45), (dark, 1)) : new SolidColorBrush(Hex("#17253B")),
                    null, Burst(w, 8, 44, 35.6, 38.7, 35.6));
                var crown = new Rect(w / 2 - d * 0.21, d * (0.305 - PlateTop), d * 0.42, d * 0.24);
                var points = new[] { (0, 100), (0, 28), (19, 62), (34, 6), (50, 56), (66, 6), (81, 62), (100, 28), (100, 100) };
                dc.DrawGeometry(MetalBrush(look), null, Closed(points.Select(p =>
                    new Point(crown.X + crown.Width * p.Item1 / 100, crown.Y + crown.Height * p.Item2 / 100))));
                break;
        }
    }

    /// <summary>The laurel's picture for a medal: the grey one until it is won, then the one of its
    /// age, and silver for every other medal that wears one.</summary>
    internal static string LaurelOf(Look look) => !look.Earned ? "unearned" : look.Age switch
    {
        RankAge.Colonial => "colonial",
        RankAge.Fortress => "fortress",
        RankAge.Industrial => "industrial",
        RankAge.Imperial => "imperial",
        RankAge.Sovereign => "sovereign",
        _ => "silver",
    };

    /// <summary>Where the picture goes in a plate <paramref name="w"/> across: 1.24 times as wide and
    /// centred on it. Its leaves reach some 5 % past the plate, inside <see cref="PadOf"/>.</summary>
    internal static Rect LaurelRect(double w) => new(-0.12 * w, -0.12 * w, 1.24 * w, 1.24 * w);

    /// <summary>The coin: its light, the rim, the groove, the enamel or the painting, the pearls.</summary>
    private static void DrawCoin(DrawingContext dc, Look look, double d, bool celebrated)
    {
        var c = CoinCentre(d);
        double r = d / 2;
        bool on = look.Earned;
        var (main, light, _) = TonesOf(look);

        // ---- its shadow, and the light of its metal
        if (!on) Halo(dc, c + new Vector(0, 2), r, 3, Black(0.3));
        else if (celebrated)
        {
            Halo(dc, c + new Vector(0, 6), r, 9, Black(0.5));
            Halo(dc, c, r, 17, Color.FromArgb(128, 246, 223, 158));
        }
        else
        {
            Halo(dc, c + new Vector(0, 4), r, 6, Black(0.45));
            var glow = Hex(main);
            Halo(dc, c, r, 9, Color.FromArgb(0x66, glow.R, glow.G, glow.B));
        }

        // ---- the rim, lit from above
        Brush rim = !on ? new SolidColorBrush(White(0.13))
            : new ImageBrush(Conic(look.Age != null ? new[] { main, light, main, light, main } : MetalOf(look.Metal).Stops, 200, PixelsFor(d)));
        dc.DrawEllipse(rim, null, c, r, r);
        dc.DrawGeometry(new SolidColorBrush(White(on ? 0.75 : 0.15)), null, Crescent(c, r, 1));
        dc.DrawGeometry(new SolidColorBrush(Black(0.28)), null, Crescent(c, r, -2));
        dc.DrawGeometry(new SolidColorBrush(Black(0.16)), null, Crescent(c, r, -3.4));

        // ---- the groove, and the face inside it
        double face = r - FaceInset(d);
        dc.DrawEllipse(new SolidColorBrush(Black(0.6)), null, c, face + GrooveWidth, face + GrooveWidth);
        var square = new Rect(c.X - face, c.Y - face, 2 * face, 2 * face);
        var picture = AchievementPictures.Coin(look.Art, on, PixelsFor(d));
        if (picture != null)
        {
            dc.DrawEllipse(new ImageBrush(picture) { Stretch = Stretch.Fill }, null, c, face, face);
            dc.DrawEllipse(Around(c, face * Root2, (Black(0), 0.52), (Black(0.5), 1)), null, c, face, face);
        }
        else
        {
            var tones = on ? EnamelOf(look) : new[] { "#1A2A42", "#101D30", "#0B1524" };
            // CSS sizes a circle to the farthest corner of its box.
            double reach = 2 * face * Math.Sqrt(0.66 * 0.66 + 0.74 * 0.74);
            dc.DrawEllipse(Around(new Point(square.X + square.Width * 0.34, square.Y + square.Height * 0.26), reach,
                (Hex(tones[0]), 0), (Hex(tones[1]), on ? 0.46 : 0.6), (Hex(tones[2]), 1)), null, c, face, face);
            if (d >= FineWorkFrom)
            {
                double full = 0.2 * (on ? 1 : 0.25);
                dc.DrawGeometry(Around(c, face * Root2, (White(0), 0.26), (White(full), 1)), null, Wedges(c, face));
            }
        }
        // The face sits lower than the rim: a shadow falls on it from above.
        dc.DrawEllipse(Around(c + new Vector(0, 2), face, (Black(0), Math.Max(0, 1 - 7 / face)), (Black(0.42), 1), (Black(0.55), 1.1)), null, c, face, face);
        var lip = on ? Hex(light) : Colors.White;
        dc.DrawEllipse(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(on ? 0xCC : 0x1A), lip.R, lip.G, lip.B)), 1.5), c, face - 0.75, face - 0.75);

        if (d >= FineWorkFrom)
        {
            // Fifty pearls: the design's 4.35 % step, closed into a whole number of them.
            var bead = on ? Hex(light) : Colors.White;
            var fill = new SolidColorBrush(Color.FromArgb((byte)(on ? 230 : 28), bead.R, bead.G, bead.B));
            double ring = face - d * 0.046, pearl = d * 0.0085;
            for (int i = 0; i < 50; i++)
            {
                double a = i * 2 * Math.PI / 50;
                dc.DrawEllipse(fill, null, new Point(c.X + ring * Math.Sin(a), c.Y - ring * Math.Cos(a)), pearl, pearl);
            }
        }

        double gloss = picture != null ? (on ? 0.22 : 0.04) : (on ? 0.3 : 0.05);
        dc.DrawEllipse(CssLinear(square, 150, (White(gloss), 0), (White(0), 0.46)), null, c, face, face);
    }

    /// <summary>From the coin's edge to its face.</summary>
    private static double FaceInset(double d) => d * 0.105;

    private const double GrooveWidth = 1.5;

    /// <summary>From the middle of a circle to the corner of its box, where a CSS gradient ends.</summary>
    private const double Root2 = 1.41421356;

    // ── Shapes and brushes ─────────────────────────────────────────────────

    /// <summary>A blurred disc under a disc: only what shows round it, as the blur would fade it.</summary>
    private static void Halo(DrawingContext dc, Point c, double r, double sigma, Color colour)
    {
        double reach = r + 2.2 * sigma;
        Color At(double share) => Color.FromArgb((byte)Math.Round(colour.A * share), colour.R, colour.G, colour.B);
        dc.DrawEllipse(Around(c, reach, (At(0.8), Math.Max(0, r - sigma) / reach), (At(0.5), r / reach), (At(0.31), (r + 0.5 * sigma) / reach),
            (At(0.16), (r + sigma) / reach), (At(0.07), (r + 1.5 * sigma) / reach), (At(0), 1)), null, c, reach, reach);
    }

    /// <summary>What an inset shadow moved <paramref name="shift"/> down leaves uncovered at the top;
    /// a negative one, at the bottom.</summary>
    private static Geometry Crescent(Point c, double r, double shift)
    {
        var g = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(c, r, r), new EllipseGeometry(c + new Vector(0, shift), r, r));
        g.Freeze();
        return g;
    }

    /// <summary>Thirty-six rays, five degrees on and five off.</summary>
    private static Geometry Wedges(Point c, double r)
    {
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            for (int i = 0; i < 36; i++)
            {
                double a = i * 10 * Math.PI / 180, b = (i * 10 + 5) * Math.PI / 180;
                ctx.BeginFigure(c, true, true);
                ctx.LineTo(new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a)), false, false);
                ctx.ArcTo(new Point(c.X + r * Math.Sin(b), c.Y - r * Math.Cos(b)), new Size(r, r), 0, false, SweepDirection.Clockwise, false, false);
            }
        }
        g.Freeze();
        return g;
    }

    /// <summary>A star of <paramref name="points"/> repeats of these radii, in % of its box.</summary>
    private static Geometry Burst(double w, int points, params double[] radii)
        => Polygon(w, Enumerable.Range(0, points * radii.Length).Select(i => (radii[i % radii.Length], i * 360.0 / (points * radii.Length))));

    /// <summary>A polygon given as (radius in %, degrees from the top).</summary>
    private static Geometry Polygon(double w, IEnumerable<(double Radius, double Degrees)> corners)
        => Closed(corners.Select(p => new Point(w * (0.5 + p.Radius / 100 * Math.Sin(p.Degrees * Math.PI / 180)),
            w * (0.5 - p.Radius / 100 * Math.Cos(p.Degrees * Math.PI / 180)))));

    private static Geometry Closed(IEnumerable<Point> points)
    {
        var all = points.ToList();
        var g = new StreamGeometry();
        using (var ctx = g.Open())
        {
            ctx.BeginFigure(all[0], true, true);
            ctx.PolyLineTo(all.Skip(1).ToList(), false, false);
        }
        g.Freeze();
        return g;
    }

    /// <summary>CSS's <c>linear-gradient(angle, …)</c> over a box: the line runs through its middle and
    /// is as long as the corners need.</summary>
    private static Brush CssLinear(Rect box, double degrees, params (object Colour, double At)[] stops)
    {
        double a = degrees * Math.PI / 180, sin = Math.Sin(a), cos = Math.Cos(a);
        double half = (Math.Abs(box.Width * sin) + Math.Abs(box.Height * cos)) / 2;
        var c = new Point(box.X + box.Width / 2, box.Y + box.Height / 2);
        var brush = new LinearGradientBrush
        {
            MappingMode = BrushMappingMode.Absolute,
            StartPoint = new Point(c.X - sin * half, c.Y + cos * half),
            EndPoint = new Point(c.X + sin * half, c.Y - cos * half),
        };
        foreach (var (colour, at) in stops) brush.GradientStops.Add(new GradientStop(colour is Color col ? col : Hex((string)colour), at));
        brush.Freeze();
        return brush;
    }

    private static Brush Vertical(params (Color Colour, double At)[] stops)
    {
        var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
        foreach (var (colour, at) in stops) brush.GradientStops.Add(new GradientStop(colour, at));
        brush.Freeze();
        return brush;
    }

    private static Brush Around(Point c, double radius, params (Color Colour, double At)[] stops)
    {
        var brush = new RadialGradientBrush { MappingMode = BrushMappingMode.Absolute, Center = c, GradientOrigin = c, RadiusX = radius, RadiusY = radius };
        foreach (var (colour, at) in stops) brush.GradientStops.Add(new GradientStop(colour, at));
        brush.Freeze();
        return brush;
    }

    private static Color White(double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), 255, 255, 255);
    private static Color Black(double alpha) => Color.FromArgb((byte)Math.Round(alpha * 255), 0, 0, 0);

    // ── The live part ──────────────────────────────────────────────────────

    /// <summary>The war's years on a small bar over the coin's foot, like a battle clasp.</summary>
    private static FrameworkElement YearsPlaque(Look look, double size)
    {
        var years = new TextBlock
        {
            Text = AchievementArt.Of(look.Art)!.Years,
            FontFamily = new FontFamily("Consolas"),
            FontWeight = FontWeights.Bold,
            FontSize = size * 0.128,
            Foreground = new SolidColorBrush(Hex(look.Earned ? "#2B1C0A" : "#C3D2E5")),
            VerticalAlignment = VerticalAlignment.Center,
        };
        var (main, light, dark) = TonesOf(look);
        return new Border
        {
            Height = Math.Round(size * 0.21),
            Padding = new Thickness(size * 0.1, 0, size * 0.1, 0),
            Margin = new Thickness(0, Math.Round(size * 1.533), 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            CornerRadius = new CornerRadius(Math.Max(2, size * 0.033)),
            BorderThickness = new Thickness(1),
            BorderBrush = new SolidColorBrush(Black(0.45)),
            Background = look.Earned
                ? Vertical((Hex(light), 0), (Hex(main), 0.55), (Hex(dark), 1))
                : Vertical((Hex(GreyMetal[0]), 0), (Hex(GreyMetal[1]), 1)),
            Child = years,
        };
    }

    /// <summary>Which rim a medal wears: its metal (or its age) once earned, its progress while a
    /// count is under way, a faint ring otherwise.</summary>
    internal static RimKind RimOf(Look look)
        => look.Earned ? (look.Age != null ? RimKind.Age : RimKind.Metal)
         : look.Progress >= 0 ? RimKind.Progress : RimKind.Faint;

    /// <summary>The pictogram the server names, drawn as one round-capped stroke; the shield for a
    /// name this launcher does not know. In <paramref name="relief"/> it stands out of the coin: a
    /// shadow under it and, once <paramref name="lit"/>, a light along its upper edge.</summary>
    public static FrameworkElement Pictogram(string? icon, double size, string ink, bool relief = false, bool lit = false)
    {
        var data = Application.Current?.TryFindResource(IconKey(icon)) as Geometry
                ?? Application.Current?.TryFindResource("AchvIconShield") as Geometry
                ?? Geometry.Empty;
        var canvas = new Canvas { Width = 20, Height = 20 };
        if (relief)
        {
            canvas.Children.Add(Stroke(Black(lit ? 0.75 : 0.5), lit ? 1.4 : 1));
            if (lit) canvas.Children.Add(Stroke(White(0.4), -0.6));
        }
        canvas.Children.Add(Stroke(Hex(ink), 0));
        return new Viewbox { Width = size, Height = size, Child = canvas, Stretch = Stretch.Uniform };

        // Offsets are in pixels of the medal; the drawing is 20 units across.
        Path Stroke(Color colour, double down) => new()
        {
            Data = data,
            Stroke = new SolidColorBrush(colour),
            StrokeThickness = 1.9,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            RenderTransform = down == 0 ? Transform.Identity : new TranslateTransform(0, down * 20 / size),
        };
    }

    /// <summary>"AchvIconTrophy" for "trophy"; Promotion's coin is the shield, as the prototype draws it.</summary>
    internal static string IconKey(string? icon)
    {
        string name = string.IsNullOrWhiteSpace(icon) || icon == "promotion" ? "shield" : icon!;
        return "AchvIcon" + char.ToUpperInvariant(name[0]) + name[1..];
    }

    /// <summary>The filled share of a rim, from twelve o'clock clockwise, in the progress blue.</summary>
    private static Shape? ProgressRim(Point c, double size, double fraction)
    {
        if (fraction <= 0) return null;
        double outer = size / 2, inner = outer - FaceInset(size) + GrooveWidth;
        Geometry ring;
        if (fraction >= 0.999)
        {
            ring = new CombinedGeometry(GeometryCombineMode.Exclude, new EllipseGeometry(c, outer, outer), new EllipseGeometry(c, inner, inner));
        }
        else
        {
            double angle = fraction * 2 * Math.PI;
            Point On(double r, double a) => new(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a));
            var arc = new StreamGeometry();
            using (var g = arc.Open())
            {
                g.BeginFigure(On(outer, 0), true, true);
                g.ArcTo(On(outer, angle), new Size(outer, outer), 0, fraction > 0.5, SweepDirection.Clockwise, false, false);
                g.LineTo(On(inner, angle), false, false);
                g.ArcTo(On(inner, 0), new Size(inner, inner), 0, fraction > 0.5, SweepDirection.Counterclockwise, false, false);
            }
            ring = arc;
        }
        ring.Freeze();
        return new Path { Data = ring, Fill = new SolidColorBrush(Hex("#8FB8E8")) };
    }

    private static readonly ConcurrentDictionary<string, BitmapSource> s_conics = new();

    /// <summary>
    /// A conic gradient as a square bitmap: <paramref name="stops"/> spread evenly round the
    /// circle starting <paramref name="fromDeg"/> clockwise from twelve o'clock, CSS's convention.
    /// Cached and frozen, so a page of forty medals computes each metal once per size.
    /// </summary>
    internal static BitmapSource Conic(string[] stops, double fromDeg, int pixels)
    {
        string key = string.Join(",", stops) + "|" + fromDeg + "|" + pixels;
        return s_conics.GetOrAdd(key, _ =>
        {
            var colours = stops.Select(Hex).ToArray();
            int n = pixels;
            var data = new byte[n * n * 4];
            double c = (n - 1) / 2.0;
            for (int y = 0; y < n; y++)
            {
                for (int x = 0; x < n; x++)
                {
                    // Angle clockwise from twelve o'clock, then the start offset, as CSS measures it.
                    double deg = Math.Atan2(x - c, c - y) * 180 / Math.PI;
                    double t = ((deg - fromDeg) % 360 + 360) % 360 / 360.0;
                    double pos = t * (colours.Length - 1);
                    int i = Math.Min((int)pos, colours.Length - 2);
                    double f = pos - i;
                    var a = colours[i];
                    var b = colours[i + 1];
                    int o = (y * n + x) * 4;
                    data[o] = (byte)(a.B + (b.B - a.B) * f);
                    data[o + 1] = (byte)(a.G + (b.G - a.G) * f);
                    data[o + 2] = (byte)(a.R + (b.R - a.R) * f);
                    data[o + 3] = 255;
                }
            }
            var bitmap = BitmapSource.Create(n, n, 96, 96, PixelFormats.Bgra32, null, data, n * 4);
            bitmap.Freeze();
            return bitmap;
        });
    }

    /// <summary>The bitmap size for a coin: twice its width for a sharp rim on a 200 % screen.</summary>
    private static int PixelsFor(double size) => Math.Clamp((int)Math.Ceiling(size * 2), 16, 300);

    internal static Color Hex(string hex) => (Color)ColorConverter.ConvertFromString(hex);
}
