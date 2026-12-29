# 1. El servidor

Repo `wol-launcher-lobby-node`, leído en `a251dfa`. Todo es aditivo: los launchers instalados siguen igual, y el nuevo funciona con un servidor que no tenga esto. No hay migración.

## A. `GET /lobbies/:id/live`: cuatro datos más

Archivo: `src/lobbies/live.ts`. Solo van con `phase: 'playing'`. Todos son opcionales: si algo falla o no se sabe, el campo no va.

| Campo | Qué es |
| --- | --- |
| `odds` | La probabilidad de cada lado, con la forma de `RoomOdds` (`roomTeams.ts`) |
| `head_to_head` | `{ a, b, a_wins, b_wins }`, solo en un 1v1 |
| `usual_seconds` | Cuánto suele durar una partida así |
| `left` | Los `user_id` que ya cerraron su juego |

**`odds`**
- Sale de `roomOdds`, la misma función de la sala. No escribas otra cuenta.
- `buildLive` hoy no lee la desviación: agrega `rd` de `player_ratings` para las dos tablas a la consulta de miembros. Es solo para calcular, **nunca sale en la respuesta**.
- `roomOdds` ya calla cuando alguien está en posicionamiento o tiene el ELO privado, y dice `hidden_reason`. Eso va tal cual: el launcher explica el motivo.
- Solo en salas competitivas. En una casual no va.
- Los observadores no cuentan.

**`head_to_head`**
- Partidas 1v1 puntuadas y decididas entre los dos, contadas como en `standing.ts`. Si nunca jugaron, no va.

**`usual_seconds`**
- La mediana de `duration_seconds` de los últimos 90 días, del mismo mod y con el mismo número de jugadores, solo con partidas decididas y de más de 5 minutos.
- Con menos de 20 partidas no va: sería inventar.
- Guárdala una hora en memoria por mod y tamaño. No la calcules en cada petición.

**`left`**
- El dato llega con el frame `game_exited`. **No lo leas de `lobby_game_exits`**: su clave es sala y jugador con `INSERT OR IGNORE`, así que en la segunda partida de la misma sala no se guarda, y quedaría la salida de la primera.
- Guárdalo en la memoria de `LobbyRoom`: un conjunto que se vacía al empezar una partida y cuando la sala vuelve a esperar. Si el servidor se reinicia a mitad, no va, y no pasa nada.
- `handleGameExited` llama a `clearLiveMemo()` para que se vea pronto.

**Privacidad**
- `mayWatch` no cambia: la sala de un torneo privado sigue respondiendo como si no existiera.
- La respuesta se guarda 3 segundos y es igual para todos. No metas nada que dependa de quién pregunta.

## B. `GET /matches`: filtrar por mapa

Archivo: `src/matches/browse.ts`.

- `map` con el nombre legible, por ejemplo `ESOC Florida`. Compara `REPLACE(m.map_name, '_', ' ')` con `COLLATE NOCASE`, porque el juego escribe guiones bajos y el launcher los quita (`LocalMatchView.PrettyMap`).
- Recórtalo a 64 caracteres, como `mod` y `civ`. Vacío es como si no viniera.
- Se suma a los demás filtros y también a `browseCountSql`.
- Agrega `'map'` a `BROWSE_FILTERS`. Así el launcher sabe si este servidor lo aplica: uno anterior lo ignoraría y mandaría la lista entera.

## Pruebas

- 1v1 competitivo: `odds` suma 100 y coincide con lo que dice la sala.
- Alguien en posicionamiento o con ELO privado: `hidden_reason`, sin porcentajes. Y `rd` no aparece en ninguna parte de la respuesta.
- Casual, sala esperando y partida terminada: ninguno de los cuatro campos.
- `usual_seconds` no sale con 19 partidas y sí con 20.
- `left`: sale uno, sale; empieza otra partida en la misma sala, vacío.
- Torneo privado: 404 igual que antes.
- `map`: con guion bajo o con espacio, en mayúsculas o minúsculas, da lo mismo. Con `civ` a la vez, y el total coincide.
- `npm run typecheck` y `npm test`.

Anótalo en `DEPLOY.md`.
