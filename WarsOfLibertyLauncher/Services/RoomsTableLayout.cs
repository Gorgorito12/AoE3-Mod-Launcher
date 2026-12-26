using System.Collections.Generic;
using System.Linq;

namespace WarsOfLibertyLauncher.Services;

/// <summary>A column of the rooms list, in display order (design 150).</summary>
public enum RoomColumn
{
    Icon,
    Room,
    Host,
    Players,
    Ping,
    Action,
}

/// <summary>How one column is sized. A null <paramref name="FixedWidth"/> takes a share of what the
/// fixed ones leave.</summary>
public readonly record struct RoomColumnSpec(RoomColumn Column, double? FixedWidth, double Star = 1, double MinWidth = 0);

/// <summary>The rooms list at one width: its size class and the columns that go with it.</summary>
/// <param name="Size">0 to 3, from the narrowest list to the widest.</param>
/// <param name="Faces">How many seats are drawn before the row says "+N".</param>
/// <param name="Gap">Between one column and the next.</param>
/// <param name="ShortChips">Chips say "14 min" instead of "In game · 14 min".</param>
/// <param name="TwoColumns">The rooms go in two columns, on a very wide screen.</param>
public sealed record RoomsTable(
    int Size, int Faces, double Gap, bool ShortChips, bool TwoColumns, IReadOnlyList<RoomColumnSpec> Columns)
{
    public bool Has(RoomColumn column) => Columns.Any(c => c.Column == column);

    /// <summary>Whether two tables draw the same rows, so a resize that changes nothing redraws nothing.</summary>
    public bool SameAs(RoomsTable? other)
        => other != null && Size == other.Size && Faces == other.Faces && Gap.Equals(other.Gap)
           && ShortChips == other.ShortChips && TwoColumns == other.TwoColumns && Columns.SequenceEqual(other.Columns);
}

/// <summary>What the window's height decides about the rooms page (design 150), with the same slack on the
/// way down as the widths. Pure.</summary>
/// <param name="Roomy">Rows of 58 instead of 47, and more air in the cards.</param>
/// <param name="Past">An open room shows the last matches without being asked.</param>
public readonly record struct RoomsHeight(bool Roomy, bool Past)
{
    /// <summary>What the window has over the page: title bar, tabs and the page's own bar.</summary>
    internal const double Chrome = 134;

    internal const double RoomyFrom = 1300;
    internal const double PastFrom = 800;

    public static RoomsHeight Of(double window, RoomsHeight was = default) => new(
        window >= RoomyFrom - (was.Roomy ? RoomsTableLayout.Slack : 0),
        window >= PastFrom - (was.Past ? RoomsTableLayout.Slack : 0));
}

/// <summary>
/// The one definition of the rooms list's columns (design 150), read by the headings and by every
/// row, so the two cannot drift apart.
///
/// <para>The width decides the SIZE of the row, not which columns survive: at 1100 px the host and
/// the ping are there, in narrower columns. A column is only given up
/// when a larger text leaves the room's name no space: the ping first, then the host.</para>
///
/// <para>The widths are the design's at 100 % text and grow with it, and the size class is chosen by
/// the width in the design's own terms (the real one over the text's size). A few pixels of
/// slack on the way down keep a width that sits on a threshold from flipping back and forth.</para>
///
/// <para>Pure and WPF-free: <c>RoomsTableLayoutTests</c>.</para>
/// </summary>
public static class RoomsTableLayout
{
    /// <summary>From these widths of the list on, the next size class.</summary>
    private static readonly double[] Steps = { 780, 940, 1300 };

    /// <summary>From here the rooms go in two columns.</summary>
    internal const double TwoColumnsFrom = 2100;

    /// <summary>Under this the chips lose their first word.</summary>
    internal const double ShortChipsUnder = 1010;

    /// <summary>What a width has to lose, past a threshold, before the list goes back down.</summary>
    internal const double Slack = 8;

    /// <summary>The list's own padding, both sides, and a row's.</summary>
    internal const double ListPadding = 28;
    internal const double RowPadding = 20;

    /// <summary>Between the two columns of rooms.</summary>
    internal const double BetweenColumns = 12;

    /// <summary>The least the room's name and its chips are left with before a column is given up.</summary>
    internal const double RoomMin = 170;

    // Icon, host, players, ping, action.
    private static readonly double[][] Widths =
    {
        // The action's 98 of the design is 102 here: "Entrar a mirar" needs 100.
        new double[] { 34, 142, 88, 72, 102 },
        new double[] { 36, 148, 90, 72, 102 },
        new double[] { 36, 176, 126, 78, 112 },
        new double[] { 40, 200, 218, 90, 124 },
    };

    private static readonly int[] FacesBySize = { 3, 3, 5, 8 };

    /// <summary>
    /// The table for a list <paramref name="width"/> px wide.
    /// </summary>
    /// <param name="textFactor">The launcher's text size, 1 at 100 %.</param>
    /// <param name="ping">Whether there is a ping to show (the server publishes the hosts' addresses).</param>
    /// <param name="was">The table on screen, for the slack; null the first time.</param>
    public static RoomsTable Resolve(double width, double textFactor, bool ping, RoomsTable? was = null)
    {
        var factor = textFactor > 0 ? textFactor : 1;
        var two = width >= TwoColumnsFrom - (was?.TwoColumns == true ? Slack : 0);
        // One row's list: with two columns, the width a list with a single one would have.
        var list = two ? (width - ListPadding - BetweenColumns) / 2 + ListPadding : width;
        var design = list / factor;

        var size = 0;
        while (size < Steps.Length && design >= Steps[size] - (was != null && was.Size > size ? Slack : 0)) size++;
        var shorter = design < ShortChipsUnder - (was?.ShortChips == false ? Slack : 0);

        var w = Widths[size];
        // 8 with a larger text: whole pixels at 125 %, and it gives the room's name back what the rounded
        // columns take.
        var gap = size > 0 ? 12 : factor == 1 ? 10 : 8;
        var columns = new List<RoomColumnSpec>
        {
            // A picture does not grow with the text; its column only goes up to whole pixels.
            new(RoomColumn.Icon, factor == 1 ? w[0] : Whole(w[0])),
            new(RoomColumn.Room, null, size == 3 ? 1.3 : 1),
            size == 3 ? new(RoomColumn.Host, null, .8, Grown(w[1], factor)) : new(RoomColumn.Host, Grown(w[1], factor)),
            new(RoomColumn.Players, Grown(w[2], factor)),
        };
        if (ping) columns.Add(new(RoomColumn.Ping, Grown(w[3], factor)));
        columns.Add(new(RoomColumn.Action, Grown(w[4], factor)));

        foreach (var spare in new[] { RoomColumn.Ping, RoomColumn.Host })
        {
            if (RoomLeft(columns, list, gap) >= RoomMin) break;
            columns.RemoveAll(c => c.Column == spare);
        }
        return new RoomsTable(size, FacesBySize[size], gap, shorter, two, columns);
    }

    /// <summary>From these widths the open room says more: 900 the panel fits its icons on one line, 1100
    /// its words too and a fourth past match, 1400 a fifth.</summary>
    private static readonly double[] WidthSteps = { 900, 1100, 1400 };

    /// <param name="was">The class on screen, for the slack; null the first time.</param>
    public static int WidthClass(double width, int? was = null)
    {
        var size = 0;
        while (size < WidthSteps.Length && width >= WidthSteps[size] - (was > size ? Slack : 0)) size++;
        return size;
    }

    /// <summary>"Updated just now" is worth its place only where the filters leave plenty.</summary>
    public static bool SaysWhenUpdated(double width) => width >= 1000;

    /// <summary>A column's width with the text's size. The design's own at 100 %; a grown one goes up to a
    /// multiple of 4, which is whole pixels at 125, 150 and 175 % of Windows: 102 px at 125 % is 127.5, and
    /// with halves like that the columns came to a pixel more than the row and its button lost a side.</summary>
    internal static double Grown(double width, double factor)
        => factor == 1 ? width : Whole(width * factor);

    private static double Whole(double width) => Math.Ceiling(Math.Round(width, 3) / 4) * 4;

    /// <summary>What is left for the room's name once every other column has its own.</summary>
    internal static double RoomLeft(IReadOnlyList<RoomColumnSpec> columns, double list, double gap)
        => list - ListPadding - RowPadding - gap * (columns.Count - 1)
           - columns.Where(c => c.Column != RoomColumn.Room).Sum(c => c.FixedWidth ?? c.MinWidth);

    /// <summary>The columns a table gave up, so a row can say their value elsewhere.</summary>
    public static IReadOnlyList<RoomColumn> Hidden(RoomsTable table)
        => new[] { RoomColumn.Host, RoomColumn.Ping }.Where(c => !table.Has(c)).ToList();
}
