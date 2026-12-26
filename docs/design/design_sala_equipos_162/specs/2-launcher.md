# 2. La sala del launcher

Proyecto `WarsOfLibertyLauncher/`, comparado con `78a6a27`. Archivos principales: `Controls/MultiplayerTab.RoomTeams.cs`, `Controls/MultiplayerTab.RoomView.cs`, `Controls/MultiplayerTab.xaml.cs`, `LobbyWindow.xaml(.cs)`, `CreateLobbyDialog.xaml(.cs)`, `Services/Multiplayer/LobbyWebSocket.cs`, `Localization/Strings.Room.cs`.

Todo lo que no se nombra aquí se queda como está: el pie de la sala, el chat, la cuenta de cinco segundos, la partida y el resultado.

**Con un servidor sin `room_edit`** la sala conserva los controles de hoy (el 1 | 2, el lápiz) y no enseña ninguno de los nuevos. El reparto lado a lado y las insignias sí salen.

## A. El panel de equipos

Solo en la sala competitiva 2v2 y 3v3 que no es de torneo (`RoomShowsTeams()`).

**La columna.** En esas salas el ancho pasa a ser `Clamp(514, ancho × 0,55, 760)` por el tamaño del texto, en `LobbyWindow.ApplyRoomGeometry`. El chat toma el resto, con 14 px en medio. En las demás salas no cambia.

**Cabecera del panel**, en este orden: «EQUIPOS», la cuenta, la entrada automática, la conexión y, solo para el anfitrión, «Cambiar equipos» y «Sortear equipos».

- La tira grande de la entrada automática (`RoomLanCard`) pasa a ser una pastilla verde aquí, **solo cuando está encendida**. En sus otros estados (apagada, sin instalar, no se puede, sin metrópoli) la tira se queda arriba como hoy, porque ahí hay algo que hacer.
- «Tu conexión · 5 ms» se acorta a «5 ms» cuando están los dos botones.

**Los dos equipos van lado a lado**, con 24 px en medio. Cabecera de cada uno: raya de 3 × 14 (azul `MpAction`, rojo `MpTeam2`), «Equipo 1», «media 1520 ELO» y, a la derecha, «Tu equipo» o «Unirme» **solo si queda un hueco**. La media se sigue escondiendo como hoy.

**Fila de un jugador**, 74 px:

| Línea | Izquierda | Derecha |
| --- | --- | --- |
| 1 | Nombre, «tú · anfitrión» | «⇄ Cambiar», «Quitar» |
| 2 | `1480` ELO · Industrial | Estado |
| 3 | Puesto 11 · 27 partidas | Barras y ms |

- La foto de 32 lleva la **insignia de equipos** montada en el borde, a 24 de ancho, como en la sala 1v1. `BuildTeamRow` hoy no la dibuja. Los datos ya llegan: `LadderRankTeam`, `GamesPlayedTeam`.
- En posicionamiento o con el ELO en privado, los textos de `TeamRowDetail` de hoy, y sin puesto.
- Hueco: «Hueco libre», «Libre en este equipo», «Copiar código». Sin cambios de texto.

**«Sin equipo»** va debajo, a todo el ancho y en dos columnas, una línea de 40 px por persona: foto con insignia, nombre, ELO y, para el anfitrión, el 1 | 2 de hoy y «Quitar».

**La probabilidad** sale de este panel (`BuildTeamOddsCard`) y pasa a la tarjeta de puntos de la cabecera, igual que en la 1v1. Si está escondida, los textos de hoy.

**«PARA QUE CUENTE»** se queda debajo, con sus textos.

**En la ventana mínima (900 × 600)**, mira `20` a `22`:

- La fila son dos líneas y 55 px: nombre y botones; ELO, estado y barras. Sin puesto, sin rango y sin «ELO». Los ms quedan en el texto emergente de las barras.
- «⇄ Cambiar» se queda solo con las flechas para el anfitrión, porque no cabe junto a «Quitar». El invitado sí ve la palabra.
- «Sortear equipos» dice «Sortear», la entrada automática es solo el rayo y el hueco libre es una línea de 40 px.

## B. Cambiarse de lugar

**«⇄ Cambiar» sale solo al lado de los jugadores del otro equipo, y solo si ese equipo está lleno.** Con un hueco libre se usa «Unirme».

- **Anfitrión:** un clic y se cambian (`swap_teams`).
- **Invitado:** un clic y se lo pide. La fila del otro se queda iluminada, los botones «Cambiar» se esconden y debajo de los equipos sale una barra azul con «Cancelar».
- **A quien se lo piden** le sale la misma barra con «Aceptar» y «No». Si la sala no está al frente, `WindowFlash.UntilForeground`.
- Al cambiarse, las dos filas se iluminan 1,8 s en su lugar nuevo (`rgba(47,127,224,.2)`). Sin movimiento si el sistema pide menos animaciones.
- Si el otro tiene un launcher sin `room_edit`, el botón sale apagado y lo explica.

La barra ocupa el sitio del aviso de los equipos (D), nunca los dos a la vez.

## C. «Cambiar equipos» y «Sortear equipos»

**«Cambiar equipos»** convierte el panel, sin abrir ninguna ventana:

- Título «CAMBIAR EQUIPOS», «Cancelar» y «Guardar».
- Cada jugador es un botón de 44 px, con foto, nombre, ELO y una flecha hacia el otro equipo. **Un clic lo pasa al otro lado.** Puede sobrar gente mientras tanto.
- Los que cambiaron de equipo quedan en azul. La cuenta «3 de 2» va en ámbar cuando sobra alguien. El lugar vacío dice «Falta un jugador».
- Quien no tiene equipo sale abajo con el 1 | 2.
- La barra de abajo dice qué falta o, si está completo, cómo quedarían.
- «Guardar» solo se puede pulsar si algo cambió y nadie sobra. Manda **un solo** `set_teams`.
- Nada se mueve para los demás hasta guardar. Si alguien entra o sale mientras tanto, el borrador se ajusta. Si empieza la cuenta atrás, se cierra sin guardar.
- `Esc` cancela. Todo se puede hacer con el teclado.

«Así quedarían» sale solo cuando los dos equipos están completos. **El launcher no la calcula**: la pide con `preview_teams` a cada clic que los complete. Mientras llega, o si el servidor no la manda porque está escondida, dice «Listo para guardar.».

**«Sortear equipos»** está siempre a la vista para el anfitrión y se enciende con la sala llena. Mientras falta gente dice cuántos. No hace falta que hayan elegido equipo. Se puede pulsar las veces que quiera.

**En el chat queda solo la última línea** de sortear o cambiar equipos: la nueva reemplaza a la anterior.

## D. Lo que dice la sala sobre el dll

Hoy sale siempre «Si no eligen los mismos equipos dentro del juego…». Ahora depende de `lanTeam` de cada jugador:

| Quién | En la sala | En la cuenta atrás |
| --- | --- | --- |
| Todos lo tienen | Aviso verde: «Al empezar, el juego pone a cada quien en su equipo» | «Tu juego te pone en el equipo 1» |
| Tú sí, otro no | Ámbar, con su nombre y su equipo | Lo mismo, con ese aviso debajo |
| Tú no | Ámbar: «Dentro del juego elige tú el equipo 1…» | «Elige el equipo 1 en el juego» |

Mientras no exista el dll de la parte 3, nadie lo tiene: con más de uno sale la versión en plural, y a ti la tuya.

**La cuenta atrás** (`TeamCountdownOverlay`) deja de tapar la columna. Pasa a ser una tarjeta arriba, con el aro y el texto, y **los equipos se quedan a la vista** debajo, sin botones. Sobra su botón «Cancelar»: ya está en el pie. «PARA QUE CUENTE» se esconde mientras dura.

## E. El resultado

En `MemberState`, «Ganó» y «Perdió» solo salen cuando `PlayerCount == 2`. Que salgan también en equipos: quien está en tu equipo, como tú; los demás, lo contrario. Usa los equipos congelados al empezar.

## F. «Ajustes de la sala»

**El botón** va junto al nombre, en lugar del lápiz (`RenameRoomButton`), con las mismas reglas para mostrarlo y además solo antes de la cuenta atrás. Sale también en la casual y en la 1v1. No sale en torneos ni en partida rápida.

**La ventana es `CreateLobbyDialog`** con los valores puestos, no una nueva. `RenameRoomDialog` se puede borrar si nadie más la usa. Lo que cambia al editar:

- Título «Ajustes de la sala»; botón «Guardar cambios», apagado si no hay cambios o hay un error.
- El mod se ve, pero no se elige: «Todos entraron con este mod, así que no se cambia.» Sin la huella.
- No sale la tarjeta de Radmin ni la suma de plazas. En su lugar, **«AL GUARDAR»**: una lista de lo que va a pasar, que cambia con cada clic.
- Un tipo o un número de plazas donde no cabe la gente que hay **sale apagado**, y debajo del tipo una línea ámbar lo dice.
- Si alguien tiene un launcher viejo, el tipo, las plazas y las reglas salen apagados con su nombre. El nombre y el acceso, no.
- La contraseña actual no se conoce: el campo sale vacío, con «Sin cambios» de texto de fondo, y solo se manda si se escribe algo.

**Los demás** reciben el cambio en su sitio, sin cerrar la ventana. Si cambió el tipo, las plazas o las reglas, les sale la barra azul con «Entendido», y `WindowFlash` si no la tienen al frente. Al anfitrión no.

En la cabecera, la pastilla «Solo amigos» cuando lo es: hoy solo hay una para la contraseña.

## Textos

En los dos idiomas. Los que ya existen no se repiten aquí.

| Español | Inglés |
| --- | --- |
| Sortear equipos · Sortear | Shuffle teams · Shuffle |
| Sortear · faltan {0} · Faltan {0} | Shuffle · {0} missing · {0} missing |
| Reparte a los jugadores en dos equipos parejos, al azar | Splits the players into two even teams, at random |
| Cambiar equipos | Edit teams |
| Mueve a los que quieras y guárdalo todo de una vez | Move whoever you want and save it all at once |
| Cambiar | Swap |
| Cambiar de lugar con {0} | Swap places with {0} |
| Pedirle a {0} que cambie de lugar contigo | Ask {0} to swap places with you |
| {0} tiene que actualizar su launcher para cambiarse contigo | {0} needs to update the launcher to swap with you |
| Unirme | Join |
| Le pediste el cambio a {0}. Esperando su respuesta… | You asked {0} to swap. Waiting for an answer… |
| {0} quiere cambiarse contigo: tú pasas al equipo {1}. | {0} wants to swap with you: you'd move to team {1}. |
| {0} aceptó. Ahora estás en el equipo {1}. | {0} accepted. You're on team {1} now. |
| {0} no quiso cambiarse. | {0} didn't want to swap. |
| {0} no contestó. | {0} didn't answer. |
| Espera un momento antes de volver a pedírselo a {0}. | Wait a moment before asking {0} again. |
| CAMBIAR EQUIPOS | EDIT TEAMS |
| Toca a un jugador para pasarlo al otro equipo. Puedes mover a varios. | Click a player to move them to the other team. You can move several. |
| Pon a cada uno en el equipo 1 o en el 2. | Put each player on team 1 or 2. |
| Al equipo {0} le sobra uno: pasa a alguien al equipo {1}. | Team {0} has one too many: move someone to team {1}. |
| Al equipo {0} le sobran {1}: pasa a otros al equipo {2}. | Team {0} has {1} too many: move some to team {2}. |
| Falta poner a {0} jugadores en un equipo. · Falta poner a un jugador en un equipo. | {0} players still need a team. · One player still needs a team. |
| Así quedarían: {0} % contra {1} %. | It would be {0} % against {1} %. |
| Listo para guardar. | Ready to save. |
| Falta un jugador · {0} de {1} | One player missing · {0} of {1} |
| Al empezar, el juego pone a cada quien en su equipo | When it starts, the game puts everyone on their team |
| {0} tiene que elegir el equipo {1} a mano en el juego. Si no, la partida no contará. | {0} has to pick team {1} by hand in the game, or the match won't count. |
| {0} tienen que elegir su equipo a mano en el juego. Si no, la partida no contará. | {0} have to pick their team by hand in the game, or the match won't count. |
| Dentro del juego elige tú el equipo {0}. Si no coincide, la partida no contará. | Pick team {0} yourself in the game. If it doesn't match, the match won't count. |
| Tu juego te pone en el equipo {0} | Your game puts you on team {0} |
| Elige el equipo {0} en el juego | Pick team {0} in the game |
| No tienes que elegir nada. | You don't have to pick anything. |
| También abre los {0} huecos de la partida. No tienes que elegir nada. | It also opens the match's {0} seats. You don't have to pick anything. |
| Si no coincide, la partida no contará. | If it doesn't match, the match won't count. |
| Ajustes de la sala · Guardar cambios | Room settings · Save changes |
| Todos entraron con este mod, así que no se cambia. | Everyone joined with this mod, so it can't change. |
| Hay {0} jugadores dentro: no caben en {1}. Para eso, saca a alguien primero. | There are {0} players inside: they don't fit in {1}. Remove someone first. |
| {0} tiene que actualizar su launcher para cambiar el tipo, las plazas o las reglas. | {0} needs to update the launcher before you can change the type, seats or rules. |
| AL GUARDAR | WHEN YOU SAVE |
| Todavía no cambiaste nada. | You haven't changed anything yet. |
| La sala pasa a {0}. | The room becomes {0}. |
| La sala pasa a {0} y cuenta para el ELO. | The room becomes {0} and counts for ELO. |
| La sala pasa a {0} y ya no cuenta para el ELO. | The room becomes {0} and no longer counts for ELO. |
| Las reglas pasan a ser: {0}. · Las reglas vuelven a Estándar. | The rules become: {0}. · The rules go back to Standard. |
| Los equipos se quedan como están. | The teams stay as they are. |
| Cada quien elige equipo. · Cada quien vuelve a elegir equipo. | Everyone picks a team. · Everyone picks a team again. |
| Todos tienen que marcarse listos otra vez. | Everyone has to mark ready again. |
| Los que ya están dentro se quedan. | Whoever is already inside stays. |
| Cambia el nombre de la sala. | The room's name changes. |
| {0} cambió la sala a {1}. | {0} changed the room to {1}. |
| Ahora cuenta para el ELO. · Ya no cuenta para el ELO. | It counts for ELO now. · It no longer counts for ELO. |
| Márcate listo otra vez. | Mark ready again. |
| Entendido · Sin cambios | Got it · No change |

En el chat, como avisos del sistema:

| Español | Inglés |
| --- | --- |
| {0} sorteó los equipos. Quedaron parejos: {1} % contra {2} %. | {0} shuffled the teams. They came out even: {1} % against {2} %. |
| {0} sorteó los equipos. Es lo más parejo: {1} % contra {2} %. | {0} shuffled the teams. This is as even as it gets: {1} % against {2} %. |
| {0} sorteó los equipos. Siguen igual, es lo más parejo: {1} % contra {2} %. | {0} shuffled the teams. No change, this is as even as it gets: {1} % against {2} %. |
| {0} sorteó los equipos. · {0} sorteó los equipos. Siguen igual. | {0} shuffled the teams. · {0} shuffled the teams. No change. |
| {0} cambió los equipos: {1} % contra {2} %. · {0} cambió los equipos. | {0} changed the teams: {1} % against {2} %. · {0} changed the teams. |
| {0} y {1} cambiaron de equipo. | {0} and {1} swapped teams. |
| El anfitrión cambió la sala a {0}. | The host changed the room to {0}. |
| El anfitrión cambió las reglas a: {0}. | The host changed the rules to: {0}. |
| El anfitrión cambió quién puede entrar: todos · solo amigos · con contraseña. | The host changed who can join: everyone · friends only · with a password. |
| Márquense listos otra vez. | Mark ready again, everyone. |

«Quedaron parejos» se usa cuando el favorito tiene 60 % o menos; por encima, «Es lo más parejo». Sin `odds`, la versión corta. Los nombres se juntan con `NameList.Join`.

## Lógica pura, con su test

- `TeamDraft`: mover, si sobra alguien, si se puede guardar, qué texto toca, y qué pasa cuando alguien entra o sale.
- `RoomSwapRule`: a quién se le enseña «Cambiar», según el equipo, los huecos, una petición en marcha y su versión.
- `RoomTeamNotice`: qué aviso toca según quién tiene el dll, en la sala y en la cuenta atrás.
- `RoomSettingsPlan`: qué se manda, la lista «Al guardar» y qué opciones están apagadas.

Amplía `RoomFooterStatesTests`, `RoomSocketWiringTests`, `CreateRoomDialogTests`, `RoomDemoDataTests` y los de equipos en `RatingV3ViewTests` y `EloPreviewTests`, que buscan el panel de hoy. La sala de muestra tiene que poder enseñar todo esto sin servidor.

## Lo que no se puede perder

- El launcher no cambia los equipos ni la sala por su cuenta: espera la respuesta del servidor, como hoy.
- La sala no se cierra ni parpadea al cambiar de tipo. Cambia lo que hay dentro.
- El borrador del chat, el foco y la posición de la lista sobreviven a cada cambio.
- Nadie termina en una sala que cuenta para el ELO con un «listo» que dio antes.
