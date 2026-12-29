using System.Collections.Generic;

namespace WarsOfLibertyLauncher.Localization;

/// <summary>What leads somewhere, and the way back (design 168). Merged by <c>Strings.Rating.cs</c>.</summary>
public static partial class Strings
{
    private static readonly Dictionary<string, Dictionary<string, string>> LinksTable = new()
    {
        ["ReturnRooms"] = new() { [LangEn] = "Back to Rooms", [LangEs] = "Volver a Salas" },
        ["ReturnTournaments"] = new() { [LangEn] = "Back to Tournaments", [LangEs] = "Volver a Torneos" },
        ["ReturnTournament"] = new() { [LangEn] = "Back to the tournament", [LangEs] = "Volver al torneo" },
        ["ReturnRanking"] = new() { [LangEn] = "Back to Ranking", [LangEs] = "Volver a Clasificación" },
        ["ReturnMatches"] = new() { [LangEn] = "Back to Matches", [LangEs] = "Volver a Partidas" },
        ["ReturnHighlights"] = new() { [LangEn] = "Back to Highlights", [LangEs] = "Volver a Destacados" },
        ["ReturnStats"] = new() { [LangEn] = "Back to Statistics", [LangEs] = "Volver a Estadísticas" },
        ["ReturnCiv"] = new() { [LangEn] = "Back to the civilization", [LangEs] = "Volver a la civilización" },
        ["ReturnLibrary"] = new() { [LangEn] = "Back to Library", [LangEs] = "Volver a Biblioteca" },
        // In a profile's window: a player's name, or one's own page.
        ["ReturnMyProfile"] = new() { [LangEn] = "My profile", [LangEs] = "Mi perfil" },
        ["ReturnTo"] = new() { [LangEn] = "Back to {0}", [LangEs] = "Volver a {0}" },

        ["LinkCiv"] = new() { [LangEn] = "{0}: see its card", [LangEs] = "{0}: ver su ficha" },
        ["LinkCivCard"] = new() { [LangEn] = "Card", [LangEs] = "Ficha" },
        ["LinkCivCardOf"] = new() { [LangEn] = "See the card of {0}", [LangEs] = "Ver la ficha de {0}" },
        ["LinkCivGames"] = new() { [LangEn] = "See its matches", [LangEs] = "Ver sus partidas" },
        ["LinkCivGamesTip"] = new() { [LangEn] = "See the matches with this civilization", [LangEs] = "Ver las partidas con esta civilización" },
        ["LinkMap"] = new() { [LangEn] = "Matches on {0}", [LangEs] = "Partidas en {0}" },
        ["LinkTournament"] = new() { [LangEn] = "See the tournament", [LangEs] = "Ver el torneo" },
        ["LinkMatch"] = new() { [LangEn] = "See the match", [LangEs] = "Ver la partida" },
        ["LinkInHistory"] = new() { [LangEn] = "See it in your history", [LangEs] = "Ver en tu historial" },
        ["LinkRankGuide"] = new() { [LangEn] = "See the rank guide", [LangEs] = "Ver la guía de rangos" },
        ["LinkPlace"] = new() { [LangEn] = "See this place in the ranking", [LangEs] = "Ver su sitio en la clasificación" },
        ["LinkMod"] = new() { [LangEn] = "{0}: see it in the Library", [LangEs] = "{0}: ver en la Biblioteca" },
        ["LinkMatchOlder"] = new()
        {
            [LangEn] = "That match is older than the ones kept here.",
            [LangEs] = "Esa partida es más vieja de lo que se guarda aquí.",
        },

        // Under a mod's buttons in the Library.
        ["LibBoxesTitle"] = new() { [LangEn] = "MULTIPLAYER", [LangEs] = "MULTIJUGADOR" },
        ["LibBoxOpen"] = new() { [LangEn] = "{0} open rooms", [LangEs] = "{0} salas abiertas" },
        ["LibBoxOpenOne"] = new() { [LangEn] = "1 open room", [LangEs] = "1 sala abierta" },
        ["LibBoxNoneOpen"] = new() { [LangEn] = "No open rooms", [LangEs] = "Ninguna sala abierta" },
        ["LibBoxPlaying"] = new() { [LangEn] = "{0} matches in progress", [LangEs] = "{0} partidas en curso" },
        ["LibBoxPlayingOne"] = new() { [LangEn] = "1 match in progress", [LangEs] = "1 partida en curso" },
        ["LibBoxNonePlaying"] = new() { [LangEn] = "No match in progress", [LangEs] = "Ninguna partida en curso" },
        ["LibBoxEnded"] = new() { [LangEn] = "Ended {0}", [LangEs] = "Terminó {0}" },
        ["LibBoxWonBy"] = new() { [LangEn] = "{0} won", [LangEs] = "ganó {0}" },
        ["LibBoxMedals"] = new() { [LangEn] = "{0} of {1} medals", [LangEs] = "{0} de {1} medallas" },
        ["LibBoxLastMedal"] = new() { [LangEn] = "The last one, {0}", [LangEs] = "La última, {0}" },
        ["LibBoxSeeMedals"] = new() { [LangEn] = "See them", [LangEs] = "Verlas" },

        ["MatchesPickMap"] = new() { [LangEn] = "Map: {0}", [LangEs] = "Mapa: {0}" },
        ["MatchesPickClear"] = new() { [LangEn] = "Remove {0}", [LangEs] = "Quitar {0}" },
    };
}
