using System.Linq;
using WarsOfLibertyLauncher.Services;
using Xunit;

namespace WarsOfLibertyLauncher.Tests;

/// <summary>
/// Pins <see cref="RoomsTableLayout"/> — the one definition of the rooms list's columns (design 150). The
/// width picks the SIZE of the row; a column is only given up when a larger text leaves the room's name no
/// space.
/// </summary>
public class RoomsTableLayoutTests
{
    private static RoomColumn[] ColumnsAt(double width, double text = 1, bool ping = true)
        => RoomsTableLayout.Resolve(width, text, ping).Columns.Select(c => c.Column).ToArray();

    /// <summary>
    /// The page of 1100 px used to hide the host and the ping, which is most of what tells one room from
    /// another. The list is 786 px wide there, and 745 in the smallest window, which is drawn zoomed out.
    /// </summary>
    [Fact]
    public void THE_ONE_THAT_MATTERS_TheHostAndThePingAreThereInTheSmallestWindow()
    {
        foreach (var width in new[] { 745.0, 780, 786, 900 })
            Assert.Equal(new[] { RoomColumn.Icon, RoomColumn.Room, RoomColumn.Host, RoomColumn.Players, RoomColumn.Ping, RoomColumn.Action }, ColumnsAt(width));
    }

    [Theory]
    [InlineData(779, 0, 3)]
    [InlineData(780, 1, 3)]
    [InlineData(939, 1, 3)]
    [InlineData(940, 2, 5)]
    [InlineData(1299, 2, 5)]
    [InlineData(1300, 3, 8)]
    public void TheWidthPicksTheSizeAndTheFaces(double width, int size, int faces)
    {
        var table = RoomsTableLayout.Resolve(width, 1, ping: true);
        Assert.Equal(size, table.Size);
        Assert.Equal(faces, table.Faces);
        // "For you" joins from 940.
        Assert.Equal(size >= 2, table.Has(RoomColumn.ForYou));
    }

    [Fact]
    public void TheChipsAreShortUnder1010AndTheRoomsGoInTwoColumnsFrom2100()
    {
        Assert.True(RoomsTableLayout.Resolve(1009, 1, true).ShortChips);
        Assert.False(RoomsTableLayout.Resolve(1010, 1, true).ShortChips);
        Assert.False(RoomsTableLayout.Resolve(2099, 1, true).TwoColumns);
        var two = RoomsTableLayout.Resolve(2100, 1, true);
        Assert.True(two.TwoColumns);
        // Each of the two is laid out for its own half.
        Assert.Equal(RoomsTableLayout.Resolve((2100 - RoomsTableLayout.ListPadding - RoomsTableLayout.BetweenColumns) / 2 + RoomsTableLayout.ListPadding, 1, true).Size, two.Size);
    }

    /// <summary>A width that sits on a threshold does not flip the list back and forth: going down takes 8 px
    /// more than going up.</summary>
    [Fact]
    public void AThresholdHasSlackOnTheWayDown()
    {
        var wide = RoomsTableLayout.Resolve(940, 1, true);
        Assert.Equal(2, RoomsTableLayout.Resolve(935, 1, true, wide).Size);
        Assert.Equal(1, RoomsTableLayout.Resolve(931, 1, true, wide).Size);
        var narrow = RoomsTableLayout.Resolve(931, 1, true, wide);
        Assert.Equal(1, RoomsTableLayout.Resolve(935, 1, true, narrow).Size);

        Assert.True(RoomsTableLayout.Resolve(2095, 1, true, RoomsTableLayout.Resolve(2100, 1, true)).TwoColumns);
        Assert.Equal(1, RoomsTableLayout.WidthClass(895, 1));
        Assert.Equal(0, RoomsTableLayout.WidthClass(895, 0));
    }

    /// <summary>Which room, whether there is space in it, and the way in: at any width and text size.</summary>
    [Fact]
    public void WhatTheListIsForSurvivesEverything()
    {
        foreach (var text in new[] { 1, 1.1, 1.25, 1.5 })
            for (var width = 0; width <= 2600; width += 50)
            {
                var table = RoomsTableLayout.Resolve(width, text, ping: true);
                Assert.True(table.Has(RoomColumn.Icon) && table.Has(RoomColumn.Room) && table.Has(RoomColumn.Players) && table.Has(RoomColumn.Action), $"{width} px at {text}");
                var one = table.TwoColumns ? (width - RoomsTableLayout.ListPadding - RoomsTableLayout.BetweenColumns) / 2 + RoomsTableLayout.ListPadding : width;
                // Either the name has its space, or there is nothing left to give up for it.
                Assert.True(RoomsTableLayout.RoomLeft(table.Columns, one, table.Gap) >= RoomsTableLayout.RoomMin || !table.Has(RoomColumn.Host), $"{width} px at {text}");
            }
    }

    /// <summary>With a text too large for the list, the ping goes first and the host last, and whatever went is
    /// said so a row can show it elsewhere.</summary>
    [Fact]
    public void ALargerTextGivesUpThePingBeforeTheHost()
    {
        Assert.Empty(RoomsTableLayout.Hidden(RoomsTableLayout.Resolve(1000, 1.25, true)));
        var tight = RoomsTableLayout.Resolve(780, 1.25, true);
        Assert.False(tight.Has(RoomColumn.Ping));
        Assert.True(tight.Has(RoomColumn.Host));
        Assert.Equal(new[] { RoomColumn.Ping }, RoomsTableLayout.Hidden(tight));
        Assert.Equal(new[] { RoomColumn.Host, RoomColumn.Ping }, RoomsTableLayout.Hidden(RoomsTableLayout.Resolve(620, 1.25, true)));
    }

    /// <summary>The columns grow with the text; the picture does not.</summary>
    [Fact]
    public void TheColumnsGrowWithTheText()
    {
        double Width(RoomColumn column, double text) => RoomsTableLayout.Resolve(1250, text, true).Columns.Single(c => c.Column == column).FixedWidth!.Value;
        Assert.Equal(Width(RoomColumn.Players, 1) * 1.25, Width(RoomColumn.Players, 1.25), 3);
        Assert.Equal(Width(RoomColumn.Icon, 1), Width(RoomColumn.Icon, 1.25));
    }

    [Fact]
    public void AResizeThatChangesNothingIsTheSameTable()
    {
        var table = RoomsTableLayout.Resolve(1100, 1, true);
        Assert.True(table.SameAs(RoomsTableLayout.Resolve(1120, 1, true)));
        Assert.False(table.SameAs(RoomsTableLayout.Resolve(1100, 1, false)));
        Assert.False(table.SameAs(RoomsTableLayout.Resolve(900, 1, true)));
        Assert.False(table.SameAs(null));
    }

    /// <summary>Rows of 58 from 1300 px of window, the last matches shown from 800, both with the slack.</summary>
    [Fact]
    public void TheHeightDecidesTheRowsAndTheLastMatches()
    {
        Assert.Equal(new RoomsHeight(false, false), RoomsHeight.Of(799));
        Assert.Equal(new RoomsHeight(false, true), RoomsHeight.Of(800));
        Assert.Equal(new RoomsHeight(true, true), RoomsHeight.Of(1300));
        Assert.True(RoomsHeight.Of(1295, new RoomsHeight(true, true)).Roomy);
        Assert.False(RoomsHeight.Of(1295).Roomy);
        Assert.False(RoomsHeight.Of(1291, new RoomsHeight(true, true)).Roomy);
    }
}
