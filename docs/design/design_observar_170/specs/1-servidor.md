# Observar · servidor

Leído en `8737279`. La **A** es para observar en el juego. La **B** solo se hace si la prueba de lectura (`2-dll.md`, B) sale bien.

## Lo que hay hoy

- `lobby_members.role` es `'player'` o `'spectator'`, con un `CHECK` (`migrations/0001_initial.sql`).
- `lobbies.spectator_slots`, dentro de `max_players`; `MAX_SPECTATOR_SLOTS = 2`, `resolveSpectatorSlots`, `playingSeatsOf` (`src/lobbies/create.ts`).
- Entrar con `as_spectator` y sin lugar se rechaza, no se convierte en jugador (`src/lobbies/rest.ts`). **Eso se queda.**
- Dentro de la sala nadie puede cambiar de papel: el papel se fija al entrar.
- La sala empieza con los jugadores, y no espera el listo del observador.

## A. Observar en el juego

### A1. Los participantes son los jugadores

`roster_at_start` guarda a todos los de la sala. Tiene que guardar solo a los que no son `spectator`. De ahí salen la comprobación de `POST /matches`, las partidas que se deciden sin el anfitrión y las medallas.

Revisa cada lectura de `roster_at_start` y de `members` que signifique «quién jugó». Un observador no puede informar, ni confirmar, ni contar como abandono, ni ganar medallas por esa partida.

La grabación **sí** trae al observador como un jugador más. El servidor recibe lo que lee el launcher, así que dime si algo compara el número de jugadores de la grabación con el de la sala.

### A2. Dos formas

Una columna nueva en `lobby_members`:

```sql
ALTER TABLE lobby_members ADD COLUMN watch_from TEXT;  -- 'game' | 'launcher'; NULL para quien juega
```

- `role = 'spectator'` y `watch_from = 'game'`: ocupa un `spectator_slots`, como hoy. Los que ya existan sin valor son `'game'`.
- `role = 'spectator'` y `watch_from = 'launcher'`: **no ocupa asiento**. No cuenta en `max_players` ni en `spectator_slots`. Máximo **10**. No se le pide `mod_combined_hash`, porque su juego no se abre.

Ojo: hoy varios sitios cuentan `role = 'spectator'` como asiento ocupado (`LOBBY_LIST_SQL`, `LobbyRoom.ts`, `roomSettings.ts`). Ahí solo cuentan los de `'game'`.

### A3. Cambiar de papel dentro de la sala

Un mensaje nuevo, antes de empezar:

```json
{ "type": "set_role", "role": "spectator", "watch_from": "game" }
```

- A jugador, solo si queda un asiento. A `game`, solo si queda lugar y está permitido.
- Al dejar de jugar se le quitan el equipo y el listo.
- **Si es el anfitrión,** la sala pasa a otro jugador con las reglas de hoy. Si no hay otro jugador, se rechaza (`host_must_play`).
- `spectator_slots` se ajusta solo: 0, 1 o 2 según los que haya en `game`. Nunca por encima de 8 asientos en total.
- Con la partida empezada se rechaza, menos entrar a mirar desde el launcher.

### A4. El permiso

Dos interruptores por jugador y sala: `allow_game` y `allow_launcher`. La sala lo permite si **todos los jugadores** lo permiten.

- Se manda solo el resultado (`watch: { game: true, launcher: false }`). Nunca quién dijo que no.
- De entrada: `launcher` sale del ajuste de la cuenta (B1). `game` empieza en sí en una casual y **en no en una competitiva**: ahí tienen que encenderlo todos los jugadores.
- Si se apaga `game` con gente dentro, pasan a `launcher`, o salen del grupo si tampoco se puede.
- Quien entra a jugar trae los suyos, así que el permiso se vuelve a mirar en cada entrada.

### A5. Al empezar

- Los asientos del juego son los jugadores más los de `game` **que pasaron la revisión**. El launcher de cada observador manda `watch_ready: true | false`.
- A quien no la pasó se le cambia a `launcher` antes de congelar nada, y se dice en el chat.
- `game_countdown` lleva la lista de los que entran a observar y su puesto, para que el launcher los haga entrar los últimos.

### A6. El mapa

`lobbies.map` (texto, opcional): el archivo del mapa que eligió el anfitrión, para enseñarlo en la sala. El servidor no sabe de mapas: el launcher decide si admite observadores.

## B. Observar desde el launcher

**No empieces por aquí.** Necesita el resultado de `2-dll.md`, B, y con él el tamaño real de los datos.

El servidor tiene 1 núcleo y 1 GB. Los datos no pasan por él: van al almacenamiento donde ya están las grabaciones (`REPLAY_S3_*`), en trozos pequeños, y el servidor solo reparte permisos.

### B1. La cuenta

`users.watchable`: sin contestar, sí o no. Se pregunta una vez, la primera vez que juega.

### B2. Subir

- El launcher de cada jugador guarda lo suyo desde el principio y **solo sube si alguien mira**. Al aparecer el primero, sube también lo atrasado.
- `POST /lobbies/:id/watch/chunks` pide direcciones firmadas para los trozos de **su propio** jugador. Nadie puede subir los de otro.
- Un trozo cada 15 s. Con la medida del paso 4 se fija un tamaño máximo, y lo que se pase se rechaza.

### B3. Ver

- `GET /lobbies/:id/watch?since=N` devuelve las direcciones de los trozos de **hace más de 180 s**, según el reloj del servidor. Lo más nuevo no se menciona, ni siquiera que existe.
- Con la partida terminada y guardada, ya sin retraso.
- Dice cuántos miran, para la lista y para los jugadores.
- Máximo 10 por partida. Cada 15 s, y con la memoria de 3 s que ya usa `/live`.
- Si un jugador apaga el permiso, no se da ni un trozo más. Lo ya visto se puede repasar.
- Una sala de un torneo privado responde como hoy responde `/live`.

### B4. Borrar

Los trozos se borran a los 7 días. Una partida que nadie miró no deja nada.

### B5. Antes de desplegar

Con la medida real: cuánto ocupa una partida de 30 minutos, cuántas peticiones hace con 10 mirando, y cuánto es eso al mes frente al límite del plan de Oracle. **Dímelo con números antes de encenderlo.**

## Pruebas

- Un 1v1 competitivo con observador puntúa, también cuando el anfitrión no informa.
- 10 mirando desde el launcher no llenan la sala ni cambian el formato.
- `spectators.test.ts` sigue pasando. Si alguna tiene que cambiar, dime cuál y por qué.
- Un launcher de hoy en la misma sala no se rompe: los de `launcher` le llegan como observadores, y no puede contarlos como asientos. Si no se puede evitar, no se los mandes.
- El retraso: un trozo de hace 179 s no sale, y uno de 181 s sí.
- El permiso: nunca aparece quién dijo que no.
