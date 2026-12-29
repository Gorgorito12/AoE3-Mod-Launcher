using System;
using System.Collections.Generic;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// One rank's picture and where things sit on it, in the picture's own pixels
/// (<c>docs/design/design_insignias_imagenes</c>, 132).
/// </summary>
/// <param name="File">The file under <c>Assets/Badges</c>.</param>
/// <param name="ShieldX">The centre of the SHIELD, which goes to the centre of the badge's box. It is
/// not the picture's centre: a crown or a chimney makes the picture taller above it.</param>
/// <param name="NumeralX">Where the centre of the number goes.</param>
/// <param name="Ink">The number's colour, as "#RRGGBB".</param>
public sealed record RankArt(
    string File, int Width, int Height,
    double ShieldX, double ShieldY,
    double NumeralX, double NumeralY,
    string Ink);

/// <summary>Where a badge's picture is drawn, in DIPs from the top left of the badge's own box. X and
/// Y are zero or negative: the ornaments reach past the box.</summary>
public readonly record struct RankArtBox(double X, double Y, double Width, double Height);

/// <summary>
/// The seven pictures of the rank badges, and the arithmetic that places them. No WPF, so it is
/// tested rather than trusted; <see cref="Controls.RankBadge"/> draws from it.
///
/// <para><b>The SHIELD is what has the same size on every rank, not the picture.</b> A badge takes a
/// box of width × width·7/6 in its row, as it always has, and the picture is scaled by width / 262
/// with its shield's centre on the box's centre. A Sovereign's crown and rays are therefore painted
/// outside the box, over whatever gap the row keeps.</para>
/// </summary>
public static class RankBadgeArt
{
    /// <summary>The picture pixels that make up one badge width.</summary>
    public const double WidthUnits = 262;

    /// <summary>The number never gets smaller than this. The design's scale would write a two-digit
    /// place at 5 px on a 20-px badge, which nobody can read.</summary>
    public const double MinNumeralSize = 7;

    /// <summary>Under this width a badge throws no sparks (138b): they would be under a pixel.</summary>
    public const double SparksFromWidth = 34;

    private static readonly IReadOnlyDictionary<RankAge, RankArt> Table = new Dictionary<RankAge, RankArt>
    {
        [RankAge.Nomad] = new("nomad.png", 303, 345, 151.5, 172.5, 151.5, 172.5, "#C9A77E"),
        [RankAge.Discovery] = new("discovery.png", 283, 330, 141.5, 165, 143, 154, "#ABB296"),
        [RankAge.Colonial] = new("colonial.png", 282, 343, 141, 171.5, 142, 161, "#FEA244"),
        [RankAge.Fortress] = new("fortress.png", 289, 345, 144.5, 172.5, 147.5, 168, "#72EDFD"),
        [RankAge.Industrial] = new("industrial.png", 329, 409, 164.1, 213.7, 164.1, 207, "#FEC237"),
        [RankAge.Imperial] = new("imperial.png", 357, 449, 178.5, 235.3, 178.5, 246.6, "#FDCD59"),
        [RankAge.Sovereign] = new("sovereign.png", 435, 503, 217.5, 284, 218, 288, "#FFFFFF"),
    };

    public static RankArt Of(RankAge age) => Table[age];

    /// <summary>Where the picture goes on a badge <paramref name="width"/> wide and
    /// <paramref name="height"/> tall.</summary>
    public static RankArtBox Place(RankAge age, double width, double height)
    {
        var art = Of(age);
        var k = width / WidthUnits;
        return new RankArtBox(width / 2 - art.ShieldX * k, height / 2 - art.ShieldY * k, art.Width * k, art.Height * k);
    }

    /// <summary>How far the picture reaches past each side of the badge's box, for a place that has
    /// to leave it room: a title beside it, the edge of a card above it.</summary>
    public static (double Left, double Top, double Right, double Bottom) Overhang(RankAge age, double width)
    {
        var height = width * 7 / 6;
        var box = Place(age, width, height);
        return (Math.Max(0, -box.X), Math.Max(0, -box.Y),
            Math.Max(0, box.X + box.Width - width), Math.Max(0, box.Y + box.Height - height));
    }

    /// <summary>
    /// The badge that goes on the edge of a photo this wide: three quarters of it, in every list (the
    /// maintainer, 2026-12-29). Each list had a size of its own, from 47 % to 91 %, so the same badge
    /// looked lost on one page and as big as the face on the next. The big pictures and the notices keep
    /// theirs. Under 15 px the mark cannot be read.
    /// </summary>
    public static double WidthOn(double photo) => Math.Max(15, Math.Round(photo * 0.75));

    /// <summary>The least that is left between what sticks out of a badge and the text beside it.</summary>
    public const double ClearOfText = 4;

    /// <summary>
    /// The gap between a badge and the TEXT beside it: <paramref name="gap"/>, or more when the rank's
    /// ornaments would come too close to it. A Sovereign's rays reach a third of its width past the
    /// box, so a gap of 6 to 8 px left them on the player's name. Every rank keeps its own ornament's
    /// room; the plain shields keep the page's gap.
    /// </summary>
    public static double GapToText(RankAge age, double width, double gap)
    {
        var o = Overhang(age, width);
        return Math.Max(gap, Math.Ceiling(Math.Max(o.Left, o.Right) + ClearOfText));
    }

    /// <summary>The same, for a column of names under each other: every row leaves what the widest
    /// ornament needs, so the names start at one place whatever rank is beside them.</summary>
    public static double GapInColumn(double width, double gap)
        => Enum.GetValues<RankAge>().Max(age => GapToText(age, width, gap));

    /// <summary>The centre of the number, measured from the centre of the badge's box.</summary>
    public static (double X, double Y) NumeralOffset(RankAge age, double width)
    {
        var art = Of(age);
        var k = width / WidthUnits;
        return ((art.NumeralX - art.ShieldX) * k, (art.NumeralY - art.ShieldY) * k);
    }

    /// <summary>
    /// The number's size: 84, 70 or 52 picture pixels for one, two or three digits, 12 % more on the
    /// small badges (132b), and never under <see cref="MinNumeralSize"/>.
    /// </summary>
    public static double NumeralSize(string numeral, double width)
    {
        var units = numeral.Length switch { <= 1 => 84, 2 => 70, _ => 52 };
        var small = width < SparksFromWidth ? 1.12 : 1;
        return Math.Max(MinNumeralSize, Math.Round(units * small * width / WidthUnits * 2) / 2);
    }
}
