# 170 · Observar una partida

Dos formas de ver una partida de otros, elegidas en la sala con un solo botón, **«Observar»**.

| | En el juego | Desde el launcher |
| --- | --- | --- |
| Qué ves | La batalla, con el panel de observador | El mapa con puntos, unidades, recursos, edad y población |
| Cuándo entras | Solo desde el principio | Cuando quieras |
| Cuántos | 2 | 10 |
| Qué necesitas | El mod, los mismos mapas y una resolución compatible | Solo el launcher |
| Retraso | Ninguno | 3 minutos |
| Qué falta | Prepararlo desde la sala y probarlo por internet | Probar que los datos se leen en una partida real |

Escrito leyendo el launcher en `0586b48`, el servidor en `8737279` y `things-new` en `58d7750` (el DLL de ayuda, en la rama `claude/lan-helper`, `997f69e`).

## Lo que ya se sabe

**En el juego** (`things-new`, `docs/observer-mode.md` y `wol-fixes/observer/README.md`):
- Los 36 mapas con panel de observador están reparados, con la lista de sumas de `data\resources.xml`. Sin esa lista, **cualquier** partida se desincroniza en segundos.
- Probado con dos copias en un PC: el panel, la cámara y las cartas funcionan. Otra prueba, con dos que juegan y dos que observan, siguió sincronizada 10 minutos.
- **Sin probar:** por internet, en 2v2 y 3v3, y hasta el final de una partida.

**Desde el launcher:**
- El juego escribe la grabación **al terminar** la partida (`forensic-notes-multiplayer.md`), así que en vivo solo se puede leer la memoria.
- `docs/engine-symbols.md` ya tiene el tiempo, los jugadores, la edad, la población, los recursos, y cada unidad con su dueño y su posición. **La puntuación no la encontré.**
- **Sin probar:** leerlo desde el DLL de ayuda en una partida multijugador.

## Dos fallos que hay que arreglar antes

1. **Una competitiva 1v1 con observador no puntúa.** El launcher congela a todos los de la sala como participantes: `MatchContext.Capture(_roomMembers.Keys, …)` (`MultiplayerTab.xaml.cs`, ~16432). `RoomPlayers()` ya los separa, pero ahí no se usa.
2. **El servidor hace lo mismo:** `roster_at_start` guarda `Object.keys(this.members)` (`src/lobbies/LobbyRoom.ts`, ~1434), y cuando la partida se decide sin el informe del anfitrión, esa lista son los participantes (`src/matches/rest.ts`, ~1422).

## El orden

| Paso | Qué | Dónde | Para empezar |
| --- | --- | --- | --- |
| 0 | Una partida de verdad con observador, por internet | Personas, con `specs/0-prueba-a-mano.md` | — |
| 1 | Los dos fallos y las dos formas de observar | `specs/1-servidor.md`, A | La grabación del paso 0 |
| 2 | El equipo de los observadores | `specs/2-dll.md`, A (`things-new`) | — |
| 3 | La sala, la revisión y el mapa | `specs/3-launcher.md`, A | 1 y 2 |
| 4 | **La prueba de lectura** | `specs/2-dll.md`, B (`things-new`) | — |
| 5 | Guardar y repartir los datos con retraso | `specs/1-servidor.md`, B | Que el paso 4 salga bien |
| 6 | La ventana | `specs/3-launcher.md`, B | 5 |

Del 1 al 3 es observar **en el juego** y se puede publicar solo. El paso 4 es una prueba, no la función: si sale mal, 5 y 6 se quedan en ver partidas terminadas.

## Lo que decidí al diseñarlo

- **Nadie espera a un observador.** Si al empezar le falta algo, la partida empieza y la sigue desde el launcher.
- **Permiso por separado.** Los jugadores deciden cada forma. Basta con que uno diga que no, y no se dice quién fue.
- **Cada PC manda solo lo de su jugador.** El servidor los junta. El launcher nunca maneja datos del rival en el PC de quien juega.
- **El retraso lo pone el servidor,** no el launcher de quien mira.
- **No se adelanta el resultado** a quien va 3 minutos atrás.
- **El anfitrión siempre juega.** Si quiere observar, la sala pasa a otro.

## Los archivos

| Archivo | Qué es |
| --- | --- |
| `specs/0-prueba-a-mano.md` | Lo que hay que probar entre personas, y qué guardar |
| `specs/1-servidor.md` | Papeles, permisos, y los datos con retraso |
| `specs/2-dll.md` | El tercer equipo y la prueba de lectura |
| `specs/3-launcher.md` | La sala, la revisión, el mapa y la ventana |
| `PROMPT.md` | Los textos para pegar en Claude Code, uno por sesión |
| `Observar una partida.dc.html` | Prototipo. Los botones de arriba cambian de caso |
| `capturas/` | Cada caso |
