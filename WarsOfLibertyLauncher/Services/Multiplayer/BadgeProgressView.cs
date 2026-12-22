using System;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>"23 points to Imperial", and how far up his own age the player is.</summary>
/// <param name="NextAge">The age one step up.</param>
/// <param name="Points">ELO still to gain to wear it.</param>
/// <param name="Fill">How far up through his CURRENT age the player stands, 0-1.</param>
public sealed record BadgeProgress(RankAge NextAge, int Points, double Fill);

/// <summary>
/// Progress to the next badge. The ages are fixed ELO cuts (<see cref="RankAges"/>), so this needs
/// nothing but the player's own number. Nothing is drawn while placing, off the table or at the top
/// age. Pure; pinned by <c>BadgeProgressViewTests</c>.
/// </summary>
public static class BadgeProgressView
{
    /// <param name="place">The player's place on that ladder; 0 or less draws nothing.</param>
    public static BadgeProgress? For(int place, double rating)
    {
        if (place <= 0 || RankAges.NextFor(rating) is not { } next) return null;
        // Every age is one step wide but Colonial, which has no floor: its bar covers the last step
        // under Fortress and stays empty below it.
        var fill = Math.Clamp(1 - next.Points / (double)RankAges.Step, 0, 1);
        return new BadgeProgress(next.Age, next.Points, fill);
    }
}
