using System;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The shape of the profile window (design 140): two columns from 1000 px, one below, and a header
/// that gives way to the content on the other sections and in a low window.
/// </summary>
/// <param name="OneColumn">Everything under everything: the 780 layout.</param>
/// <param name="Tall">The full header, with the big portrait; otherwise the strip of 132.</param>
/// <param name="Wide">A maximized window on a big screen: the right column grows with it.</param>
public readonly record struct ProfileShape(bool OneColumn, bool Tall, bool Wide);

/// <summary>The header's measures for one shape, straight from the drawing.</summary>
public readonly record struct ProfileHeroSizes(
    double Height, double Side, double Bottom, double Portrait, double RingWidth, double PictureInset,
    double Gap, string NameKey, string RankKey, double Badge, double RankColumn);

/// <summary>One match in the History, by how much room its row has.</summary>
/// <param name="Mode">"Ranked 1v1" has a column of its own.</param>
/// <param name="Move">"1593 → 1612" has one too.</param>
/// <param name="Civs">Both names beside the flags, or the flags alone.</param>
public readonly record struct HistoryColumns(bool Mode, bool Move, bool Civs);

public static class ProfileLayout
{
    /// <summary>The window's size as the design draws it, and the smallest it can be.</summary>
    public const double Width = 1200, Height = 912, MinWidth = 780, MinHeight = 480;

    public const double TwoColumnsFrom = 1000;

    /// <summary>Below this the full header would leave the page less than half of the window.</summary>
    public const double TallFrom = 620;

    public const double WideFrom = 1600;

    /// <param name="text">The size of the text: larger letters need the room of a wider window.</param>
    public static ProfileShape For(double width, double height, bool overview, double text = 1)
    {
        double room = width / Math.Max(1, text);
        return new ProfileShape(
            OneColumn: room < TwoColumnsFrom,
            Tall: overview && height >= TallFrom,
            Wide: room >= WideFrom);
    }

    public static ProfileHeroSizes Hero(ProfileShape shape) => (shape.Tall, shape.OneColumn) switch
    {
        (true, false) => new(244, 24, 20, 112, 6, 9, 22, "ProfileHeroNameSize", "ProfileHeroRankSize", 104, 200),
        (true, true) => new(206, 20, 16, 84, 5, 8, 16, "ProfileHeroNameSizeCompact", "ProfileHeroRankSizeCompact", 72, 150),
        (false, true) => new(132, 20, 14, 62, 4, 7, 14, "ProfileHeroNameSizeSlim", "ProfileHeroRankSizeCompact", 56, 150),
        _ => new(132, 24, 14, 62, 4, 7, 14, "ProfileHeroNameSizeSlim", "ProfileHeroRankSizeCompact", 56, 200),
    };

    /// <summary>The left and right margins of everything under the header.</summary>
    public static double Side(ProfileShape shape) => shape.OneColumn ? 20 : 24;

    public static double Gap(ProfileShape shape) => shape.OneColumn ? 12 : 14;

    public static double RightColumn(ProfileShape shape) => shape.Wide ? 460 : 372;

    /// <summary>What a section has across, once the margins are off.</summary>
    public static double Content(double width, ProfileShape shape) => Math.Max(200, width - 2 * Side(shape));

    public static HistoryColumns History(double content, double text = 1)
    {
        double room = content / Math.Max(1, text);
        return new HistoryColumns(Mode: room >= 1080, Move: room >= 860, Civs: room >= 980);
    }

    /// <summary>Six medals in a row as drawn, fewer where they would be too thin to read.</summary>
    public static int MedalColumns(double content, double text = 1)
        => Math.Clamp((int)((content / Math.Max(1, text) + 10) / 182), 2, 8);

    /// <summary>The window as it opens: the design's size, or what the screen leaves.</summary>
    public static (double Width, double Height) Opening(double screenWidth, double screenHeight)
        => (Math.Clamp(Math.Min(Width, screenWidth - 24), MinWidth, Width),
            Math.Clamp(Math.Min(Height, screenHeight - 24), MinHeight, Height));
}
