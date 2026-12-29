using System.Collections.Generic;

namespace WarsOfLibertyLauncher.Localization;

/// <summary>
/// What the floating notices say (design 142d, docs/design/design_avisos_launcher) and nothing else says: one
/// line that names who did what, and a second line only for what the first does not. Short on purpose,
/// <c>ToastTextsTests</c> measures them on the card. Merged into the one table by the static constructor in
/// <c>Strings.Rating.cs</c>, where a duplicate key throws. Spanish is es-419 with tuteo.
/// </summary>
public static partial class Strings
{
    private static readonly Dictionary<string, Dictionary<string, string>> ToastTable = new()
    {
        // ---- A person ----
        ["ToastDoReply"] = new() { [LangEn] = "Reply", [LangEs] = "Responder" },
        ["ToastReplyTo"] = new() { [LangEn] = "Reply to {0}", [LangEs] = "Responder a {0}" },
        ["ToastMessageTo"] = new() { [LangEn] = "Message to {0}", [LangEs] = "Mensaje para {0}" },
        ["ToastWriteTo"] = new() { [LangEn] = "Write to {0}…", [LangEs] = "Escribe a {0}…" },
        ["ToastSent"] = new() { [LangEn] = "Sent", [LangEs] = "Enviado" },
        ["FrCardAcceptedBody"] = new() { [LangEn] = "They accepted your request.", [LangEs] = "Aceptó tu solicitud." },
        ["FrCardDeclined"] = new() { [LangEn] = "Request declined", [LangEs] = "Solicitud rechazada" },
        ["FrCardOnlineBody"] = new() { [LangEn] = "They're one of your friends.", [LangEs] = "Es de tus amigos." },
        ["FrCardWrite"] = new() { [LangEn] = "Write", [LangEs] = "Escribir" },
        ["FrInvisibleCardTitle"] = new() { [LangEn] = "You appear offline", [LangEs] = "Apareces desconectado" },
        ["FrInvisibleCardBody"] = new() { [LangEn] = "You're still seen when you join a room, look for a match or chat.", [LangEs] = "Te ven igual si entras a una sala, buscas partida o escribes en el chat." },
        ["DmActionFailedTitle"] = new() { [LangEn] = "That didn't work", [LangEs] = "No se pudo hacer" },
        ["ToastTryAgain"] = new() { [LangEn] = "Try again.", [LangEs] = "Prueba de nuevo." },

        // ---- Invitations ----
        ["MpInviteMutedBody"] = new() { [LangEn] = "You won't get more invites from them this session.", [LangEs] = "No recibirás más invitaciones suyas en esta sesión." },
        ["MpInviteSentBody"] = new() { [LangEn] = "They get a notice with your room.", [LangEs] = "Le sale un aviso con tu sala." },
        ["MpInviteFailedTitle"] = new() { [LangEn] = "Couldn't invite {0}", [LangEs] = "No se pudo invitar a {0}" },
        ["MpInviteTargetInGameBody"] = new() { [LangEn] = "They won't see invites until it ends. Invite them then.", [LangEs] = "No verá invitaciones hasta que termine. Invítalo después." },

        // ---- A tournament match ----
        ["ToastTurnAgainst"] = new() { [LangEn] = "Your turn to play {0}", [LangEs] = "Te toca jugar contra {0}" },
        ["ToastRivalOpenedRoom"] = new() { [LangEn] = "{0} opened the room", [LangEs] = "{0} abrió la sala" },
        ["ToastTeamOpenedRoom"] = new() { [LangEn] = "Your team opened the room", [LangEs] = "Tu equipo abrió la sala" },
        ["ToastSeeTournament"] = new() { [LangEn] = "See tournament", [LangEs] = "Ver torneo" },
        ["ToastWhenSavedTitle"] = new() { [LangEn] = "Saved", [LangEs] = "Guardado" },
        ["ToastWhenSavedBody"] = new() { [LangEn] = "Players see it the next time they open the tournament.", [LangEs] = "Los jugadores lo ven la próxima vez que abran el torneo." },
        ["ToastOpenMyRoom"] = new() { [LangEn] = "Open my room", [LangEs] = "Abrir mi sala" },

        // ---- A room the player asked about ----
        ["ToastWonOne"] = new() { [LangEn] = "{0} won", [LangEs] = "Ganó {0}" },
        ["ToastWonTwo"] = new() { [LangEn] = "{0} and {1} won", [LangEs] = "Ganaron {0} y {1}" },
        ["ToastWonTeam"] = new() { [LangEn] = "{0}'s team won", [LangEs] = "Ganó el equipo de {0}" },
        ["ToastWonIn"] = new() { [LangEn] = " in {0} min.", [LangEs] = " en {0} min." },

        // ---- The search for a rival ----
        ["QmStoppedTitle"] = new() { [LangEn] = "Search stopped", [LangEs] = "Búsqueda detenida" },
        ["QmNobodyFound"] = new() { [LangEn] = "Nobody turned up in 30 minutes.", [LangEs] = "Nadie apareció en 30 minutos." },
        ["QmOtherVersionOne"] = new() { [LangEn] = "1 room on another version", [LangEs] = "1 sala con otra versión" },
        ["QmOtherVersionBody"] = new() { [LangEn] = "Update or repair {0} to play in them.", [LangEs] = "Actualiza o repara {0} para jugar en ellas." },
        ["QmOtherVersionOneBody"] = new() { [LangEn] = "Update or repair {0} to play in it.", [LangEs] = "Actualiza o repara {0} para jugar en ella." },
        ["QmRadminMissing"] = new() { [LangEn] = "Radmin VPN is missing", [LangEs] = "Falta Radmin VPN" },
        ["ToastOpen"] = new() { [LangEn] = "Open", [LangEs] = "Abrir" },
        ["MmCantSearch"] = new() { [LangEn] = "You can't look for a rival", [LangEs] = "No puedes buscar rival" },
        ["MmErrModNotRanked"] = new() { [LangEn] = "This mod has no ranked ladder: pick Casual or Either.", [LangEs] = "Este mod no tiene clasificación: elige Casual o Ambas." },
        ["MmErrOther"] = new() { [LangEn] = "Try again in a moment.", [LangEs] = "Prueba de nuevo en un momento." },
        ["MmChallengeFailed"] = new() { [LangEn] = "Couldn't challenge {0}", [LangEs] = "No se pudo retar a {0}" },
        ["MmChallengeOtherVersion"] = new() { [LangEn] = "You have another version of their mod.", [LangEs] = "Tienes otra versión de su mod." },
        ["MmRivalNeverEnteredBody"] = new() { [LangEn] = "We're looking for another rival.", [LangEs] = "Buscamos otro rival." },
        ["RoomRematchFailedBody"] = new() { [LangEn] = "The room couldn't be created.", [LangEs] = "No se pudo crear la sala." },

        // ---- A match and its recording ----
        ["MpDetachedTitleGuest"] = new() { [LangEn] = "Waiting for the result", [LangEs] = "Esperando el resultado" },
        ["MpDetachedBody"] = new() { [LangEn] = "The room closes by itself in a few seconds. You'll see it here.", [LangEs] = "La sala se cierra sola en unos segundos. Lo verás aquí." },
        ["MpResultCardAgainst"] = new() { [LangEn] = "Result of the match against {0}", [LangEs] = "Resultado de la partida contra {0}" },
        ["MpResultCardPending"] = new() { [LangEn] = "Result pending", [LangEs] = "Resultado pendiente" },
        ["MpResultCardPendingBody"] = new() { [LangEn] = "It'll be in History when it arrives.", [LangEs] = "Aparecerá en Historial cuando llegue." },
        ["MpMatchSavedWin"] = new() { [LangEn] = "It's in your history, as a win.", [LangEs] = "Está en tu historial, como victoria." },
        ["MpMatchSavedLoss"] = new() { [LangEn] = "It's in your history, as a loss.", [LangEs] = "Está en tu historial, como derrota." },
        ["MpMatchSavedNoResult"] = new() { [LangEn] = "It's in your history, without a result.", [LangEs] = "Está en tu historial, sin resultado." },
        ["MpMatchHostMovedCard"] = new() { [LangEn] = "The host role passed to them.", [LangEs] = "El rol de anfitrión pasó a esa persona." },
        ["MpMatchNotSavedCard"] = new() { [LangEn] = "The server refused it ({0}).", [LangEs] = "El servidor la rechazó ({0})." },
        ["ToastNoServer"] = new() { [LangEn] = "No connection to the server.", [LangEs] = "Sin conexión con el servidor." },
        ["MpNoRecordingUnknownCard"] = new() { [LangEn] = "Its recording wasn't found.", [LangEs] = "No se encontró su grabación." },
        ["MpNoRecordingCheckboxCard"] = new() { [LangEn] = "It wasn't recorded. Tick \"Record Game\" in AoE3 before the next one.", [LangEs] = "No se grabó. Marca «Record Game» en AoE3 antes de la próxima." },
        ["MpNoRecordingProfileOffCard"] = new() { [LangEn] = "AoE3 turned recording off. Turn it on again in its options.", [LangEs] = "AoE3 apagó la grabación. Actívala de nuevo en sus opciones." },

        // ---- A link to a tournament that cannot be opened (design 168) ----
        ["ToastTournamentGone"] = new() { [LangEn] = "That tournament is gone", [LangEs] = "Ese torneo ya no está" },
        ["ToastTournamentGoneBody"] = new() { [LangEn] = "It was deleted or it's private.", [LangEs] = "Se borró o es privado." },
        ["ToastTournamentNotRead"] = new() { [LangEn] = "The tournament didn't open", [LangEs] = "No se pudo abrir el torneo" },
        ["ToastTournamentNotReadBody"] = new() { [LangEn] = "Try again in a moment.", [LangEs] = "Prueba otra vez en un momento." },

        // ---- The launcher and the mods ----
        ["ToastUpdate"] = new() { [LangEn] = "Update", [LangEs] = "Actualizar" },
        ["MpSessionExpiredCard"] = new() { [LangEn] = "Sign in with Discord again to play online.", [LangEs] = "Vuelve a entrar con Discord para jugar en línea." },
        ["InterruptedUpdateTitle"] = new() { [LangEn] = "Update not finished", [LangEs] = "Actualización sin terminar" },
        ["ToastVerifyProblemsOne"] = new() { [LangEn] = "1 file with problems", [LangEs] = "1 archivo con problemas" },
        ["ToastVerifyMod"] = new() { [LangEn] = "They're {0}'s. Repair puts them back.", [LangEs] = "Son de {0}. Reparar los repone." },
        ["ToastVerifyEngineIsolated"] = new() { [LangEn] = "They're in the copy of Age of Empires III that {0} uses.", [LangEs] = "Están en la copia de Age of Empires III que usa {0}." },
        ["ToastVerifyEngineInPlace"] = new() { [LangEn] = "They're in your Age of Empires III. Verify it in Steam.", [LangEs] = "Están en tu Age of Empires III. Verifícalo en Steam." },
        ["ToastVerifyLeftover"] = new() { [LangEn] = "Left over from your Age of Empires III. Repair removes them.", [LangEs] = "Sobran de tu Age of Empires III. Reparar los quita." },
        ["ToastVerifyBlocked"] = new() { [LangEn] = "The antivirus blocks them. Exclude the folders and try again.", [LangEs] = "El antivirus los bloquea. Excluye las carpetas y prueba de nuevo." },
        ["ToastVerifyInUse"] = new() { [LangEn] = "Another program has them open. Close it and try again.", [LangEs] = "Otro programa los tiene abiertos. Ciérralo y prueba de nuevo." },
        ["ToastGameNotOpenedTitle"] = new() { [LangEn] = "The game didn't open", [LangEs] = "El juego no se abrió" },
        ["ToastGameNotOpenedBody"] = new() { [LangEn] = "You turned down the Windows prompt.", [LangEs] = "Rechazaste el permiso de Windows." },
        ["ToastCompatRemovedTitle"] = new() { [LangEn] = "Compatibility removed", [LangEs] = "Compatibilidad quitada" },
        ["ToastCompatRemovedBody"] = new() { [LangEn] = "The game shouldn't ask for administrator any more.", [LangEs] = "El juego ya no debería pedir administrador." },
        ["ToastCompatFailedTitle"] = new() { [LangEn] = "Compatibility wasn't removed", [LangEs] = "No se quitó la compatibilidad" },
        ["ToastCompatFailedBody"] = new() { [LangEn] = "Do it in the file's Properties › Compatibility.", [LangEs] = "Hazlo en Propiedades › Compatibilidad del archivo." },
        ["ToastGameClosedTitle"] = new() { [LangEn] = "The game closed by itself", [LangEs] = "El juego se cerró solo" },
        ["ToastVerify"] = new() { [LangEn] = "Verify", [LangEs] = "Verificar" },
    };
}
