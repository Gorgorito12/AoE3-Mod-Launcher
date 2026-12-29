using System.Collections.Generic;

namespace WarsOfLibertyLauncher.Localization;

/// <summary>Always something to do with a friend (design 168): play, tell me, the match under way, how it
/// ended and the matches in the conversation. Merged by <c>Strings.Rating.cs</c>.</summary>
public static partial class Strings
{
    private static readonly Dictionary<string, Dictionary<string, string>> FriendsPlayTable = new()
    {
        ["FrBtnPlay"] = new() { [LangEn] = "Play", [LangEs] = "Jugar" },
        ["FrBtnCheer"] = new() { [LangEn] = "Congratulate", [LangEs] = "Felicitar" },
        ["FrDoPlay"] = new() { [LangEn] = "Open a room and invite", [LangEs] = "Abrir sala e invitar" },
        ["FrDoCheer"] = new() { [LangEn] = "Congratulate them", [LangEs] = "Felicitar" },
        ["FrCheerDraft"] = new() { [LangEn] = "Well played!", [LangEs] = "¡Bien jugado!" },

        ["FrStripOnline"] = new() { [LangEn] = "{0} is online", [LangEs] = "{0} está en línea" },
        ["FrStripOnlineBody"] = new() { [LangEn] = "Open a room for friends and they get your invitation.", [LangEs] = "Abre una sala de amigos y le llega tu invitación." },
        ["FrStripOffline"] = new() { [LangEn] = "{0} is offline", [LangEs] = "{0} está sin conexión" },
        ["FrStripOfflineBody"] = new() { [LangEn] = "One notice, once, when they come in.", [LangEs] = "Un aviso, una sola vez, cuando entre." },
        ["FrTellOnlineTip"] = new() { [LangEn] = "Tell me when they connect", [LangEs] = "Avisarme cuando se conecte" },
        ["FrRoomFull"] = new() { [LangEn] = "room full, {0} of {1}", [LangEs] = "sala llena, {0} de {1}" },
        ["FrTellSeat"] = new() { [LangEn] = "Tell me if a seat frees", [LangEs] = "Avisarme si hay hueco" },

        ["FrPlayPick"] = new()
        {
            [LangEn] = "Mark whom you invite. The room opens at the right size and everyone gets the invitation.",
            [LangEs] = "Marca a quién invitas. La sala se abre del tamaño justo y la invitación les llega a todos.",
        },
        ["FrPlayNone"] = new() { [LangEn] = "With nobody marked, the room is open to all your friends.", [LangEs] = "Sin marcar a nadie, la sala queda abierta para todos tus amigos." },
        ["FrPlayRoom"] = new() { [LangEn] = "{0} room", [LangEs] = "Sala {0}" },
        ["FrPlayFull"] = new() { [LangEn] = "everyone is here", [LangEs] = "están completos" },
        ["FrPlayMissingOne"] = new() { [LangEn] = "1 player short, another friend can join", [LangEs] = "falta 1 jugador, puede entrar otro amigo" },
        ["FrPlayMissing"] = new() { [LangEn] = "{0} players short, another friend can join", [LangEs] = "faltan {0} jugadores, puede entrar otro amigo" },
        ["FrPlayOpen"] = new() { [LangEn] = "Open and invite", [LangEs] = "Abrir e invitar" },
        ["FrPlayOpenMany"] = new() { [LangEn] = "Open and invite {0}", [LangEs] = "Abrir e invitar a {0}" },
        ["FrInAnotherRoom"] = new() { [LangEn] = "In another room", [LangEs] = "En otra sala" },
        ["FrInYourRoom"] = new() { [LangEn] = "In your room", [LangEs] = "En tu sala" },
        ["FrCameIn"] = new() { [LangEn] = "Already in", [LangEs] = "Ya entró" },

        ["FrAnd"] = new() { [LangEn] = "and", [LangEs] = "y" },
        ["FrVersus"] = new() { [LangEn] = "against {0}", [LangEs] = "contra {0}" },
        ["FrJustPlayed"] = new() { [LangEn] = "Just played", [LangEs] = "Acaban de jugar" },
        ["FrWon"] = new() { [LangEn] = "{0} won", [LangEs] = "{0} ganó" },
        ["FrLost"] = new() { [LangEn] = "{0} lost", [LangEs] = "{0} perdió" },
        ["FrWonWord"] = new() { [LangEn] = "won", [LangEs] = "ganó" },
        ["FrLostWord"] = new() { [LangEn] = "lost", [LangEs] = "perdió" },
        ["FrWonWordMany"] = new() { [LangEn] = "won", [LangEs] = "ganaron" },
        ["FrLostWordMany"] = new() { [LangEn] = "lost", [LangEs] = "perdieron" },
        ["FrWonAgo"] = new() { [LangEn] = "Won {0} ago", [LangEs] = "Ganó hace {0}" },
        ["FrLostAgo"] = new() { [LangEn] = "Lost {0} ago", [LangEs] = "Perdió hace {0}" },
        ["FrAgo"] = new() { [LangEn] = "{0} ago", [LangEs] = "hace {0}" },

        ["FrTalkWonTo"] = new() { [LangEn] = "against {0}", [LangEs] = "a {0}" },
        ["FrTalkLostTo"] = new() { [LangEn] = "against {0}", [LangEs] = "contra {0}" },
        ["FrTalkWeWon"] = new() { [LangEn] = "You won", [LangEs] = "Ganaron" },
        ["FrTalkWeLost"] = new() { [LangEn] = "You lost", [LangEs] = "Perdieron" },
        ["FrTalkTogether"] = new() { [LangEn] = "together", [LangEs] = "juntos" },
        ["FrTalkNoWinner"] = new() { [LangEn] = "You played with {0}, no result", [LangEs] = "Jugaste con {0}, sin resultado" },
        ["FrTalkRematchOf"] = new() { [LangEn] = "Rematch against {0}", [LangEs] = "Revancha contra {0}" },
        ["FrSeeProfile"] = new() { [LangEn] = "See their profile", [LangEs] = "Ver su perfil" },

        ["FrHideMatch"] = new() { [LangEn] = "Hide the match", [LangEs] = "Ocultar la partida" },
        ["FrUsually"] = new() { [LangEn] = "usually last {0}", [LangEs] = "suelen durar {0}" },
        ["FrLonger"] = new() { [LangEn] = "longer than usual, {0}", [LangEs] = "más de lo normal, {0}" },
        ["FrMatchClock"] = new() { [LangEn] = "{0} minutes so far; they usually last {1}", [LangEs] = "Lleva {0} minutos; suelen durar {1}" },
        ["FrLeftOne"] = new() { [LangEn] = "{0} already left the game: {1} against {2} left", [LangEs] = "{0} ya salió del juego: quedan {1} contra {2}" },
        ["FrLeftMany"] = new() { [LangEn] = "{0} already left the game: {1} against {2} left", [LangEs] = "{0} ya salieron del juego: quedan {1} contra {2}" },
        ["FrOddsWhen"] = new() { [LangEn] = "Chance of winning, before it started", [LangEs] = "Probabilidad de ganar, antes de empezar" },
        ["FrBetween"] = new() { [LangEn] = "Between them", [LangEs] = "Entre ellos" },
        ["FrNoOddsPlacing"] = new() { [LangEn] = "No forecast: {0} is still being placed.", [LangEs] = "Sin pronóstico: {0} todavía está en posicionamiento." },
        ["FrNoOddsPlacingMany"] = new() { [LangEn] = "No forecast: {0} are still being placed.", [LangEs] = "Sin pronóstico: {0} todavía están en posicionamiento." },
        ["FrNoOddsPlacingSome"] = new() { [LangEn] = "No forecast: somebody is still being placed.", [LangEs] = "Sin pronóstico: alguien todavía está en posicionamiento." },
        ["FrNoOddsPrivate"] = new() { [LangEn] = "No forecast: somebody keeps their ELO private.", [LangEs] = "Sin pronóstico: alguien tiene su ELO privado." },
        ["FrNoOddsCasual"] = new() { [LangEn] = "No forecast: it is casual and changes nobody's ELO.", [LangEs] = "Sin pronóstico: es casual y no cambia el ELO de nadie." },
    };
}
