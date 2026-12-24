using System.Collections.Generic;

namespace WarsOfLibertyLauncher.Localization;

/// <summary>
/// The quick match (phase 0, docs/DISENO-PARTIDA-RAPIDA.md): one button that joins a competitive
/// 1v1 room of the active mod waiting for a rival, or opens one and waits. Merged into the one table
/// by the static constructor in <c>Strings.Rating.cs</c>, where a duplicate key throws.
///
/// <para>The ROOM TITLE is not here, on purpose: it is a network value every player reads, built
/// by <c>RoomTitleProposal.QuickMatch</c> from an English constant (see "Why the title is not
/// localized" there).</para>
///
/// <para>Spanish is es-419 with tuteo, like the rest of the launcher.</para>
/// </summary>
public static partial class Strings
{
    private static readonly Dictionary<string, Dictionary<string, string>> QuickMatchTable = new()
    {
        ["QmRoomSearching"] = new() { [LangEn] = "SEARCHING FOR A RIVAL", [LangEs] = "BUSCANDO RIVAL" },
        // {0} the time the search started.
        ["QmRoomSince"] = new() { [LangEn] = "since {0}", [LangEs] = "desde las {0}" },
        // {0} the mod.
        ["QmRoomBody"] = new()
        {
            [LangEn] = "Your room is listed for whoever looks for a 1v1 in {0}. You can switch tabs or minimise: we’ll tell you when somebody joins.",
            [LangEs] = "Tu sala está anunciada para quien busque un 1v1 en {0}. Puedes cambiar de pestaña o minimizar: te avisamos cuando alguien entre.",
        },
        ["QmRoomNote"] = new()
        {
            [LangEn] = "Every 20 seconds it checks whether somebody opened a room before you. If so, you move to theirs and this one closes.",
            [LangEs] = "Cada 20 segundos se comprueba si alguien abrió una sala antes que tú. Si es así, pasas a la suya y esta se cierra.",
        },
        // {0} the elapsed time.
        ["QmRoomFooter"] = new() { [LangEn] = "Searching for a rival · {0}", [LangEs] = "Buscando rival · {0}" },
        // {0} minutes.
        ["QmRoomGiveUp"] = new()
        {
            [LangEn] = "If nobody joins in {0} minutes, the search stops and the room closes.",
            [LangEs] = "Si nadie entra en {0} minutos, la búsqueda se detiene y la sala se cierra.",
        },
        ["QmSeatWaiting"] = new() { [LangEn] = "Waiting for a rival…", [LangEs] = "Esperando rival…" },
        // {0} the mod.
        ["QmSeatWho"] = new() { [LangEn] = "Whoever looks for a 1v1 in {0} joins", [LangEs] = "Entra quien busque un 1v1 en {0}" },
        ["QmFindMatch"] = new() { [LangEn] = "Find a 1v1 match", [LangEs] = "Buscar partida 1v1" },
        // {0} is the time searched, "02:13".
        ["QmSearching"] = new() { [LangEn] = "Searching… {0} · Cancel", [LangEs] = "Buscando… {0} · Cancelar" },
        // The title-bar pill: {0} is the time searched.
        ["QmPill"] = new() { [LangEn] = "Searching 1v1 · {0}", [LangEs] = "Buscando 1v1 · {0}" },
        // {0} is the mod's name.
        ["QmPillTip"] = new()
        {
            [LangEn] = "Searching for a 1v1 rival in {0}. Click to see your room.",
            [LangEs] = "Buscando rival 1v1 en {0}. Haz clic para ver tu sala.",
        },
        ["QmPillCancelTip"] = new() { [LangEn] = "Stop searching", [LangEs] = "Dejar de buscar" },
        // Chat system lines in the room.
        ["QmWaitingInRoom"] = new()
        {
            [LangEn] = "Searching for a rival… Your room is listed; you'll be told when somebody joins.",
            [LangEs] = "Buscando rival… Tu sala está anunciada; te avisamos cuando alguien entre.",
        },
        ["QmMovedToOlderRoom"] = new()
        {
            [LangEn] = "Another player was already searching: you joined their room.",
            [LangEs] = "Otro jugador ya estaba buscando: entraste en su sala.",
        },
        ["QmJoinedRoom"] = new()
        {
            [LangEn] = "Quick match: you joined a room that was waiting for a rival.",
            [LangEs] = "Partida rápida: entraste en una sala que esperaba rival.",
        },
        ["QmFoundTitle"] = new() { [LangEn] = "Rival found!", [LangEs] = "¡Rival encontrado!" },
        // {0} is the rival's name.
        ["QmFoundBody"] = new() { [LangEn] = "{0} joined your match. Mark yourself ready.", [LangEs] = "{0} entró en tu partida. Márcate como listo." },
        ["QmFoundView"] = new() { [LangEn] = "See room", [LangEs] = "Ver sala" },
        ["QmTimedOut"] = new() { [LangEn] = "Nobody joined in 30 minutes and your room was closed.", [LangEs] = "Nadie entró en 30 minutos y tu sala se cerró." },
        ["QmStoppedByGame"] = new() { [LangEn] = "You started a game.", [LangEs] = "Abriste un juego." },
        // {0} is how many rooms are waiting with another version of the same mod.
        ["QmOtherVersion"] = new() { [LangEn] = "{0} rooms on another version", [LangEs] = "{0} salas con otra versión" },
        ["QmModNotRanked"] = new()
        {
            [LangEn] = "This mod has no ranked ladder, so there is no rated match. Your room was closed: choose Casual or Either to play it.",
            [LangEs] = "Este mod no tiene clasificación, así que no hay partida con puntos. Tu sala se cerró: elige Casual o Ambas para jugarlo.",
        },
        ["QmModMissing"] = new()
        {
            [LangEn] = "The mod chosen for the quick match isn't installed. Install it from the Library first.",
            [LangEs] = "El mod elegido para la partida rápida no está instalado. Instálalo primero desde la Biblioteca.",
        },
        ["QmModMissingNamed"] = new()
        {
            [LangEn] = "{0}, the mod chosen for the quick match, isn't installed. Install it from the Library first.",
            [LangEs] = "{0}, el mod elegido para la partida rápida, no está instalado. Instálalo primero desde la Biblioteca.",
        },
        // {0} is the server's or the network's message.
        ["QmFailed"] = new()
        {
            [LangEn] = "The quick match could not start: {0}",
            [LangEs] = "No se pudo iniciar la partida rápida: {0}",
        },
        // Shown while the search keeps going: Radmin is needed to PLAY the match, not to find it.
        ["QmRadminTitle"] = new() { [LangEn] = "Radmin VPN is off", [LangEs] = "Radmin VPN está apagado" },
        ["QmRadminNotice"] = new() { [LangEn] = "The search goes on, but you need it to play.", [LangEs] = "La búsqueda sigue, pero lo necesitas para jugar." },
        // The room's footer says it at more length, because the footer has the room.
        ["QmRoomRadminTitle"] = new() { [LangEn] = "Your Radmin VPN isn't ready", [LangEs] = "Tu Radmin VPN no está listo" },
        ["QmRoomRadminBody"] = new()
        {
            [LangEn] = "The search goes on ({0}), but you'll need it to play the match. Others can't see you on the network until it's on.",
            [LangEs] = "La búsqueda sigue ({0}), pero lo necesitarás para jugar la partida. Los demás no te ven en la red hasta que esté encendido.",
        },
        ["QmRadminOpen"] = new() { [LangEn] = "Open the assistant", [LangEs] = "Abrir el asistente" },
        // The result card's second button, beside "Close".
        ["QmFindAnother"] = new() { [LangEn] = "Find another", [LangEs] = "Buscar otra" },
        ["QmFindAnotherTip"] = new()
        {
            [LangEn] = "Leave this room and look for another 1v1 rival right away.",
            [LangEs] = "Sal de esta sala y busca otro rival 1v1 enseguida.",
        },
    };
}
