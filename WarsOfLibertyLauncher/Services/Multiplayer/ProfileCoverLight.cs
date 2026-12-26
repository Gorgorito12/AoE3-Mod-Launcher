using System;
using System.Collections.Generic;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// How light a picture is, square by square: 96 across and 54 down, each the average of what it covers. It is
/// what the profile asks before darkening its cover, so that a light picture is darkened more than a dark one
/// (design 158).
/// </summary>
public sealed class ProfileCoverLight
{
    public const int Columns = 96, Rows = 54;

    private readonly double _width, _height;
    private readonly byte[] _cells;

    /// <param name="cells">Row by row, 0 black and 255 white.</param>
    internal ProfileCoverLight(double width, double height, byte[] cells) => (_width, _height, _cells) = (width, height, cells);

    /// <param name="pixels">Four bytes each: blue, green, red and one that is not read.</param>
    public static ProfileCoverLight FromPixels(byte[] pixels, int width, int height, int stride)
    {
        var sum = new double[Columns * Rows];
        var seen = new int[Columns * Rows];
        for (int y = 0; y < height; y++)
        {
            int row = Math.Min(Rows - 1, y * Rows / height) * Columns;
            for (int x = 0, at = y * stride; x < width; x++, at += 4)
            {
                int cell = row + Math.Min(Columns - 1, x * Columns / width);
                sum[cell] += .114 * pixels[at] + .587 * pixels[at + 1] + .299 * pixels[at + 2];
                seen[cell]++;
            }
        }
        var cells = new byte[Columns * Rows];
        for (int row = 0; row < Rows; row++)
            for (int column = 0; column < Columns; column++)
            {
                // A picture smaller than the grid leaves squares with nothing in them: they are their
                // neighbour's.
                int cell = row * Columns + column;
                if (seen[cell] > 0) cells[cell] = (byte)Math.Round(sum[cell] / seen[cell]);
                else cells[cell] = column > 0 ? cells[cell - 1] : row > 0 ? cells[cell - Columns] : (byte)0;
            }
        return new ProfileCoverLight(width, height, cells);
    }

    /// <summary>The lightest square under a piece of the box the picture fills, from 0 to 1.</summary>
    /// <param name="focusX">Which part of the picture is kept where it is cut, as CSS's background-position.</param>
    public double Brightest(double boxWidth, double boxHeight, double focusX, double focusY,
        double left, double top, double right, double bottom)
    {
        double scale = Math.Max(boxWidth / _width, boxHeight / _height);
        double wide = _width * scale, high = _height * scale;
        double offX = (wide - boxWidth) * focusX, offY = (high - boxHeight) * focusY;
        static int Cell(double share, int count) => Math.Clamp((int)Math.Floor(share * count), 0, count - 1);
        int most = 0;
        for (int y = Cell((top + offY) / high, Rows); y <= Cell((bottom + offY) / high, Rows); y++)
            for (int x = Cell((left + offX) / wide, Columns); x <= Cell((right + offX) / wide, Columns); x++)
                most = Math.Max(most, _cells[y * Columns + x]);
        return most / 255d;
    }
}

/// <summary>
/// Where the header's words are, from the window's left and top edges. The design gives them for the words it
/// draws; a longer name or larger text takes the veil further (<see cref="Reach"/>), never less far.
/// </summary>
/// <param name="Name">Where the name's side ends.</param>
/// <param name="Tabs">Where the tabs end.</param>
/// <param name="Rank">Where the rank's side begins.</param>
/// <param name="Badge">Where the badge begins: past it there are no words.</param>
/// <param name="RankTop">The top of the rank's words.</param>
public readonly record struct ProfileCoverWords(double Name, double Tabs, double Rank, double Badge, double RankTop)
{
    public static ProfileCoverWords Drawn(double width, double header, bool tall, bool oneColumn) => new(
        Name: tall ? 430 : 300,
        Tabs: oneColumn ? 460 : 500,
        Rank: width - (tall ? oneColumn ? 345 : 385 : 300),
        Badge: width - (tall ? oneColumn ? 104 : 146 : 90),
        RankTop: tall ? header - 134 : 40);

    /// <summary>What the design leaves round its own words: the veil is whole behind them and lets go after.</summary>
    internal const double PastName = 40, PastTabs = 30, BeforeRank = 24, AboveRank = 6, NameToTabs = 70;

    /// <param name="name">Where the words really end or begin; NaN for the ones that are not there.</param>
    public ProfileCoverWords Reach(double name, double tabs, double rank, double badge, double rankTop)
    {
        static double Further(double drawn, double real) => double.IsNaN(real) ? drawn : Math.Max(drawn, real);
        static double Sooner(double drawn, double real) => double.IsNaN(real) ? drawn : Math.Min(drawn, real);
        double end = Further(Name, name + PastName);
        double start = Math.Max(0, Sooner(Rank, rank - BeforeRank));
        return new(end, Math.Max(Further(Tabs, tabs + PastTabs), end + NameToTabs), start,
            // The badge of a wide rank column stands where the design's does or a little sooner.
            Math.Max(start + 15, Sooner(Badge, badge)), Math.Max(0, Sooner(RankTop, rankTop - AboveRank)));
    }
}

/// <summary>A point of a veil: how far along it is, in pixels, and how dark it is there.</summary>
public readonly record struct VeilStop(double At, double Dark);

/// <summary>
/// What is laid over a profile's cover so that the words on it can be read (design 158): only behind the words,
/// and only as much as this picture needs. Pure, with the design's own numbers
/// (<c>docs/design/design_portada_158</c>); <c>Controls/ProfileCoverBackdrop</c> draws it.
/// </summary>
/// <param name="Name">Behind the name, on the left.</param>
/// <param name="Rank">Behind the rank, on the right.</param>
/// <param name="Tabs">Behind the tabs.</param>
/// <param name="Page">Behind the first lines of the page.</param>
public readonly record struct ProfileCoverVeils(double Name, double Rank, double Tabs, double Page)
{
    /// <summary>The lightest that may be left behind white words, and how light the veil itself is.</summary>
    internal const double Lightest = .25, Veil = .07, Darkest = .88;

    /// <summary>How far down the picture goes: six tenths of the window, and always past the tabs.</summary>
    /// <param name="under">The foot of the tabs.</param>
    public static double Foot(double under, double window) => Math.Max(under + 90, Math.Floor(window * .6 + .5));

    /// <summary>The least that darkens a piece this light enough, between the design's two ends.</summary>
    /// <param name="seen">How much of the picture is left there by what goes over it.</param>
    internal static double Needed(double light, double least, double seen = 1)
    {
        double allowed = (Lightest - Veil * (1 - seen)) / seen;
        return Math.Min(Darkest, Math.Max(least, light <= allowed ? 0 : (light - allowed) / (light - Veil)));
    }

    /// <param name="light">The picture's, or null while it is not known: then it counts as half light.</param>
    /// <param name="header">The header's height; <paramref name="under"/>, that and the tabs'.</param>
    public static ProfileCoverVeils For(ProfileCoverLight? light, double focusX, double focusY,
        double width, double header, double under, double foot, ProfileCoverWords words)
    {
        double At(double left, double top, double right, double bottom)
            => light?.Brightest(width, foot, focusX, focusY, left, top, right, bottom) ?? .5;
        double name = Needed(At(20, 44, words.Name, under + 46), .68);
        double rank = Needed(At(words.Rank + 14, words.RankTop + 8, words.Badge, header - 18), .3);
        // The name's veil still darkens some of the tabs.
        double half = name * .5, below = At(words.Name, header, words.Tabs, under);
        double tabs = Needed(below * (1 - half) + Veil * half, .16);
        double page = Math.Max(tabs * .8, Needed(At(words.Tabs, under, width, Math.Min(foot, under + 150)), .3, .8));
        return new(name, rank, tabs, page);
    }

    // ---- the shapes, as the design's gradients. Every one is read from the window's left or top edge.

    /// <summary>Left to right: whole behind the name, half gone at the end of the tabs.</summary>
    public IReadOnlyList<VeilStop> FromLeft(ProfileCoverWords words) => new VeilStop[]
    {
        new(0, Name), new(words.Name - 20, Name), new(words.Tabs, Name * .55), new(words.Tabs + 170, 0),
    };

    /// <summary>Top to bottom, behind the window's title.</summary>
    public static IReadOnlyList<VeilStop> FromTitle { get; } = new VeilStop[] { new(0, .5), new(56, 0) };

    /// <summary>Top to bottom, behind the tabs and the page.</summary>
    public IReadOnlyList<VeilStop> FromTabs(double header, double under) => new VeilStop[]
    {
        new(header - 34, 0), new(header + 10, Tabs), new(under - 4, Tabs), new(under + 26, Page),
    };

    /// <summary>Left to right, behind the rank.</summary>
    public IReadOnlyList<VeilStop> FromRight(ProfileCoverWords words) => new VeilStop[]
    {
        new(words.Rank - 270, 0), new(words.Rank - 160, Rank * .25), new(words.Rank - 44, Rank * .75), new(words.Rank + 14, Rank),
    };

    /// <summary>Top to bottom: how much of the rank's veil there is at each height.</summary>
    public static IReadOnlyList<VeilStop> RightShare(ProfileCoverWords words, double header, bool tall) => new VeilStop[]
    {
        new(0, tall ? .25 : .8), new(Math.Max(0, words.RankTop - 100), tall ? .3 : .9), new(words.RankTop, 1), new(header - 12, 1), new(header + 24, 0),
    };

    /// <summary>Top to bottom: how much of the picture is left at each height.</summary>
    public static IReadOnlyList<VeilStop> PictureShare(double under, double foot) => new VeilStop[]
    {
        new(0, 1), new(under, 1), new(under + (foot - under) * .3, .7), new(under + (foot - under) * .66, .3), new(foot, 0),
    };

    /// <summary>
    /// The same line cut to a stretch, so that no point falls outside it: a gradient cannot be trusted with one
    /// that does, and in a narrow window the rank's begins before the left edge.
    /// </summary>
    public static IReadOnlyList<VeilStop> Within(IReadOnlyList<VeilStop> stops, double length)
    {
        double DarkAt(double at)
        {
            if (at <= stops[0].At) return stops[0].Dark;
            for (int i = 1; i < stops.Count; i++)
                if (at <= stops[i].At)
                {
                    double span = stops[i].At - stops[i - 1].At;
                    return span <= 0 ? stops[i].Dark : stops[i - 1].Dark + (stops[i].Dark - stops[i - 1].Dark) * (at - stops[i - 1].At) / span;
                }
            return stops[^1].Dark;
        }
        var cut = new List<VeilStop> { new(0, DarkAt(0)) };
        foreach (var stop in stops)
            if (stop.At > 0 && stop.At < length) cut.Add(stop);
        cut.Add(new(length, DarkAt(length)));
        return cut;
    }
}
