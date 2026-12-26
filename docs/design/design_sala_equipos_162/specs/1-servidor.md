# 1. El servidor

Repo `wol-launcher-lobby-node`, comparado con `e3e9534`. Archivos: `src/lobbies/LobbyRoom.ts`, `src/lobbies/roomTeams.ts`, `src/lobbies/create.ts`, `src/lobbies/lanAuto.ts`, `src/lobbies/discordAnnounce.ts`, `DEPLOY.md`.

**No hace falta ninguna migración**: todas las columnas ya existen.

## Quién entiende lo nuevo

- El launcher nuevo anuncia `room_edit` en `features` de su hello. El Set ya guarda hasta 16.
- `room_state` lleva `room_edit: true` a nivel de sala, para que un launcher nuevo sepa que el servidor lo admite. Con un servidor viejo, se queda con lo de hoy.
- Cada miembro lleva su propia marca `room_edit` en `room_state` y en `member_joined`. El launcher la usa para no ofrecer un cambio que el otro no podría contestar.

**Un launcher viejo no puede quedarse con los equipos mal dibujados.** Cada vez que cambien, manda primero un `member_team` por jugador que se movió, a todos y como hoy, y después `teams_set` solo a quien anunció `room_edit`. La línea del chat sale de `teams_set`.

## Los equipos

| Del launcher | Quién | Qué hace |
| --- | --- | --- |
| `shuffle_teams` | el anfitrión | Sortea |
| `set_teams { teams: { "<id>": 1 \| 2 \| null } }` | el anfitrión | Mueve a varios de una vez: o entran todos, o ninguno |
| `preview_teams { teams }` | el anfitrión | No cambia nada. Le contesta solo a él `teams_preview { teams, odds }`, con `roomOdds` sobre esos equipos y sin `odds` si está escondida |
| `swap_teams { user_id }` | cualquiera con equipo | El anfitrión se cambia al momento. Un invitado lo pide |
| `swap_answer { from, accept }` | a quien se lo pidieron | Acepta o no |
| `swap_cancel` | quien lo pidió | Lo retira |

`set_team` y `move_player` se quedan como están.

Todas se rechazan con los códigos que ya usa `validateTeamChange` (`forbidden`, `game_in_progress`, `team_not_supported`, `tournament_side_locked`, `team_full`), y en este orden. En una sala de partida rápida también se rechazan: `loadInfo` tiene que leer además `matchmaking_match_id`.

Lo que se manda:

```json
{ "type": "teams_set", "teams": { "a": 1, "b": 2 }, "by": "a", "how": "shuffle", "same": false, "odds": { "1": 53, "2": 47 } }
```

- `how`: `shuffle`, `edit` o `swap`. En `swap` va también `with`, la otra persona.
- `same`: solo en `shuffle`, cuando los equipos se quedaron iguales.
- `odds`: lo que devuelva `roomOdds`. **Si esconde la probabilidad** (alguien en posicionamiento o con el ELO en privado), no va. No la calcules aparte.

Después de cualquier cambio, `broadcastOdds()` y `refreshStakes()`, como en `handleSetTeam`. Un cambio de equipo **no quita el «listo»** a nadie.

### El sorteo

Función pura en `roomTeams.ts`. Lo hace el servidor porque es quien conoce los ELO escondidos.

1. Hace falta la sala llena; si no, `teams_not_full`. No hace falta que hayan elegido equipo: el sorteo le da uno a todos.
2. De cada jugador se usa su ELO **de equipos**, con su `rd`. A quien sigue en posicionamiento en equipos (`inPlacementTeam`) se le cuenta el **de 1v1**. Si tampoco se conoce, `DEFAULT_RATING` y `DEFAULT_RD`.
3. Saca todos los repartos: 3 en un 2v2 y 10 en un 3v3. De cada uno, el porcentaje del favorito con `winProbability`.
4. Sirven los que estén **a 5 puntos o menos del más parejo**. Quita el que ya está puesto y elige uno al azar con `crypto.randomInt`.
5. Si no queda ninguno, los equipos no cambian y `same` va en `true`. En 2v2 pasa a menudo: en una simulación con 20 000 grupos, solo el 43 % tenía otro reparto parejo. En 3v3, el 93 %.
6. El anfitrión se queda en el equipo que ya tenía. Si no tenía, va al 1.

Nunca sale uno peor, aunque se repita. Es a propósito: así el anfitrión no puede sortear hasta que le convenga.

Comprueba con ELO 1480, 1700, 1560 y 1300, todos con `rd` 72: el único parejo es 1480 + 1560 contra 1700 + 1300, con 53 contra 47. Los otros dos dan 71 y 79 para el favorito.

### Pedir el cambio

- Solo entre jugadores de equipos distintos. Al otro le llega `swap_requested { from }` y a quien pidió, `swap_state { to, state }`, con `waiting`, `accepted`, `declined`, `expired` o `cancelled`. **A nadie más.**
- Caduca a los **30 segundos**.
- Se cancela si uno de los dos sale o cambia de equipo, si alguien más mueve los equipos, si la sala cambia o si empieza la cuenta atrás.
- Una petición pendiente por persona, tanto para quien pide como para quien recibe: `swap_busy`.
- Después de un «No», la misma persona no puede volver a pedírselo a la misma durante 30 segundos: `swap_wait`.
- Si el otro tiene un launcher sin `room_edit`: `swap_needs_update`.
- El anfitrión no tiene que aprobar los cambios de otros.

## Cambiar la sala

`room_settings`, solo del anfitrión y solo antes de empezar. Cada campo es opcional; el que falta no se toca.

```json
{ "type": "room_settings", "title": "…", "competitive": true, "max_players": 6, "spectator_slots": 0,
  "game_rules": 0, "friends_only": false, "password": "…" }
```

`password: ""` quita la contraseña. El mod no se puede cambiar: todos entraron con su huella.

**Una sola regla para la forma de la sala.** Saca de `createLobby` lo que decide `maxPlayers`, `spectatorSlots`, `playingSeats`, `competitive` y `gameRules`, a una función pura que usen los dos. `create.ts` explica por qué no puede haber dos caminos.

Se rechaza:

| Código | Cuándo |
| --- | --- |
| `forbidden`, `game_in_progress` | Como en el resto |
| `room_fixed` | Sala de torneo o de partida rápida |
| `bad_title` | Menos de 3 letras. El nombre sigue la regla de `handleRename` |
| `room_too_small`, con `have` y `need` | Hay más gente dentro de la que cabría. No se saca a nadie |
| `members_need_update`, con `user_ids` | Cambia el tipo, las plazas o las reglas, y alguien no anunció `room_edit`. **El nombre y quién entra se pueden cambiar siempre** |
| `settings_too_fast` | Menos de 2 segundos desde el anterior |

Al aceptarlo, en una sola transacción:

1. Actualiza `lobbies`.
2. Si cambió el tipo, las plazas o las reglas, **quita el «listo» a todos**, en memoria y en `lobby_members.is_ready`. Es para que nadie juegue por ELO sin haberlo aceptado.
3. Si cambió el tamaño de los equipos, los equipos **se quedan cuando los dos caben** en el nuevo. Si no, o si la sala deja de tener equipos, van a `null`.
4. Vuelve a leer `info`, cancela las peticiones de cambio y llama a `broadcastOdds()`, `refreshStakes()` y `noteLobbiesChanged()`.

Y manda `room_settings_changed` con los valores **efectivos**: `title`, `max_players`, `spectator_slots`, `competitive`, `game_rules`, `friends_only`, `is_private`, más `changed` (la lista de campos), `ready_cleared`, `teams` y `by`. Si cambió el nombre, manda también el `room_renamed` de hoy, que es el que conocen los launchers viejos. La contraseña no sale nunca en un frame.

`competitive` puede volver en `false` aunque se pidiera `true`, por la lista de mods clasificatorios. El launcher ya sabe explicarlo.

### Discord

`notifyRoomChanged` y `renderKey` no conocen el tipo ni las plazas: agrégalos, o el mensaje se queda con lo viejo.

- Si la sala pasa a tener contraseña o a ser solo de amigos, el mensaje deja de invitar: edítalo a cerrado y deja de seguirlo, también después de un reinicio. **No uses `finalizeRoom`**, que además borra las invitaciones del anfitrión.
- Si pasa de privada a abierta, no se anuncia de nuevo.

## El dll

`set_lan_auto` lleva además `team: true` cuando el juego de ese jugador se pone solo en su equipo. Sale como `lan_team` en `member_lan_auto` y como `lanTeam` en `room_state`. Como `lan_auto`: se reenvía, no se interpreta, y si falta no se manda.

## Pruebas

1. El sorteo: el ejemplo de arriba; que nunca salga uno a más de 5 puntos del más parejo; `same` cuando solo hay uno; un 3v3 que varíe; alguien en posicionamiento cuenta con su 1v1; el anfitrión no cambia de lado.
2. `teams_set` va sin `odds` si alguien está en posicionamiento o en privado.
3. `set_teams` con un equipo de más no cambia nada. `preview_teams` no cambia nada nunca.
4. Pedir el cambio: aceptar, no, retirar, caducar, y cancelarse porque alguien salió, porque se sorteó y porque empezó la cuenta atrás.
5. Un launcher sin `room_edit` recibe `member_team` por cada cambio, y nunca `teams_set`.
6. Los ajustes: de 2v2 a casual, de casual con 5 a 3v3, 1v1 con 4 dentro (`room_too_small`), alguien sin actualizar (`members_need_update`) y solo el nombre con ese mismo alguien, que sí se puede.
7. De 2v2 a 3v3 los equipos se quedan; de 3v3 con tres en un lado a 2v2 se vacían.
8. En torneo, en partida rápida y con la cuenta atrás en marcha, todo se rechaza.

## Al terminar

Actualiza `DEPLOY.md` donde habla de los frames nuevos del WebSocket.
