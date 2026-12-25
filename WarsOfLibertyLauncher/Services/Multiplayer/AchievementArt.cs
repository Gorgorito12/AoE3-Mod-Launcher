using System.Collections.Generic;
using WarsOfLibertyLauncher.Localization;

namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The painting a medal wears instead of a pictogram, and how it is cropped.
/// </summary>
/// <param name="File">The picture in <c>Assets/Achievements/Art</c>.</param>
/// <param name="CentreX">The middle of the coin's crop, as a share of the picture's width.</param>
/// <param name="CentreY">The same, of its height.</param>
/// <param name="Diameter">The crop's diameter, as a share of the picture's height.</param>
/// <param name="FocusX">Which part of the picture a wide band keeps: 0 its left, 1 its right.</param>
/// <param name="FocusY">0 its top, 1 its bottom.</param>
/// <param name="Years">The war's years, for the plaque.</param>
public sealed record AchievementPainting(
    string File, double CentreX, double CentreY, double Diameter, double FocusX, double FocusY, string Years);

/// <summary>
/// The historical wars' paintings (docs/design/design_medallas, 125d and «Logros nuevos»): every one is in
/// the public domain, and that folder's README says where each came from. A medal that is not here is
/// drawn with its pictogram, so a war the server adds later still has a medal in this launcher.
/// </summary>
public static class AchievementArt
{
    private static readonly Dictionary<string, AchievementPainting> Paintings = new()
    {
        ["war_napoleonic"] = new("war_napoleonic.jpg", .448, .5, .74, .45, .40, "1803–1815"),
        ["war_haitian_revolution"] = new("war_haitian_revolution.jpg", .44, .55, .6, .45, .45, "1791–1804"),
        ["war_independence"] = new("war_independence.jpg", .25, .5, .64, .30, .50, "1808–1833"),
        ["war_1812"] = new("war_1812.jpg", .44, .5, .72, .50, .32, "1812–1815"),
        ["war_cisplatine"] = new("war_cisplatine.jpg", .6, .68, .54, .58, .72, "1825–1828"),
        ["war_opium"] = new("war_opium.jpg", .53, .6, .62, .50, .62, "1839–1860"),
        ["war_mexican_american"] = new("war_mexican_american.jpg", .56, .38, .62, .50, .30, "1846–1848"),
        ["war_crimean"] = new("war_crimean.jpg", .2, .52, .7, .18, .50, "1853–1856"),
        ["war_french_intervention"] = new("war_french_intervention.jpg", .5, .54, .5, .50, .45, "1861–1867"),
        ["war_triple_alliance"] = new("war_triple_alliance.jpg", .425, .62, .6, .42, .55, "1864–1870"),
        ["war_franco_prussian"] = new("war_franco_prussian.jpg", .42, .54, .72, .50, .42, "1870–1871"),
        ["war_anglo_zulu"] = new("war_anglo_zulu.jpg", .44, .5, .64, .50, .30, "1879"),
        ["war_pacific"] = new("war_pacific.jpg", .5, .5, .8, .50, .38, "1879–1884"),
        ["war_sino_japanese"] = new("war_sino_japanese.jpg", .43, .63, .46, .40, .60, "1894–1895"),
        ["war_spanish_american"] = new("war_spanish_american.jpg", .47, .56, .62, .48, .52, "1898"),
        ["war_russo_japanese"] = new("war_russo_japanese.jpg", .4, .52, .5, .32, .50, "1904–1905"),
    };

    /// <summary>The medals with a painting, oldest war first.</summary>
    public static IReadOnlyCollection<string> Ids => Paintings.Keys;

    /// <summary>The medal's painting, or null when it is drawn with a pictogram.</summary>
    public static AchievementPainting? Of(string? id)
        => id != null && Paintings.TryGetValue(id, out var p) ? p : null;

    /// <summary>"«Title» · Painter, year", or null for a medal with no painting.</summary>
    public static string? CreditOf(string? id)
        => Of(id) != null && Strings.TryGet("AchvArt_" + id, out var credit) ? credit : null;
}
