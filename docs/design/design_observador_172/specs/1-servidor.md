# 1 · Servidor: cambiar de papel y pedir permiso

Repo `wol-launcher-lobby-node`, leído en `02800fe`. Casi todo va en `src/lobbies/LobbyRoom.ts`. No hace falta migración: `lobby_members.role` y `lobbies.spectator_slots` ya existen.

Los números de línea son aproximados.

## S1 · Cambiar de papel

Mensaje nuevo de un miembro sobre sí mismo:

```
{ type: 'set_role', role: 'spectator' | 'player', team?: 1 | 2 }
```

`team` solo cuenta al pasar a jugador en una sala de 4 o 6.

Se rechaza con `sendError`, en este orden:

| Código | Cuándo |
| --- | --- |
| `bad_role` | El papel no es uno de los dos |
| `room_fixed` | La sala es de torneo o de partida rápida (`info.tournamentMatchId`, `info.quickMatch`) |
| `game_in_progress` | Empezó la cuenta atrás o la partida. Mira `startedAtMs` **y** el estado de la fila, como hace `handleRoomSettings` (~1828): un reinicio olvida el reloj, no la partida |
| `host_plays` | Es el anfitrión y pide observar |
| `no_watch_seat` / `no_play_seat` | No queda plaza de ese tipo |
| `team_full` | El equipo que pide está lleno. Ya existe como error de equipos |

Pedir el papel que ya tiene no es un error: se le contesta con su `member_role` y nada más.

**Las plazas se cuentan en la misma escritura que cambia el papel**, no antes. Dos personas que pulsan a la vez la última plaza no pueden entrar las dos. `db.run()` devuelve `changes`: si es 0, no había plaza.

Al cambiar:
- En `lobby_members`: `role`, `is_ready = 0`, y `team` en null o en el equipo pedido.
- En memoria, lo mismo en `this.members[id]`.
- `current_players` no cambia: la persona sigue dentro.
- `cancelSwaps(id)`, `broadcastOdds()`, `refreshStakes(ctx)` y `noteLobbiesChanged()`.
- El «Listo» de los demás se queda como está.

### Qué se manda

A los launchers que digan `room_roles` en su `hello`:

```
{ type: 'member_role', user_id, role, team }
```

A los demás, el `member_joined` de siempre con el papel nuevo, y detrás `member_ready` en `false`. Un launcher ya instalado, al recibir `member_joined` de alguien que ya está, actualiza `Role` y `Team` (`HandleMemberJoined`, ~2976). Dirá «X entró» en el chat, y es aceptable.

- Saca el cuerpo de `member_joined` a una función, para no tener dos.
- Pasa por `publicRatingsFor`, igual que hoy: no puede salir un ELO en colocación.
- `broadcastTo` ya filtra por función. Hace falta su contrario.

`room_state` gana `room_roles: true`. El launcher no dibuja nada de esto si no lo ve.

## S2 · Pedir permiso

Para cuando no queda plaza de observador. El patrón es el de `swapRequests.ts`, en un archivo suyo, `watchRequests.ts`, también puro y sin reloj.

```
→ { type: 'ask_watch' }
→ { type: 'watch_cancel' }
→ { type: 'watch_answer', user_id, accept }        solo el anfitrión
← { type: 'watch_requested', from }                al anfitrión
← { type: 'watch_state', from, state }             a los dos
```

`state`: `waiting`, `accepted`, `declined`, `expired`, `cancelled`.

- Dura 30 s, y tras un «no» hay que esperar 30 s, como los cambios de equipo.
- **Una petición por persona, pero el anfitrión puede tener varias.** Por eso no sirve `SwapBoard` tal cual: ahí un solo cambio ocupa a los dos.
- `watch_requested` y `watch_state` van solo a quien tenga `room_roles`.

Además de los rechazos de S1:

| Código | Cuándo |
| --- | --- |
| `watch_seat_free` | Hay plaza: que mande `set_role` |
| `watch_full` | Ya hay `MAX_SPECTATOR_SLOTS` (2) |
| `room_full_size` | `max_players + 1` pasa de `lobbyMaxPlayers` (8) |
| `members_need_update` | Alguien en la sala no tiene `room_edit`. Es el rechazo de `planRoomSettings`, con sus `user_ids` |
| `watch_needs_update` | El launcher del anfitrión no tiene `room_roles` |
| `watch_wait` | Le acaban de decir que no. Con `retry_after` |

**Si acepta**, en una sola transacción: `max_players + 1`, `spectator_slots + 1` y el papel. Las plazas para jugar no cambian (`playingSeatsOf`), así que la sala sigue siendo del mismo tipo. Vuelve a comprobar todo justo antes: pudo empezar, o salirse la persona.

Después, `room_settings_changed` con `changed: ['max_players', 'spectator_slots']` y **`ready_cleared: false`**, y luego el `member_role`. No cuenta para `SETTINGS_MIN_GAP_MS`.

Las peticiones terminan en `cancelled` cuando la persona sale, empieza la partida, cambia el anfitrión o él cambia las plazas en «Ajustes».

## Pruebas

Junto a `spectatorRoom.test.ts`, que ya monta una sala con SQLite en memoria:

1. Jugador a observador y vuelta. En la base y en los mensajes.
2. Dos piden la última plaza a la vez: entra uno.
3. Cada rechazo de las dos tablas.
4. Sala por equipos: al observar queda sin equipo, y al volver entra en el que pidió.
5. Aceptar con dos peticiones: la segunda sigue en pie si aún cabe otra plaza.
6. Después de cambiar de papel y empezar, `roster_at_start` lleva solo a los que juegan.
7. Un launcher sin `room_roles` recibe `member_joined` con el papel y `member_ready` en `false`.
8. Un reinicio del servidor conserva el papel.
