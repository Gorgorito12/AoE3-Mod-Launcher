using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using WarsOfLibertyLauncher.Services.Multiplayer;

namespace WarsOfLibertyLauncher.Controls;

/// <summary>
/// A person in a list: the photo, with the rank badge MOUNTED on its edge and the dot of where they
/// are at the other side (the maintainer's call, 2026-12-24, over design 155o's photo, badge, name).
/// One builder for the whole launcher: the rooms, the chat, Friends, the ranking, the tournaments and
/// the notices had each their own gaps, so the same three things stood differently in every list.
///
/// <para><b>A third of the badge lies on the photo, and never more than the photo can spare.</b>
/// Beside the photo it was a second thing to look at; inside it, small enough to leave the face, nobody
/// could read it. On the edge it keeps the size it had, and the face, or the letter of whoever has no
/// photo, stays whole.</para>
///
/// <para><b>What is measured is the FRONT shield.</b> A team badge has a second one further left, which
/// lies on the photo too: with both there it hid half of the face, so that badge stands a few pixels
/// further out, and a column of names that can show one keeps that room in every row
/// (<see cref="WidthOf"/>). In a mirrored face the second shield is on the outside and takes its own.</para>
///
/// <para>Nothing here clips: the crown, the laurel and the glow reach past everything
/// (<see cref="RankBadge"/>).</para>
/// </summary>
internal static class RankedFace
{
    /// <summary>The <c>Tag</c> of a face, for the tests.</summary>
    internal const string FaceTag = "RankedFace";

    /// <summary>How much of the badge's width lies on the photo, and the most of the photo it covers: with a
    /// badge almost as wide as the photo (the ranking table) a third of it reached the letter.</summary>
    private const double OfBadge = 1.0 / 3, OfPhoto = 0.22;

    /// <summary>The most of the photo that the two shields of a team badge cover. The second one is dark
    /// and has no ornaments, so it may come closer to the letter.</summary>
    private const double OfPhotoByTwo = 0.32;

    /// <summary>How far a badge reaches past the photo. Whole pixels, so what follows stays on them.</summary>
    internal static double Reach(double size, double badgeWidth, BadgeKind kind = BadgeKind.Solo)
    {
        var on = Math.Min(badgeWidth * OfBadge, size * OfPhoto);
        var past = Math.Ceiling(badgeWidth - on - 0.001);
        var behind = RankBadge.FootprintWidth(badgeWidth, kind) - badgeWidth;
        return behind <= 0 ? past : past + Math.Max(0, Math.Ceiling(badgeWidth - past + behind - size * OfPhotoByTwo - 0.001));
    }

    /// <summary>How far under the photo's middle the badge's is.</summary>
    internal static double Drop(double size) => Math.Round(size * 0.06);

    /// <summary>The room of a face that wears a badge, or keeps its place.</summary>
    internal static double WidthOf(double size, double badgeWidth, BadgeKind kind = BadgeKind.Solo) => size + Reach(size, badgeWidth, kind);

    /// <summary>
    /// From the face to the text beside it: the place's own gap, or more where the rank's ornaments
    /// would touch the words.
    /// </summary>
    internal static double GapAfter(ShownBadge? shown, double badgeWidth, double gap)
        => shown is { } worn ? RankBadgeArt.GapToText(worn.Age, badgeWidth, gap) : gap;

    /// <param name="photo">The photo, <paramref name="size"/> wide and tall.</param>
    /// <param name="badge">The badge, or the slot of one; null when none is known.</param>
    /// <param name="badgeWidth">The width of its front shield.</param>
    /// <param name="keep">The widest badge the column can show: the face is as wide as with that one
    /// whatever it wears, so the names line up.</param>
    /// <param name="mirrored">The name is at the LEFT: the badge goes there and the dot to the right.</param>
    internal static Grid Build(FrameworkElement photo, double size, FrameworkElement? badge, double badgeWidth,
        BadgeKind? keep = null, bool mirrored = false, FrameworkElement? dot = null)
    {
        // The back shield of a team badge, which is always at the left of the front one.
        var behind = badge == null || double.IsNaN(badge.Width) ? 0 : Math.Max(0, badge.Width - badgeWidth);
        var kind = behind > 0 ? BadgeKind.Team : BadgeKind.Solo;
        var width = badge == null ? size : mirrored ? WidthOf(size, badgeWidth) + Math.Ceiling(behind) : WidthOf(size, badgeWidth, kind);
        var face = new Unclipped
        {
            Tag = FaceTag,
            Width = keep is { } widest ? Math.Max(width, WidthOf(size, badgeWidth, widest)) : width,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center,
        };
        photo.HorizontalAlignment = mirrored ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        photo.VerticalAlignment = VerticalAlignment.Center;
        photo.Margin = default;
        face.Children.Add(photo);
        if (dot != null)
        {
            dot.HorizontalAlignment = mirrored ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            dot.VerticalAlignment = VerticalAlignment.Bottom;
            face.Children.Add(dot);
        }
        if (badge == null) return face;
        Mount(badge, size, badgeWidth, kind, mirrored);
        face.Children.Add(badge);
        return face;
    }

    /// <summary>Puts a badge where it goes beside a photo that fills its side of a face as tall as it.</summary>
    internal static void Mount(FrameworkElement badge, double size, double badgeWidth, BadgeKind kind, bool mirrored = false)
    {
        // Measured from the photo's own side, so a face that keeps more room does not take it away.
        var from = mirrored ? size - badgeWidth + Reach(size, badgeWidth)
            : size + Reach(size, badgeWidth, kind) - RankBadge.FootprintWidth(badgeWidth, kind);
        badge.HorizontalAlignment = mirrored ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        badge.VerticalAlignment = VerticalAlignment.Center;
        // Often taller than the photo: it borrows the height, so no row grows by wearing one. And the
        // width past its far side: a rounding that leaves it a fraction short would cut its ornaments.
        badge.Margin = new Thickness(mirrored ? -badgeWidth : from, 2 * Drop(size) - badgeWidth, mirrored ? from : -badgeWidth, -badgeWidth);
    }

    private sealed class Unclipped : Grid
    {
        protected override Geometry? GetLayoutClip(Size layoutSlotSize) => null;
    }
}
