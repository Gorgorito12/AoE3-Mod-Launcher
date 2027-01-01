using System;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// What of a room's seats fits in the players' column of the list when it can be observed: the faces of
/// who plays, a line, and then who observes with the seats left to observe (design 172).
///
/// <para>The column is 88 px in the smallest window and 218 in the widest. With little room the gaps go
/// first, then the seats to observe that are free (the words under them say so too), and last the faces
/// of the players, which become a "+N". Whoever observes is never left out: nothing else in the row
/// names them.</para>
///
/// <para>A room nobody can observe does not ask here: its row is what it always was.</para>
/// </summary>
/// <param name="Faces">Seats to play that are drawn; the rest are the "+N".</param>
/// <param name="Free">Free seats to observe that are drawn.</param>
/// <param name="Gap">Between one face and the next.</param>
/// <param name="Before">Before the line, and <paramref name="After"/> after it.</param>
internal readonly record struct RoomSeatsPlan(int Faces, int Free, double Gap, double Before, double After)
{
    internal const double Face = 19;

    /// <summary>"+3" and the space before it, at 100 % text.</summary>
    internal const double More = 19;

    /// <param name="width">The column's.</param>
    /// <param name="most">How many faces a row draws at this width of the list.</param>
    internal static RoomSeatsPlan For(double width, int seats, int most, int watching, int free, double textFactor = 1)
    {
        var faces = Math.Min(seats, most);
        var roomy = new RoomSeatsPlan(faces, free, 3, 6, 7);
        if (Fits(roomy)) return roomy;
        var tight = new RoomSeatsPlan(faces, free, 1, 4, 5);
        if (Fits(tight)) return tight;
        var fewer = tight with { Free = watching > 0 ? 0 : Math.Min(1, free) };
        while (!Fits(fewer) && fewer.Faces > 1) fewer = fewer with { Faces = fewer.Faces - 1 };
        return fewer;

        bool Fits(RoomSeatsPlan p) => p.Width(seats, watching, textFactor) <= width;
    }

    internal double Width(int seats, int watching, double textFactor = 1)
        => Row(Faces) + (seats > Faces ? More * textFactor : 0) + Before + 1 + After + Row(watching + Free);

    private double Row(int faces) => faces == 0 ? 0 : faces * Face + (faces - 1) * Gap;
}
