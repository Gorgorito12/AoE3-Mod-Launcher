using System.Collections.Generic;

namespace WarsOfLibertyLauncher.Localization;

/// <summary>
/// The Clasificación page's podium, age groups and "Your position" (design 93). Merged into the one
/// table by the static constructor in <c>Strings.Rating.cs</c>, where a duplicate key throws.
/// Spanish is es-419 with tuteo.
/// </summary>
public static partial class Strings
{
    private static readonly Dictionary<string, Dictionary<string, string>> RankingTable = new()
    {
        // The summary at the top right: the figures are drawn apart, in the mono face.
        ["RkCountRanked"] = new() { [LangEn] = " ranked · ", [LangEs] = " clasificados · " },
        ["RkCountInactive"] = new() { [LangEn] = " inactive, not shown", [LangEs] = " inactivos, no se muestran" },
        ["RkCountInactiveOne"] = new() { [LangEn] = " inactive, not shown", [LangEs] = " inactivo, no se muestra" },
        ["RkYouOffTableTitle"] = new() { [LangEn] = "You are off the table.", [LangEs] = "Estás fuera de la tabla." },
        ["RkYouOffTableBody"] = new() { [LangEn] = "You haven't played a rated match in {0} days. Play one to come back. You keep your ELO ({1}).", [LangEs] = "Llevas {0} días sin jugar una partida puntuada. Juega una para volver. Conservas tu ELO ({1})." },
        ["RkCountPlacing"] = new() { [LangEn] = " in placement", [LangEs] = " en posicionamiento" },

        // The table's groups.
        ["RkGroupTip"] = new() { [LangEn] = "{0}: {1}. The badge depends only on the ELO, not on the place.", [LangEs] = "{0}: {1}. La insignia depende solo del ELO, no del puesto." },
        ["RkGroupPlacing"] = new() { [LangEn] = "IN PLACEMENT", [LangEs] = "EN POSICIONAMIENTO" },
        // Design 107: the peak in gold, the placement tiles and their squares.
        ["RkPeakAtBestTip"] = new() { [LangEn] = "At their best, reached on {0}", [LangEs] = "Está en su máximo, alcanzado el {0}" },
        ["RkPlacingTileTip"] = new() { [LangEn] = "{0}: {1} of {2} rated matches. No place until they finish them.", [LangEs] = "{0}: {1} de {2} partidas puntuadas. No tiene puesto hasta terminarlas." },
        ["RkPlacingTileOwnTip"] = new() { [LangEn] = "Your placement: {0} of {1} rated matches.", [LangEs] = "Tu posicionamiento: {0} de {1} partidas puntuadas." },
        ["RkSegPlayed"] = new() { [LangEn] = "Played", [LangEs] = "Jugada" },
        ["RkSegToPlay"] = new() { [LangEn] = "To play", [LangEs] = "Por jugar" },
        ["RkSegWin"] = new() { [LangEn] = "Match {0}: win", [LangEs] = "Partida {0}: victoria" },
        ["RkSegLoss"] = new() { [LangEn] = "Match {0}: loss", [LangEs] = "Partida {0}: derrota" },
        ["RkGroupPlayers"] = new() { [LangEn] = "{0} players", [LangEs] = "{0} jugadores" },
        ["RkGroupPlayerOne"] = new() { [LangEn] = "1 player", [LangEs] = "1 jugador" },
        ["RkGroupPlacingTip"] = new() { [LangEn] = "Discovery: they haven't played their {0} rated matches yet. They have no place until they do.", [LangEs] = "Descubrimiento: todavía no jugaron sus {0} partidas puntuadas. No tienen puesto hasta terminarlas." },
        ["RkGroupPlacingTipPlain"] = new() { [LangEn] = "Discovery: they haven't finished their placement matches yet. They have no place until they do.", [LangEs] = "Descubrimiento: todavía no terminaron sus partidas de posicionamiento. No tienen puesto hasta terminarlas." },

        // The podium.
        ["RkPeakShort"] = new() { [LangEn] = "peak {0}", [LangEs] = "máx. {0}" },
        ["RkEloLabel"] = new() { [LangEn] = "ELO", [LangEs] = "ELO" },
        ["RkInMonth"] = new() { [LangEn] = "in {0}", [LangEs] = "en {0}" },
        ["RkClimbTipOne"] = new() { [LangEn] = "This month: {0} → {1} · {2} match", [LangEs] = "Este mes: {0} → {1} · {2} partida" },
        ["RkClimbTip"] = new() { [LangEn] = "This month: {0} → {1} · {2} matches", [LangEs] = "Este mes: {0} → {1} · {2} partidas" },
        ["RkClimbTipPlain"] = new() { [LangEn] = "ELO gained this month.", [LangEs] = "ELO ganado este mes." },

        // "Your position".
        ["RkYouTitle"] = new() { [LangEn] = "Your position", [LangEs] = "Tu posición" },
        ["RkYouProfile"] = new() { [LangEn] = "View my profile →", [LangEs] = "Ver mi perfil →" },
        ["RkYouOf"] = new() { [LangEn] = "of {0}", [LangEs] = "de {0}" },
        ["RkYouFirst"] = new() { [LangEn] = "You're first on the table.", [LangEs] = "Vas primero en la tabla." },
        ["RkYouPrivate"] = new() { [LangEn] = "You are not on the public table: your rating is hidden. Turn on \"Show my ELO\" in Settings › Games to appear again.", [LangEs] = "No estás en la tabla pública: tu ELO está oculto. Activa «Mostrar mi ELO» en Ajustes › Partidas para volver a aparecer." },
        ["RkYouNext"] = new() { [LangEn] = "You need {0} ELO to reach place {1}.", [LangEs] = "Te faltan {0} ELO para el {1}.º puesto." },
        ["RkBadgePoints"] = new() { [LangEn] = "{0} points to ", [LangEs] = "Te faltan {0} puntos para " },
        ["RkBadgePointsOne"] = new() { [LangEn] = "1 point to ", [LangEs] = "Te falta 1 punto para " },
        ["RkBadgeTip"] = new() { [LangEn] = "Each badge is a fixed ELO range. The bar is how far up your own you are.", [LangEs] = "Cada insignia es un rango fijo de ELO. La barra es lo avanzado que vas dentro del tuyo." },
        ["RkYouLeftOne"] = new() { [LangEn] = "1 rated match left to enter the table.", [LangEs] = "Te queda 1 partida puntuada para entrar en la tabla." },
        ["RkYouLeft"] = new() { [LangEn] = "{0} rated matches left to enter the table.", [LangEs] = "Te quedan {0} partidas puntuadas para entrar en la tabla." },
        ["RkYouProvisionalTip"] = new() { [LangEn] = "Provisional ELO: it settles during placement. Only you see it.", [LangEs] = "ELO provisional: se ajusta durante el posicionamiento. Solo lo ves tú." },

        ["RkInactiveTip"] = new() { [LangEn] = "Inactive: {0} days without a rated match. The place is kept.", [LangEs] = "Inactivo: lleva {0} días sin jugar una partida puntuada. Conserva su puesto en la tabla." },
    };
}
