namespace WarsOfLibertyLauncher.Services.Multiplayer;

/// <summary>
/// The first mod's figures: the design's own sample (page 144), so the preview and the drawing can be laid
/// side by side. A played civilization goes by its display name, a deck's by its internal one and a card by
/// its real internal name, which is how the server sends each: a preview that used one spelling for all
/// three would hide a lookup that only knows one of them.
/// </summary>
internal static partial class StatsDemoData
{
    /// <summary>1v1 on the version this launcher has.</summary>
    private static readonly (string Civ, int Played, int Wins, int Losses, int Minutes)[] CivsNow =
    {
        ("Argentines", 67, 33, 25, 20),
        ("United States", 61, 32, 22, 21),
        ("French", 55, 21, 28, 21),
        ("Mexicans", 54, 25, 23, 22),
        ("British", 41, 23, 16, 24),
        ("Ethiopians", 41, 22, 12, 17),
        ("Austro-Hungarians", 39, 14, 23, 21),
        ("Brazilians", 36, 11, 20, 20),
        ("Japanese", 30, 15, 14, 20),
        ("Germans", 27, 16, 10, 20),
        ("Belgians", 22, 13, 9, 20),
        ("Koreans", 22, 7, 13, 25),
        ("Australians", 19, 7, 11, 19),
        ("Italians", 19, 7, 11, 23),
        ("Dutch", 19, 9, 8, 22),
        ("Russians", 19, 4, 12, 24),
        ("Ottomans", 17, 9, 5, 18),
        ("Peruvians", 17, 5, 9, 19),
        ("Chinese", 14, 8, 5, 25),
        ("Colombians", 10, 2, 6, 18),
        ("Swedes", 10, 4, 6, 21),
        ("Chileans", 8, 3, 5, 22),
        ("Greeks", 3, 1, 2, 25),
        ("Persians", 3, 2, 1, 20),
        ("Canadians", 2, 1, 1, 22),
        ("Danes", 2, 1, 1, 26),
        ("Afghans", 2, 2, 0, 22),
        ("Egyptians", 1, 1, 0, 20),
    };

    /// <summary>1v1 on the versions before it.</summary>
    private static readonly (string Civ, int Played, int Wins, int Losses, int Minutes)[] CivsBefore =
    {
        ("United States", 38, 16, 19, 21),
        ("Argentines", 29, 21, 6, 19),
        ("Mexicans", 26, 17, 7, 23),
        ("Brazilians", 20, 6, 13, 20),
        ("British", 20, 8, 12, 23),
        ("Ethiopians", 16, 7, 8, 18),
        ("French", 15, 4, 10, 18),
        ("Japanese", 15, 7, 7, 19),
        ("Australians", 13, 9, 4, 22),
        ("Austro-Hungarians", 13, 4, 9, 23),
        ("Germans", 12, 9, 3, 21),
        ("Koreans", 11, 4, 6, 23),
        ("Chinese", 10, 4, 6, 22),
        ("Italians", 10, 3, 6, 21),
        ("Dutch", 9, 5, 4, 21),
        ("Ottomans", 9, 4, 5, 18),
        ("Belgians", 8, 3, 5, 19),
        ("Colombians", 7, 4, 2, 18),
        ("Russians", 6, 2, 4, 22),
        ("Swedes", 6, 2, 4, 21),
        ("Chileans", 5, 4, 1, 20),
        ("Persians", 5, 3, 2, 20),
        ("Peruvians", 5, 3, 2, 18),
        ("Egyptians", 2, 0, 2, 26),
        ("Greeks", 2, 0, 2, 26),
    };

    /// <summary>Team games on the version this launcher has.</summary>
    private static readonly (string Civ, int Played, int Wins, int Losses, int Minutes)[] TeamCivsNow =
    {
        ("Argentines", 23, 11, 11, 22),
        ("United States", 19, 9, 10, 22),
        ("Brazilians", 15, 7, 7, 20),
        ("Austro-Hungarians", 14, 6, 7, 22),
        ("Mexicans", 13, 7, 5, 23),
        ("British", 12, 7, 3, 22),
        ("Ethiopians", 10, 5, 5, 19),
        ("Japanese", 10, 5, 5, 18),
        ("Russians", 10, 5, 5, 22),
        ("French", 9, 6, 3, 23),
        ("Koreans", 8, 4, 4, 25),
        ("Germans", 8, 0, 7, 24),
        ("Ottomans", 7, 3, 2, 18),
        ("Chinese", 6, 4, 1, 24),
        ("Italians", 6, 3, 3, 20),
        ("Belgians", 5, 3, 1, 23),
        ("Chileans", 5, 1, 3, 22),
        ("Australians", 4, 1, 3, 20),
        ("Swedes", 4, 2, 2, 25),
        ("Greeks", 3, 2, 1, 23),
        ("Peruvians", 3, 1, 2, 21),
        ("Colombians", 2, 0, 2, 16),
        ("Canadians", 1, 0, 1, 22),
        ("Egyptians", 1, 1, 0, 25),
        ("Dutch", 1, 1, 0, 22),
        ("Uzbeks", 1, 0, 1, 20),
    };

    /// <summary>Team games on the versions before it.</summary>
    private static readonly (string Civ, int Played, int Wins, int Losses, int Minutes)[] TeamCivsBefore =
    {
        ("French", 12, 8, 4, 20),
        ("Ethiopians", 9, 5, 4, 21),
        ("Argentines", 8, 1, 7, 20),
        ("British", 7, 4, 1, 23),
        ("United States", 7, 4, 3, 20),
        ("Mexicans", 7, 5, 2, 20),
        ("Peruvians", 7, 1, 5, 20),
        ("Japanese", 6, 4, 1, 23),
        ("Russians", 6, 2, 4, 23),
        ("Austro-Hungarians", 5, 2, 3, 21),
        ("Swedes", 4, 1, 3, 21),
        ("Belgians", 3, 2, 1, 23),
        ("Germans", 3, 2, 1, 16),
        ("Australians", 2, 1, 1, 22),
        ("Brazilians", 2, 1, 1, 22),
        ("Chinese", 2, 1, 1, 22),
        ("Koreans", 2, 1, 1, 27),
        ("Italians", 2, 1, 1, 18),
        ("Dutch", 2, 0, 2, 23),
    };

    /// <summary>Who met whom in 1v1, on this version.</summary>
    private static readonly (string A, string B, int Played, int WinsA, int LossesA)[] PairsNow =
    {
        ("United States", "Argentines", 9, 6, 2), ("Mexicans", "Argentines", 9, 2, 6), ("Argentines", "French", 8, 4, 4),
        ("Austro-Hungarians", "United States", 7, 3, 3), ("United States", "French", 6, 3, 2), ("Mexicans", "United States", 4, 2, 2),
        ("French", "Ethiopians", 4, 0, 3), ("British", "French", 7, 4, 2), ("United States", "Brazilians", 2, 1, 0),
        ("United States", "British", 6, 2, 4), ("British", "Mexicans", 4, 1, 3), ("Japanese", "British", 4, 2, 2),
        ("Germans", "Ethiopians", 4, 3, 1), ("Argentines", "British", 4, 3, 1), ("Ethiopians", "Argentines", 4, 0, 1),
        ("Argentines", "Brazilians", 4, 3, 1), ("Italians", "Mexicans", 4, 2, 2), ("Brazilians", "Japanese", 3, 0, 2),
        ("Austro-Hungarians", "Germans", 4, 1, 3), ("Mexicans", "Koreans", 2, 1, 1), ("Ethiopians", "United States", 5, 2, 1),
        ("Mexicans", "Austro-Hungarians", 3, 2, 1), ("Argentines", "Austro-Hungarians", 5, 4, 1), ("Brazilians", "French", 4, 3, 1),
        ("Koreans", "Dutch", 4, 2, 2), ("Austro-Hungarians", "Brazilians", 3, 2, 1), ("French", "Mexicans", 5, 1, 2),
        ("Austro-Hungarians", "Ethiopians", 4, 0, 3), ("French", "Dutch", 3, 2, 1), ("Peruvians", "United States", 3, 1, 2),
        ("Argentines", "Koreans", 2, 1, 0), ("French", "Russians", 4, 3, 1), ("Japanese", "Italians", 4, 4, 0),
        ("Argentines", "Japanese", 2, 1, 1), ("Japanese", "United States", 2, 2, 0), ("Ethiopians", "British", 2, 2, 0),
        ("Mexicans", "Chinese", 3, 1, 2), ("Brazilians", "Germans", 3, 0, 3), ("Koreans", "United States", 3, 0, 3),
        ("Brazilians", "Koreans", 3, 3, 0), ("Ottomans", "Mexicans", 3, 2, 0), ("Ottomans", "Argentines", 2, 0, 1),
        ("French", "Belgians", 4, 0, 4), ("Ethiopians", "Belgians", 3, 2, 1), ("Australians", "British", 3, 1, 1),
        ("Peruvians", "Mexicans", 3, 0, 3), ("Russians", "Argentines", 3, 0, 2), ("United States", "Dutch", 2, 0, 1),
        ("French", "Austro-Hungarians", 2, 1, 1), ("Germans", "United States", 2, 0, 2), ("Russians", "Austro-Hungarians", 2, 0, 2),
        ("Italians", "British", 1, 0, 1), ("Colombians", "Ottomans", 3, 1, 2), ("Argentines", "Italians", 2, 1, 0),
        ("Argentines", "Chinese", 1, 1, 0), ("Brazilians", "Peruvians", 2, 0, 0), ("Brazilians", "Mexicans", 2, 1, 0),
        ("Australians", "United States", 1, 0, 1), ("Japanese", "French", 2, 0, 2), ("Ethiopians", "Japanese", 3, 3, 0),
        ("Mexicans", "Australians", 2, 2, 0), ("Australians", "Argentines", 2, 0, 2), ("Austro-Hungarians", "Australians", 2, 1, 1),
        ("United States", "Chinese", 2, 2, 0), ("Belgians", "Peruvians", 2, 1, 1), ("Germans", "Ottomans", 2, 0, 1),
        ("Chileans", "Argentines", 2, 1, 1), ("Ottomans", "United States", 1, 0, 1), ("Mexicans", "Germans", 1, 1, 0),
        ("Russians", "United States", 1, 0, 1), ("Colombians", "Mexicans", 1, 0, 0), ("Italians", "French", 1, 1, 0),
        ("Swedes", "Belgians", 1, 0, 1), ("British", "Swedes", 1, 1, 0), ("Koreans", "Russians", 2, 1, 0),
        ("French", "Peruvians", 2, 1, 0), ("Australians", "Ethiopians", 2, 2, 0), ("Dutch", "Mexicans", 1, 1, 0),
        ("Koreans", "Japanese", 2, 1, 1), ("United States", "Belgians", 2, 1, 1), ("Mexicans", "Belgians", 1, 0, 1),
        ("Ethiopians", "Colombians", 1, 1, 0), ("Canadians", "Mexicans", 2, 1, 1), ("Australians", "Japanese", 1, 0, 1),
        ("Australians", "Brazilians", 1, 1, 0), ("Belgians", "Germans", 2, 0, 2), ("Mexicans", "Japanese", 1, 1, 0),
        ("British", "Ottomans", 2, 1, 1), ("Brazilians", "British", 2, 0, 2), ("Koreans", "Italians", 2, 1, 1),
        ("Ethiopians", "Dutch", 2, 1, 1), ("Dutch", "British", 1, 0, 1), ("British", "Austro-Hungarians", 2, 2, 0),
        ("Dutch", "Argentines", 1, 1, 0), ("Ottomans", "Ethiopians", 1, 0, 1), ("Belgians", "Japanese", 2, 1, 1),
        ("Swedes", "United States", 2, 2, 0), ("Argentines", "Germans", 2, 0, 2), ("Brazilians", "Belgians", 1, 0, 1),
        ("Mexicans", "Ethiopians", 1, 0, 1), ("Chinese", "Germans", 2, 2, 0), ("Japanese", "Swedes", 1, 0, 1),
        ("Italians", "Russians", 1, 1, 0), ("Argentines", "Peruvians", 1, 0, 1), ("Japanese", "Peruvians", 1, 0, 1),
        ("Colombians", "Chinese", 1, 0, 1), ("Colombians", "Chileans", 1, 0, 1), ("Greeks", "Mexicans", 1, 0, 1),
        ("Persians", "Mexicans", 1, 0, 1), ("Afghans", "Belgians", 1, 1, 0), ("Brazilians", "Dutch", 1, 1, 0),
        ("Russians", "Ethiopians", 1, 1, 0), ("Peruvians", "Australians", 1, 1, 0), ("Austro-Hungarians", "Dutch", 1, 0, 1),
        ("Ottomans", "Chileans", 1, 1, 0), ("Colombians", "Dutch", 1, 0, 0), ("Egyptians", "Japanese", 1, 1, 0),
        ("Ethiopians", "Swedes", 1, 1, 0), ("Koreans", "Austro-Hungarians", 1, 0, 1), ("Peruvians", "Germans", 1, 0, 1),
        ("Swedes", "French", 1, 0, 1), ("Koreans", "French", 1, 1, 0), ("Ottomans", "Swedes", 1, 1, 0),
        ("Australians", "Belgians", 1, 1, 0), ("Argentines", "Afghans", 1, 0, 1), ("Italians", "Austro-Hungarians", 1, 1, 0),
        ("Germans", "Australians", 1, 1, 0), ("Persians", "Ethiopians", 1, 1, 0), ("Danes", "Austro-Hungarians", 1, 0, 1),
        ("Persians", "Argentines", 1, 1, 0), ("Swedes", "Greeks", 1, 0, 1), ("Japanese", "Dutch", 1, 1, 0),
        ("Australians", "Colombians", 1, 1, 0), ("Brazilians", "Chinese", 1, 0, 1), ("Belgians", "Austro-Hungarians", 1, 1, 0),
        ("Peruvians", "Chinese", 1, 0, 1), ("Italians", "Ethiopians", 1, 0, 1), ("Brazilians", "Russians", 1, 0, 1),
        ("British", "Chinese", 1, 1, 0), ("Australians", "Dutch", 1, 0, 1), ("Brazilians", "Chileans", 1, 0, 1),
        ("Argentines", "Colombians", 1, 0, 1), ("Brazilians", "Ottomans", 1, 0, 1), ("Russians", "Germans", 1, 0, 1),
        ("Argentines", "Swedes", 1, 0, 1), ("Russians", "Chinese", 1, 0, 0), ("Chileans", "United States", 1, 0, 1),
        ("Brazilians", "Italians", 1, 1, 0), ("Danes", "Ethiopians", 1, 1, 0), ("French", "Germans", 1, 1, 0),
        ("Russians", "Belgians", 1, 0, 1), ("Italians", "Germans", 1, 1, 0), ("Greeks", "British", 1, 0, 1),
        ("Chileans", "Chinese", 1, 0, 1), ("Russians", "Chileans", 1, 1, 0),
    };

    /// <summary>And on the versions before.</summary>
    private static readonly (string A, string B, int Played, int WinsA, int LossesA)[] PairsBefore =
    {
        ("Argentines", "United States", 6, 5, 0), ("Brazilians", "United States", 5, 1, 4), ("United States", "French", 4, 2, 2),
        ("Koreans", "Mexicans", 3, 0, 3), ("British", "Japanese", 3, 1, 2), ("Japanese", "Brazilians", 3, 2, 1),
        ("United States", "Austro-Hungarians", 3, 1, 2), ("Australians", "Chinese", 3, 2, 1), ("United States", "Mexicans", 3, 0, 3),
        ("Mexicans", "British", 3, 2, 1), ("French", "Ethiopians", 3, 1, 2), ("Greeks", "Germans", 2, 0, 2),
        ("Italians", "British", 2, 0, 2), ("British", "Argentines", 2, 0, 2), ("Ethiopians", "Germans", 2, 0, 2),
        ("Persians", "Australians", 2, 1, 1), ("Italians", "Mexicans", 2, 1, 0), ("Colombians", "Mexicans", 2, 0, 1),
        ("Koreans", "Argentines", 2, 1, 1), ("United States", "Ottomans", 2, 1, 1), ("British", "Koreans", 2, 2, 0),
        ("French", "Argentines", 2, 0, 1), ("Japanese", "Argentines", 2, 1, 1), ("Germans", "Mexicans", 2, 1, 1),
        ("Ottomans", "Argentines", 2, 1, 1), ("Ethiopians", "Argentines", 2, 0, 2), ("United States", "Japanese", 2, 0, 1),
        ("Austro-Hungarians", "Brazilians", 2, 1, 1), ("United States", "Russians", 2, 1, 1), ("Ethiopians", "British", 2, 2, 0),
        ("Argentines", "Chinese", 2, 1, 1), ("Mexicans", "Austro-Hungarians", 2, 2, 0), ("Australians", "United States", 2, 2, 0),
        ("Brazilians", "Argentines", 2, 1, 1), ("Ottomans", "Mexicans", 1, 0, 1), ("Argentines", "Italians", 1, 1, 0),
        ("British", "Peruvians", 1, 0, 1), ("Italians", "French", 1, 1, 0), ("French", "Ottomans", 1, 0, 1),
        ("Italians", "Colombians", 1, 0, 1), ("Swedes", "Colombians", 1, 0, 1), ("Russians", "Dutch", 1, 0, 1),
        ("Italians", "United States", 1, 0, 1), ("Japanese", "Mexicans", 1, 0, 1), ("Chinese", "Swedes", 1, 0, 1),
        ("Egyptians", "British", 1, 0, 1), ("Ethiopians", "Belgians", 1, 1, 0), ("French", "Austro-Hungarians", 1, 0, 1),
        ("Australians", "Japanese", 1, 1, 0), ("Colombians", "Austro-Hungarians", 1, 1, 0), ("Koreans", "Brazilians", 1, 1, 0),
        ("Belgians", "Mexicans", 1, 1, 0), ("Swedes", "Japanese", 1, 1, 0), ("Belgians", "Dutch", 1, 0, 1),
        ("Italians", "Russians", 1, 1, 0), ("Germans", "Austro-Hungarians", 1, 1, 0), ("Argentines", "Dutch", 1, 1, 0),
        ("Mexicans", "Dutch", 1, 0, 1), ("Brazilians", "Mexicans", 1, 0, 1), ("Swedes", "Belgians", 1, 0, 1),
        ("Persians", "Swedes", 1, 1, 0), ("Argentines", "Peruvians", 1, 1, 0), ("Chileans", "Japanese", 1, 1, 0),
        ("Ethiopians", "Austro-Hungarians", 1, 1, 0), ("Germans", "Ottomans", 1, 1, 0), ("Brazilians", "French", 1, 0, 1),
        ("Russians", "Australians", 1, 0, 1), ("Chinese", "Persians", 1, 0, 1), ("Russians", "Austro-Hungarians", 1, 1, 0),
        ("Ottomans", "Ethiopians", 1, 1, 0), ("Argentines", "Belgians", 1, 1, 0), ("United States", "Koreans", 1, 0, 0),
        ("United States", "Colombians", 1, 0, 1), ("United States", "Chinese", 1, 1, 0), ("Brazilians", "Australians", 1, 1, 0),
        ("British", "United States", 1, 0, 1), ("United States", "Dutch", 1, 1, 0), ("Australians", "Mexicans", 1, 1, 0),
        ("Brazilians", "Ethiopians", 1, 0, 0), ("Ethiopians", "Chinese", 1, 0, 1), ("Ethiopians", "Colombians", 1, 1, 0),
        ("Belgians", "Brazilians", 1, 0, 1), ("Mexicans", "Chinese", 1, 0, 1), ("Germans", "Chileans", 1, 0, 1),
        ("Argentines", "Mexicans", 1, 0, 1), ("Germans", "Dutch", 1, 1, 0), ("Peruvians", "Belgians", 1, 1, 0),
        ("Egyptians", "United States", 1, 0, 1), ("French", "Dutch", 1, 0, 1), ("Chileans", "Italians", 1, 1, 0),
        ("Argentines", "Chileans", 1, 1, 0), ("Persians", "Koreans", 1, 0, 1), ("French", "Japanese", 1, 0, 1),
        ("Swedes", "British", 1, 0, 1), ("British", "Chileans", 1, 0, 1), ("Belgians", "Ottomans", 1, 1, 0),
        ("Brazilians", "Peruvians", 1, 0, 1), ("Dutch", "Koreans", 1, 0, 1), ("Austro-Hungarians", "Australians", 1, 0, 1),
        ("Germans", "Brazilians", 1, 1, 0), ("Peruvians", "United States", 1, 0, 1), ("Dutch", "British", 1, 1, 0),
        ("Ethiopians", "Mexicans", 1, 0, 1), ("Germans", "United States", 1, 0, 1), ("Argentines", "Australians", 1, 1, 0),
    };

    /// <summary>Who met whom in team games.</summary>
    private static readonly (string A, string B, int Played, int WinsA, int LossesA)[] TeamPairs =
    {
        ("Argentines", "United States", 8, 6, 2), ("Argentines", "Mexicans", 8, 4, 4), ("French", "Russians", 6, 5, 1),
        ("United States", "Austro-Hungarians", 6, 4, 2), ("British", "Argentines", 5, 3, 1), ("French", "United States", 5, 1, 4),
        ("Ethiopians", "Argentines", 5, 3, 2), ("United States", "Mexicans", 4, 4, 0), ("Germans", "Argentines", 4, 1, 3),
        ("British", "Germans", 4, 3, 0), ("French", "Japanese", 4, 3, 1), ("Brazilians", "Japanese", 4, 2, 2),
        ("Argentines", "Brazilians", 4, 1, 3), ("French", "Ethiopians", 4, 3, 1), ("British", "Belgians", 3, 1, 1),
        ("Russians", "Austro-Hungarians", 3, 1, 2), ("Austro-Hungarians", "Germans", 3, 1, 1), ("Koreans", "Argentines", 3, 3, 0),
        ("Argentines", "Italians", 3, 1, 2), ("Italians", "Austro-Hungarians", 3, 2, 1), ("Peruvians", "Ethiopians", 3, 1, 2),
        ("British", "Austro-Hungarians", 3, 1, 2), ("Chileans", "Austro-Hungarians", 3, 0, 2), ("Ethiopians", "Russians", 3, 1, 2),
        ("Peruvians", "Brazilians", 3, 1, 2), ("Peruvians", "Japanese", 3, 0, 2), ("United States", "Japanese", 3, 1, 2),
        ("Brazilians", "Mexicans", 2, 0, 1), ("Brazilians", "Ottomans", 2, 1, 0), ("Mexicans", "Russians", 2, 2, 0),
        ("Mexicans", "Austro-Hungarians", 2, 2, 0), ("Koreans", "Russians", 2, 1, 1), ("Ethiopians", "Mexicans", 2, 1, 1),
        ("Ottomans", "Japanese", 2, 1, 1), ("Germans", "Russians", 2, 0, 2), ("Argentines", "Chinese", 2, 0, 2),
        ("Argentines", "Russians", 2, 1, 1), ("Australians", "Mexicans", 2, 0, 2), ("Australians", "United States", 2, 1, 1),
        ("Japanese", "Austro-Hungarians", 2, 2, 0), ("Austro-Hungarians", "Argentines", 2, 2, 0), ("British", "Russians", 2, 1, 1),
        ("Italians", "British", 2, 0, 2), ("Greeks", "Brazilians", 2, 1, 1), ("Mexicans", "Swedes", 2, 2, 0),
        ("Koreans", "Swedes", 2, 1, 1), ("Brazilians", "United States", 2, 1, 1), ("French", "Chinese", 2, 1, 1),
        ("French", "Brazilians", 2, 2, 0), ("Argentines", "Chileans", 2, 1, 1), ("United States", "Ethiopians", 2, 1, 1),
        ("Swedes", "British", 2, 1, 1), ("Brazilians", "Russians", 2, 1, 1), ("Ottomans", "United States", 2, 2, 0),
        ("Ottomans", "Austro-Hungarians", 2, 2, 0), ("Russians", "United States", 2, 2, 0), ("Ethiopians", "British", 2, 0, 2),
        ("French", "Belgians", 2, 2, 0), ("Brazilians", "Ethiopians", 2, 1, 1), ("United States", "Belgians", 2, 0, 2),
        ("Peruvians", "Germans", 2, 1, 1), ("Australians", "Ethiopians", 2, 1, 1), ("Belgians", "Russians", 2, 2, 0),
        ("French", "British", 2, 0, 2), ("Argentines", "Japanese", 2, 0, 2), ("Swedes", "French", 2, 0, 2),
        ("Peruvians", "French", 2, 0, 2), ("Ottomans", "Argentines", 1, 0, 0), ("Ottomans", "Belgians", 1, 0, 0),
        ("Chinese", "Mexicans", 1, 0, 0), ("Chinese", "Ottomans", 1, 0, 0), ("Koreans", "Austro-Hungarians", 1, 1, 0),
        ("Ethiopians", "Japanese", 1, 1, 0), ("Ottomans", "Mexicans", 1, 1, 0), ("Dutch", "Russians", 1, 1, 0),
        ("Dutch", "United States", 1, 1, 0), ("Germans", "Chinese", 1, 0, 1), ("French", "Australians", 1, 1, 0),
        ("Italians", "Australians", 1, 1, 0), ("Italians", "Russians", 1, 1, 0), ("Argentines", "Colombians", 1, 1, 0),
        ("Australians", "Argentines", 1, 1, 0), ("Australians", "Colombians", 1, 1, 0), ("Swedes", "Austro-Hungarians", 1, 1, 0),
        ("Swedes", "Germans", 1, 1, 0), ("Japanese", "Germans", 1, 1, 0), ("Egyptians", "Germans", 1, 1, 0),
        ("Egyptians", "Argentines", 1, 1, 0), ("Mexicans", "Germans", 1, 1, 0), ("Italians", "Brazilians", 1, 0, 1),
        ("Greeks", "British", 1, 0, 1), ("Ethiopians", "Ottomans", 1, 1, 0), ("Ethiopians", "Koreans", 1, 1, 0),
        ("Japanese", "Koreans", 1, 1, 0), ("Brazilians", "Chinese", 1, 0, 1), ("Italians", "Ethiopians", 1, 0, 1),
        ("Peruvians", "Austro-Hungarians", 1, 0, 1), ("Swedes", "Australians", 1, 1, 0), ("Swedes", "Argentines", 1, 1, 0),
        ("Ottomans", "French", 1, 0, 1), ("Japanese", "Greeks", 1, 0, 1), ("Koreans", "French", 1, 0, 1),
        ("Koreans", "Greeks", 1, 0, 1), ("United States", "Chinese", 1, 0, 1), ("Colombians", "Austro-Hungarians", 1, 0, 1),
        ("Colombians", "Chinese", 1, 0, 1), ("British", "Uzbeks", 1, 1, 0), ("Russians", "Uzbeks", 1, 1, 0),
        ("Koreans", "British", 1, 1, 0), ("Belgians", "Koreans", 1, 1, 0), ("Belgians", "Chileans", 1, 1, 0),
        ("Belgians", "Germans", 1, 1, 0), ("United States", "Canadians", 1, 1, 0), ("Japanese", "Canadians", 1, 1, 0),
        ("United States", "British", 1, 0, 1), ("Swedes", "Ethiopians", 1, 0, 1), ("Koreans", "Chinese", 1, 1, 0),
        ("Ethiopians", "Greeks", 1, 0, 1), ("Russians", "Chileans", 1, 1, 0), ("United States", "Chileans", 1, 1, 0),
        ("Chileans", "British", 1, 0, 0), ("Peruvians", "Italians", 1, 0, 1), ("Koreans", "United States", 1, 0, 1),
        ("Koreans", "Mexicans", 1, 0, 1), ("Austro-Hungarians", "Belgians", 1, 0, 1), ("Ethiopians", "Chileans", 1, 0, 1),
        ("Austro-Hungarians", "Brazilians", 1, 1, 0), ("Australians", "Germans", 1, 0, 1), ("Peruvians", "British", 1, 0, 0),
        ("British", "Japanese", 1, 0, 0), ("Mexicans", "Japanese", 1, 1, 0), ("French", "Mexicans", 1, 0, 1),
        ("Ethiopians", "Dutch", 1, 1, 0), ("Belgians", "Dutch", 1, 1, 0), ("Chinese", "British", 1, 0, 1),
        ("Dutch", "French", 1, 0, 1), ("Dutch", "British", 1, 0, 1), ("Peruvians", "Argentines", 1, 1, 0),
        ("Austro-Hungarians", "Ethiopians", 1, 0, 1), ("Koreans", "Peruvians", 1, 1, 0), ("French", "Austro-Hungarians", 1, 0, 1),
        ("Italians", "United States", 1, 0, 1), ("Italians", "French", 1, 0, 1), ("Peruvians", "United States", 1, 0, 1),
        ("Swedes", "Japanese", 1, 0, 1), ("Mexicans", "Belgians", 1, 1, 0), ("Mexicans", "Peruvians", 1, 1, 0),
        ("Swedes", "Italians", 1, 0, 1), ("Swedes", "Chinese", 1, 0, 1), ("Austro-Hungarians", "Chinese", 1, 0, 1),
    };

    /// <summary>And who was played with.</summary>
    private static readonly (string A, string B, int Played, int WinsA, int LossesA)[] TeamAllies =
    {
        ("United States", "Mexicans", 7, 5, 2), ("Russians", "United States", 4, 2, 2), ("Mexicans", "Japanese", 3, 1, 2),
        ("Germans", "Argentines", 3, 0, 3), ("Brazilians", "French", 3, 2, 1), ("Argentines", "Austro-Hungarians", 3, 0, 3),
        ("Ethiopians", "Brazilians", 3, 0, 3), ("British", "French", 3, 3, 0), ("Argentines", "French", 3, 1, 2),
        ("Argentines", "United States", 2, 1, 1), ("Argentines", "Belgians", 2, 1, 0), ("Mexicans", "Koreans", 2, 2, 0),
        ("French", "Dutch", 2, 1, 1), ("Australians", "Russians", 2, 1, 1), ("Argentines", "Australians", 2, 1, 1),
        ("Swedes", "Argentines", 2, 0, 2), ("Brazilians", "Japanese", 2, 0, 2), ("Argentines", "British", 2, 2, 0),
        ("Italians", "Peruvians", 2, 0, 2), ("Ethiopians", "Austro-Hungarians", 2, 2, 0), ("Koreans", "British", 2, 0, 2),
        ("Chileans", "Germans", 2, 0, 1), ("British", "Ethiopians", 2, 1, 1), ("United States", "Austro-Hungarians", 2, 0, 2),
        ("Argentines", "Peruvians", 2, 0, 2), ("Ethiopians", "Belgians", 2, 1, 1), ("Ethiopians", "Germans", 2, 2, 0),
        ("Peruvians", "British", 2, 1, 0), ("British", "Japanese", 2, 1, 0), ("Swedes", "Russians", 2, 1, 1),
        ("British", "Ottomans", 1, 0, 0), ("Brazilians", "Chinese", 1, 0, 0), ("Mexicans", "Ottomans", 1, 0, 0),
        ("Russians", "Austro-Hungarians", 1, 0, 1), ("Ethiopians", "Ottomans", 1, 1, 0), ("Chinese", "Russians", 1, 1, 0),
        ("Mexicans", "Australians", 1, 0, 1), ("French", "Italians", 1, 1, 0), ("Argentines", "Colombians", 1, 0, 1),
        ("Germans", "United States", 1, 0, 1), ("French", "Austro-Hungarians", 1, 0, 1), ("Swedes", "Japanese", 1, 1, 0),
        ("Austro-Hungarians", "Germans", 1, 0, 1), ("Egyptians", "Austro-Hungarians", 1, 1, 0), ("British", "Mexicans", 1, 1, 0),
        ("Russians", "Germans", 1, 0, 1), ("Italians", "Greeks", 1, 0, 1), ("Brazilians", "British", 1, 1, 0),
        ("Ethiopians", "Japanese", 1, 1, 0), ("Ottomans", "Koreans", 1, 0, 1), ("Chinese", "United States", 1, 1, 0),
        ("Argentines", "Italians", 1, 0, 1), ("Swedes", "Mexicans", 1, 1, 0), ("Japanese", "Ottomans", 1, 0, 1),
        ("British", "Chileans", 1, 0, 1), ("Japanese", "Koreans", 1, 0, 1), ("French", "Greeks", 1, 1, 0),
        ("United States", "Colombians", 1, 0, 1), ("Austro-Hungarians", "Chinese", 1, 1, 0), ("British", "Russians", 1, 1, 0),
        ("Germans", "Uzbeks", 1, 0, 1), ("Koreans", "Belgians", 1, 1, 0), ("United States", "Italians", 1, 1, 0),
        ("United States", "Japanese", 1, 1, 0), ("French", "Canadians", 1, 0, 1), ("United States", "Swedes", 1, 0, 1),
        ("Koreans", "Chinese", 1, 1, 0), ("Chinese", "Argentines", 1, 0, 1), ("Greeks", "Russians", 1, 1, 0),
        ("United States", "Ottomans", 1, 1, 0), ("Chileans", "United States", 1, 0, 1), ("British", "Austro-Hungarians", 1, 0, 0),
        ("Brazilians", "Italians", 1, 1, 0), ("Mexicans", "Brazilians", 1, 0, 1), ("Argentines", "Mexicans", 1, 1, 0),
        ("Austro-Hungarians", "Koreans", 1, 0, 1), ("Peruvians", "Brazilians", 1, 1, 0), ("Argentines", "Brazilians", 1, 1, 0),
        ("Ottomans", "Belgians", 1, 1, 0), ("Ethiopians", "Argentines", 1, 0, 1), ("Chileans", "Ethiopians", 1, 1, 0),
        ("Austro-Hungarians", "Brazilians", 1, 1, 0), ("Russians", "Brazilians", 1, 0, 1), ("Peruvians", "Australians", 1, 0, 1),
        ("Russians", "Dutch", 1, 0, 1), ("Peruvians", "United States", 1, 0, 1), ("Austro-Hungarians", "Belgians", 1, 1, 0),
        ("French", "Chinese", 1, 0, 1), ("Mexicans", "Ethiopians", 1, 0, 1), ("Brazilians", "Koreans", 1, 1, 0),
        ("United States", "French", 1, 1, 0), ("Russians", "Ethiopians", 1, 0, 1), ("Ethiopians", "French", 1, 1, 0),
        ("United States", "Ethiopians", 1, 0, 1), ("French", "Mexicans", 1, 1, 0), ("Belgians", "Peruvians", 1, 0, 1),
        ("Swedes", "Austro-Hungarians", 1, 0, 1), ("Italians", "Chinese", 1, 1, 0),
    };

    /// <summary>Maps of the last month: a few leaders, and the tail of maps played once that every community has.</summary>
    private static readonly (string Map, int Matches)[] Maps =
    {
        ("ESOC_Tassili", 38),
        ("ESOC_Pampas Sierras", 31),
        ("ESOC_Florida", 27),
        ("ESOC_Fertile Crescent", 24),
        ("ESOC_Manchuria", 21),
        ("ESOC_Herald Island", 19),
        ("ESOC_High Plains", 17),
        ("ESOC_Tibet", 15),
        ("ESOC_Arizona", 13),
        ("ESOC_Thar Desert", 12),
        ("ESOC_Kamchatka", 10),
        ("KOTH_Andes", 9),
        ("ESOC_Adirondacks", 8),
        ("ESOC_Baja California", 7),
        ("ESOC_Cascade Range", 6),
        ("ESOC_Indonesia", 5),
        ("ESOC_Yellow River", 4),
        ("Great_Plains", 4),
        ("ESOC_Hudson Bay", 3),
        ("Painted_Desert", 3),
        ("Yucatan", 2),
        ("Bayou", 2),
        ("ESOC_Klondike", 1),
        ("Texcoco", 1),
        ("Araucania", 1),
        ("Honshu", 1),
    };

    /// <summary>Matches a day, oldest first. Uneven and with days off: a series that never dips reads as
    /// decoration.</summary>
    private static readonly int[] PerDay = { 5, 9, 0, 14, 21, 10, 15, 7, 0, 12, 19, 24, 14, 9, 5, 10, 17, 21, 12, 7, 3, 0, 9, 15, 22, 14, 10, 7, 5, 9 };
    private static readonly int[] TeamPerDay = { 1, 1, 0, 1, 2, 1, 2, 1, 0, 1, 2, 2, 1, 1, 1, 1, 2, 2, 1, 1, 0, 0, 1, 2, 2, 1, 1, 1, 1, 1 };

    /// <summary>Rooms opened by hour, UTC.</summary>
    private static readonly int[] ByHour = { 1, 0, 0, 0, 0, 0, 0, 1, 2, 3, 5, 6, 4, 3, 4, 7, 11, 16, 22, 27, 24, 17, 9, 4 };

    /// <summary>How many decks each civilization was read from, and in how many each card was.</summary>
    private static readonly (string Civ, int Decks, (string Card, int Players)[] Cards)[] DeckCards =
    {
        ("UnitedStates", 19, new[]
        {
            ("HCShipMiners2", 19), ("HCFrontierDefenses", 17), ("HCCaliforniaGoldRush", 17), ("HCrevolutioncombat", 16),
            ("HCShipFoodCrates4", 14), ("HCamericandream", 14), ("HCShipFoodCrates3", 12), ("HCShipMiners3", 12),
            ("HCShipNapoleon1", 11), ("HCAdvancedTradingPost", 11), ("HCShipFoodCrates2", 10), ("HCShipMiners1", 10),
            ("HCShipWoodCrates3", 9), ("HCShiprifleman1", 8), ("HCShipLightCavalry4", 7), ("HCShipBlakely1", 7),
            ("HCShipWhitworth3", 7), ("HCShipLightCavalry2", 5), ("HCShipSteamboat2", 5), ("HCcontinentalzouaves1", 5),
            ("HCShipCoveredWagons", 4), ("HCXPUnlockFort2", 3), ("HCShipWoolSheep2", 3), ("HCShipDictator1", 2),
            ("HCbostonteaparty", 2), ("HCShipCoinCrates3", 1), ("HCNativeWarriors", 1), ("HCShipFurTrader2", 1),
            ("HCRoyalMint", 1),
        }),
        ("Argentineans", 17, new[]
        {
            ("HCShipWoodCrates3", 17), ("HCShipGauchos4", 17), ("HCBatallondeCastas", 14), ("HCEarlyCuirassiersTeam", 13),
            ("HCExtractivism", 13), ("HCShipConscriptos2", 13), ("HCHogtie", 12), ("HCShipGauchos3", 11),
            ("HCNavigationSchool", 10), ("HCAduanaSeca", 9), ("HCImprovedBuildings", 9), ("HCRodeo", 8),
            ("HCSanLorenzo", 8), ("HCShipMontonera2", 8), ("HCShipCostumbrismo", 6), ("HCShipEscolta1", 6),
            ("HCDoubleStalls", 6), ("HCShipPasavolantes2", 5), ("HCShipFoodCrates2", 4), ("HCShipAspides2", 4),
            ("HCShipFrigateRepeat2", 4), ("HCShipMontonera1", 3), ("HCShipGauchos1", 3), ("HCShipJinetes1", 2),
            ("HCShipMontonera3", 1), ("HCShipBombardas2", 1), ("HCHandCavalryCombatArgentina", 1), ("HCShipSurgeons", 1),
            ("HCShipGranaderos1", 1),
        }),
        ("Mexicans", 15, new[]
        {
            ("HCMexicanDamage", 15), ("HCShipLanceros2", 14), ("HCShipPresidioWagon", 13), ("HCShipFoodCrates2", 12),
            ("HCShipLanceros4", 12), ("HCShipPresidioWagon2", 11), ("HCInsurgentes", 10), ("HCSupremosPoderes", 10),
            ("HCShipWoodCrates2", 8), ("HCCharreria", 8), ("HCExplorerMexican", 8), ("HCShipFoodCrates3", 7),
            ("HCShipJinetes1", 7), ("HCShipCorvettes1", 6), ("HCShipWoodCrates3", 6), ("HCPanteon", 5),
            ("HCShipLanceros1", 5), ("HCFrontierDefenses", 5), ("HCShipFrigateRepeat2", 4), ("HCShipFoodCrates4", 3),
            ("HCShipWoodCrates4", 3), ("HCShipCorvetteRepeat2", 3), ("HCShipMacheteros1", 2), ("HCImprovedBuildings", 2),
            ("HCMexicanHitPoints", 1), ("HCShipPasavolantes2", 1), ("HCNativelaw", 1), ("HCShipCulebrinas2", 1),
            ("HCCargaDragona", 1),
        }),
        ("French", 13, new[]
        {
            ("HCShipSurgeons", 13), ("HCShipFalconets2", 12), ("HCShipFoodCrates3", 11), ("HCShipHussars2", 11),
            ("HCShipCuirassiers1", 10), ("HCIregularCombatFrench", 9), ("HCExplorerFrench", 8), ("HCShipFalconets3", 8),
            ("HCShipMortars1", 8), ("HCShipFoodCrates1", 8), ("HCUnlockFortVauban", 7), ("HCShipHospitalWagons", 7),
            ("HCShipWoodCrates3", 6), ("HCRegularCombatFrench", 6), ("HCShipCoinCrates3", 5), ("HCShipWoodCrates1", 5),
            ("HCShipFoodCrates4", 4), ("HCShipFoodCrates2", 4), ("HCCavalryCombatFrench", 3), ("HCMercsMamelukes", 3),
            ("HCNorthwestPassage", 3), ("HCShipWoodCrates2", 2), ("HCRangedCavAttackFrench", 2), ("HCShipWoodCrates4", 1),
            ("HCShipCoinCrates2", 1), ("HCShipBalloonsFrench", 1), ("HCShipCoveredWagons", 1), ("HCShipSkirmishers3", 1),
            ("HCXPAdvancedBalloon", 1),
        }),
        ("British", 12, new[]
        {
            ("HCExplorerBritish", 12), ("HCShipCherrybums3", 11), ("HCFatterSheepTeam", 10), ("HCShipFoodCrates2", 9),
            ("HCShipCherrybums2", 9), ("HCShipFoodCrates4", 8), ("HCBritishMuseum", 8), ("HCVictoriaCross", 8),
            ("HCShipFalconets2", 7), ("HCShipFalconets3", 7), ("HCMusketeerGrenadierDamageBritish", 6), ("HCShipMortars1", 6),
            ("HCShipCoveredWagons", 6), ("HCMusketeerGrenadierCombatBritish", 5), ("HCShipFoodCrates3", 5), ("HCShipWoodCrates2", 4),
            ("HCFrontierDefenses", 4), ("HCShipHospitalWagons", 4), ("HCShipAvisoRepeat2", 3), ("HCMoonlightCharge", 3),
            ("HCXPImprovedGrenades", 2), ("HCBartitsu", 2), ("HCRocketShips", 2), ("HCShipWoodCrates4", 1),
            ("HCShipWoodCrates3", 1), ("HCChargeoftheLightBrigade", 1), ("HCShipGreenJacket3", 1), ("HCShipSurgeons", 1),
            ("HCShipRockets1", 1),
        }),
        ("Ethiopians", 10, new[]
        {
            ("HCShipFoodCrates2", 10), ("HCKebraNagast", 9), ("HCShipAfricanoromohorsemen2", 9), ("HCShipFoodCrates3", 8),
            ("HCShipAfricanrevolvingcannons1", 8), ("HCMonolithicChurch", 7), ("HCShipWoodCrates3", 6), ("HCArkofCovenant", 6),
            ("HCRas", 6), ("HCShipAfricanmountaingun", 6), ("HCCartaz", 5), ("HCShipAfricanEscortsItaly1", 5),
            ("HCindustrialgrowth", 5), ("HCShipFoodCrates4", 4), ("HCShipAfricanDimoftar2", 4), ("HCAfricaShipFishingBoatsIndia2", 4),
            ("HCShipCoinCrates4", 3), ("HCShipWoodCrates2", 3), ("HCAfricaShipFishingBoatsIndia1", 3), ("HCCompanhiaMajestatica", 2),
            ("HCShipFoodCrates5", 2), ("HCShipCoinCrates2", 2), ("HCAfricaShipSpiesRussia1", 1), ("HCShipAfricanTigrayLancerPortuguese1", 1),
            ("HCNegus", 1), ("HCShipAfricanDimoftar4", 1), ("HCShipAfricanBowmen2", 1), ("HCEspigueiros", 1),
            ("HCJogodePau", 1),
        }),
        ("Brazilians", 9, new[]
        {
            ("HCBRSkirmisherHitPoints", 9), ("HCBRSkirmisherDamage", 9), ("HCShipFoodCrates2", 8), ("HCShipPasavolantes2", 8),
            ("HCVolunteeringFervor", 7), ("HCShipAspides3", 6), ("HCShipMountedCassadors3", 6), ("HCShipPedreros0", 6),
            ("HCShipConscriptos2", 6), ("HCBRSkirmisherCombat", 5), ("HCShipSlaves5", 5), ("HCXPUnlockFort2", 4),
            ("HCShipSlaves1", 4), ("HCVolantes", 4), ("HCShipFoodCrates3", 3), ("HCOldEmpireCombat", 3),
            ("HCShipAspides2", 3), ("HCPassarola", 3), ("HCRailwayofPetrepolis", 2), ("HCPrivateers2", 2),
            ("HCShipEscolta1", 2), ("HCNativemilitia", 2), ("HCShipWoodCrates2", 1), ("HCShipWoodCrates3", 1),
            ("HCTheFireofTongues", 1), ("HCSenzalas", 1), ("HCCapoeira", 1), ("HCShipCorvetteRepeat2", 1),
            ("HCShipCulebrinas2", 1),
        }),
        ("Austrohungarians", 8, new[]
        {
            ("HCEUShipFalconets2AH", 8), ("HCEUShipSettlerWagons2AH", 8), ("HCEUAdvancedBalloonAH", 7), ("HCMilitaryFrontierAH", 7),
            ("HCEUShipTrabanten3AH", 6), ("HCEUShipSettlerWagonsTeamAH", 6), ("HCEUMagyarDamageTeamAH", 5), ("HCEUShipTrabanten2AH", 5),
            ("HCEUConestogaWagonsTeamAH", 5), ("HCEUExplorerEvidenzburochef", 5), ("HCEUShipCaravels2AH", 5), ("HCEUMagyarCombatAH", 4),
            ("HCEUCavalryCombatAH", 4), ("HCEUShipSettlerWagons1AH", 3), ("HCEUNativeWarriorsAH", 3), ("HCREVShipGatlingGuns", 3),
            ("HCEUShipMortars1AH", 3), ("HCEUShipFoodCrates2AH", 2), ("HCEUShipWoodCrates2AH", 2), ("HCEUShipFoodCrates3AH", 2),
            ("HCEUShipHussars1AH", 2), ("HCEUShipFoodCrates4AH", 1), ("HCEUShipWoodCrates3AH", 1), ("HCEURoyalMintAH", 1),
            ("HCEUShipBalloonsAH", 1), ("HCREVShipIronclads", 1), ("HCEUShipCoveredWagonsAH", 1), ("HCEUShipSurgeons2AH", 1),
            ("HCMercsHackapellsGerman", 1),
        }),
        ("Japanese", 7, new[]
        {
            ("HCRenderingPlant", 7), ("HCRoyalMint", 6), ("HCRefrigeration", 6), ("HCTextileMills", 6),
            ("HCNavalCombat", 5), ("HCSustainableAgriculture", 5), ("HCMercenaryLoyalty", 5), ("HCImprovedBuildings", 5),
            ("HCShipFoodCrates1", 4), ("HCShipWoodCrates1", 4), ("HCAdvancedDock", 4), ("HCCigarRoller", 3),
            ("HCShipCoinCrates1", 3), ("HCXPWhaleOil", 3), ("HCExoticHardwoods", 3), ("HCFoodSilos", 3),
            ("HCRumDistillery", 2), ("HCAdmirality", 2),
        }),
        ("Germans", 6, new[]
        {
            ("HCNavalGunners", 6), ("HCXPImprovedGrenades", 6), ("HCNavalCombat", 5), ("HCHouseEstates", 5),
            ("HCShipFoodCrates2", 4), ("HCShipFoodCrates3", 4), ("HCLongRangeCombatGe", 4), ("HCShipBattleship2", 4),
            ("HCShipMonitors2", 4), ("HCShipWoodCrates3", 3), ("HCAkademischeFreischar", 3), ("HCShipHospitalWagons", 3),
            ("HCShipHussars2", 3), ("HCShipSettlers4", 3), ("HCShipSettlerWagons2", 2), ("HCShipBattleShipTEAM1", 2),
            ("HCShipSettlerWagons4", 2), ("HCZollverein", 2), ("HCJagerbuchse", 2), ("HCShipFoodCrates4", 1),
            ("HCShipCoinCrates3", 1), ("HCShipDragoons1", 1), ("HCShipSettlers3", 1), ("HCShipAvisoRepeat2", 1),
            ("HCShipSkirmishers1", 1), ("HCCheaperManors", 1), ("HCJunker", 1), ("HCShipTelegrafentruppen2", 1),
            ("HCShipSettlerWagonsTeam", 1),
        }),
        ("Koreans", 6, new[]
        {
            ("HCShipFoodCrates2", 6), ("HCShipFoodCrates1", 6), ("HCShipFoodCrates4", 5), ("HCShipWoodCrates4", 5),
            ("HCShipFoodCrates3", 4), ("HCPioneers", 4), ("HCImprovedBuildings", 4), ("HCShipCoinCrates4", 4),
            ("HCCheapDocksTeam", 4), ("HCRenderingPlant", 3), ("HCRoyalMint", 3), ("HCShipWoodCrates2", 3),
            ("HCAdvancedDock", 3), ("HCMercsManchu", 3), ("HCShipCoinCrates2", 2), ("HCRefrigeration", 2),
            ("HCShipWoodCrates1", 2), ("HCShipWoodCrates3", 2), ("HCShipCoinCrates1", 2), ("HCTextileMills", 1),
            ("HCNavalCombat", 1), ("HCMercenaryLoyalty", 1), ("HCShipCoinCrates3", 1), ("HCShipGoats1", 1),
            ("HCShipGoats2", 1), ("HCSilversmith", 1), ("HCXPLandGrab", 1), ("HCFishMarket", 1),
            ("HCSawmills", 1),
        }),
        ("Australians", 5, new[]
        {
            ("HCmusketwars", 5), ("HCShipFoodCrates2", 4), ("HCheadrangers2", 4), ("HCShipParrott1", 4),
            ("HCShipWhitworth3", 4), ("HCShipWoodCrates4", 3), ("HCWarriorInitiation", 3), ("HCKoalaFur", 3),
            ("HCShipCoveredWagons", 3), ("HCShipCoinCrates4", 3), ("HCheadrangers1", 3), ("HCShipFoodCrates3", 2),
            ("HCrebelcombat", 2), ("HCTeamKangaroo", 2), ("HCImprovedBuildings", 2), ("HCNativeWarriors", 2),
            ("HCShipWoodCrates2", 1), ("HCShipWoodCrates3", 1), ("HCNativeLore", 1), ("HCFrontierDefenses", 1),
            ("HCautotracker1", 1), ("HCPetDingoes", 1), ("HCShipCoinCrates2", 1), ("HCXPUnlockFort2", 1),
            ("HCshipVapor2", 1), ("HCAdvancedTradingPost", 1), ("HCShipriflemen1Australian", 1), ("HCRoyalMint", 1),
        }),
        ("Belgians", 5, new[]
        {
            ("HCShipFoodCrates4", 5), ("HCShipAvisoRepeat2", 5), ("HCShipBalloons", 4), ("HCShipSettlers2", 4),
            ("HCShipHospitalWagons", 4), ("HCShipFoodCrates3", 3), ("HCCavalryCombatDutch", 3), ("HCShipSettlers3", 3),
            ("HCNativeWarriors", 3), ("HCAdvancedTradingPost", 3), ("HCNativeCombat", 3), ("HCShipCaravels1", 2),
            ("HCShipFoodCrates2", 2), ("HCShipDragoons1", 2), ("HCShipWoodCrates4", 2), ("HCShipSurgeons", 2),
            ("HCXPShipHorseArtillery1", 2), ("HCShipWoodCrates3", 1), ("HCShipCoinCrates3", 1), ("HCShipCannons1", 1),
            ("HCShipFloatingBatteryRepeat1", 1), ("HCShipBattleship2", 1), ("HCShipCoveredWagons", 1), ("HCPioneers", 1),
            ("HCREVShipGatlingGuns", 1), ("HCREVShipIronclads", 1), ("HCXPAdvancedBalloon", 1), ("HCRoyalMint", 1),
        }),
        ("Italians", 4, new[]
        {
            ("HCShipAvisoRepeat2", 4), ("HCShipFoodCrates2", 3), ("HCShipBalloons", 3), ("HCShipFalconets2", 3),
            ("HCShipSurgeons", 3), ("HCAdvancedTradingPost", 3), ("HCNativeWarriors", 3), ("HCShipFoodCrates3", 2),
            ("HCXPAssassins", 2), ("HCShipMerchants3", 2), ("HCREVShipGatlingGuns", 2), ("HCShipCoveredWagons", 2),
            ("HCShipHospitalWagons", 2), ("HCRoyalMint", 2),
        }),
        ("Dutch", 4, new[]
        {
            ("HCShipFoodCrates3", 4), ("HCShipFoodCrates2", 3), ("HCShipWoodCrates3", 3), ("HCInfantryCombatDutch", 3),
            ("HCShipFalconets2", 3), ("HCExplorerDutch", 3), ("HCShipHospitalWagons", 3), ("HCCavalryCombatDutch", 3),
            ("HCShipWoodCrates2", 2), ("HCFrontierDefenses", 2), ("HCBanks2", 2), ("HCXPUnlockFort2", 2),
            ("HCShipAvisoRepeat2", 2), ("HCXPAdvancedBalloon", 2),
        }),
        ("Ottomans", 3, new[]
        {
            ("HCSilkRoadTeam", 3), ("HCShipSettlers3", 3), ("HCWOLAURKouloughli1", 3), ("HCShipFoodCrates2", 2),
            ("HCShipFoodCrates3", 2), ("HCJanissaryCombatOttoman", 2), ("HCFrontierDefenses", 2), ("HCFrontierDefenses2", 2),
            ("HCShipFalconets3", 2), ("HCShipCoveredWagons", 2), ("HCShipCoveredWagons2", 2), ("HCShipWoodCrates2", 1),
            ("HCJanissaryCost", 1), ("HCExplorerOttoman", 1), ("HCShipSpahis3", 1),
        }),
        ("Russians", 3, new[]
        {
            ("HCExplorerRussian", 3), ("HCShipSettlers1", 3), ("HCShipFoodCrates4", 2), ("HCXPSuvorovReforms", 2),
            ("HCShipFalconets2", 2), ("HCStreletsCombatRussian", 2), ("HCXPShipSpies2", 2), ("HCShipBalloons", 2),
            ("HCShipWoodCrates4", 2), ("HCShipDragoons1", 2), ("HCShipSettlers2", 1), ("HCShipSurgeons", 1),
            ("HCShipFalconets3", 1), ("HCRansack", 1),
        }),
        ("Chinese", 2, new[]
        {
            ("HCShipFoodCrates3", 2), ("HCShipFoodCrates4", 2), ("HCShipWoodCrates4", 2), ("HCImprovedBuildings", 2),
            ("HCShipFoodCrates2", 1), ("HCShipWoodCrates2", 1), ("HCShipFoodCrates1", 1), ("HCShipCoinCrates4", 1),
            ("HCShipFoodCrates5", 1), ("HCPioneers", 1), ("HCShipWoodCrates3", 1), ("HCAdvancedDock", 1),
            ("HCShipWoodCrates5", 1), ("HCShipCoinCrates2", 1),
        }),
        ("Peruvians", 2, new[]
        {
            ("HCShipFoodCrates2", 2), ("HCShipPasavolantes2", 2), ("HCPeruGrieve1Age3", 2), ("HCPeruNationalReconstruction", 2),
            ("HCShipFoodCrates4", 1), ("HCPeruPeruBolivianConfederation", 1), ("HCShipCorvettes1", 1), ("HCPeruCholos3", 1),
            ("HCSouthernWool", 1), ("HCShipCorvetteRepeat2", 1), ("HCShipFrigateRepeat2", 1), ("HCPeruCholos4", 1),
            ("HCPeruToTheLastCartridge", 1), ("HCPeruGimmick", 1),
        }),
        ("Colombians", 2, new[]
        {
            ("HCShipJuanas3", 2), ("HCShipIndependentista2", 2), ("HCSelfSusteinance", 2), ("HCShipPasavolantes2", 2),
            ("HCShipConscriptos2", 2), ("HCShipFoodCrates2", 1), ("HCPasionporlaPatria", 1), ("HCHaversack", 1),
            ("HCShipMacheteros2", 1), ("HCShipPedreros0", 1), ("HCShipCorvetteRepeat2", 1), ("HCShipIndependentista1", 1),
            ("HCShipJuanas4", 1), ("HCShipJuanas1", 1),
        }),
        ("Swedish", 2, new[]
        {
            ("HCShipFoodCrates2", 2), ("HCNativeWarriors", 2), ("HCConestogaWagonsTeam", 2), ("HCShipHussars2", 2),
            ("HCShipFoodCrates4", 1), ("HCShipCoinCrates2", 1), ("HCXPAssassins", 1), ("HCShipFalconets2", 1),
            ("HCRoyalMint", 1), ("HCShipBalloons", 1), ("HCShipMortars1", 1), ("HCShipCoveredWagons", 1),
            ("HCShipHospitalWagons", 1), ("HCRefrigeration", 1),
        }),
        ("Chileans", 2, new[]
        {
            ("HCShipRotos3", 2), ("HCShipLancerosChile2", 2), ("HCImprovedBuildingsChile", 2), ("HCCombateIquique", 2),
            ("HCShipRotos2", 1), ("HCShipRotos4", 1), ("HCShipFoodCratesChile2", 1), ("HCShipPasavolantesChile1", 1),
            ("HCDesertCombatChile", 1), ("HCShipBombardasChile", 1), ("HCCorderoMagallanico", 1), ("HCShipYungayosChile1", 1),
            ("HCShipRotos1", 1), ("HCFrontierCombatChile", 1),
        }),
    };
}
