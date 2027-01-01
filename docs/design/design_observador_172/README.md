# 172 · Correcciones del modo observador

Sale de una prueba real con la 1.2.0k, el 1 de enero. Cinco cosas, en los cuatro tipos de sala. Todas aprobadas sobre el prototipo.

Escrito leyendo el launcher en `e0815f2` y el servidor en `02800fe`. `things-new` no se toca.

| | Qué pasa hoy | Por qué | Cómo queda |
| --- | --- | --- | --- |
| 1 | Dentro de la sala no puedes pasar a observar | El papel se escribe en `/join` y no hay mensaje para cambiarlo | Un clic en la plaza libre. Sin plaza, se le pide permiso al anfitrión |
| 2 | No sale la entrada automática ni su pregunta | `MaybeOfferLanHelper` corre una vez, al abrirse la ventana. Si la entrada no ha terminado, `CurrentLobbyId` es null y no se vuelve a llamar. Si ya estuviste en esa sala, `_lanHelperCheckedLobby` la da por revisada | Se revisa al terminar de entrar, al volver a entrar y al cambiar de copia |
| 3 | El chat dice 5 segundos y el contador empieza en 17 | `StartCountdown` le suma `ObserverOpensLaterMs` (12 s) a quien observa. **Es a propósito y se queda**: su juego tiene que entrar de último | Dos cuentas: la de todos, de 5, y la suya, de 12, con el motivo |
| 4 | Salas te dice «Márcate como listo» aunque observes | `QuickCardView` y la fila no saben el papel. El pie en partida tampoco: habla de enviar un resultado | La franja, la fila, los jugadores de la lista y el pie dicen que observas |
| 5 | No se ve con qué copia juegas | `RoomCopyRow` se sigue llenando, pero está dentro del `Grid` oculto de `LobbyWindow.xaml` (~661) | Junto a la versión, para todos, y se puede cambiar ahí |

El 2 **no es solo de quien observa**: le puede pasar a cualquiera que entre a una sala de otro. No sé cuál de los dos casos ocurrió en la prueba. El registro lo dice: si falta la línea `LanHelper: room mod …` después de entrar, es uno de estos.

## Las cuatro salas

| | Casual 1v1 | Casual por equipos | Competitiva 1v1 | Competitiva por equipos |
| --- | --- | --- | --- | --- |
| Lámina | 172a | 172d | 172e | 172f |
| Entrada automática | Franja con interruptor | Igual | Franja sin interruptor | La pastilla de «Equipos». La franja, solo si falta prepararla |
| Al pasar a observar | Queda un lugar | Igual | Igual | Queda un lugar en su equipo |
| Para volver a jugar | El lugar libre | Igual | Igual | El lugar libre de cualquiera de los dos equipos |
| Equipo que se elige en el juego | 1, 2 y el observador 3 | 1 o 2, y el observador 3 | 1, 2 y el observador 3 | El suyo, y el observador 3 |
| La cuenta atrás | En el chat | En el chat | En el chat | En `TeamCountdownOverlay` |

Con alguien observando, el launcher ya deja que cada quien elija su equipo a mano (`ObserverTeams`). Eso no cambia. Lo nuevo es que se dice en la sala desde antes, no solo en el chat al empezar.

## El orden

| Paso | Qué | Dónde | Necesita |
| --- | --- | --- | --- |
| 1 | Los puntos 2, 3, 4 y 5 | `specs/2-launcher.md`, A | Nada. **Se puede publicar solo** |
| 2 | Cambiar de papel y pedir permiso | `specs/1-servidor.md` | Nada |
| 3 | El punto 1 en la sala | `specs/2-launcher.md`, B | El paso 2 desplegado |

## Lo que decidí al diseñarlo

- **Con plaza libre no se pide permiso.** El anfitrión ya la abrió.
- **Aceptar abre una plaza.** No le quita el lugar a nadie: la sala queda con los mismos jugadores.
- **Nunca el anfitrión.** Su juego es el asiento 1 y siempre juega. El servidor ya lo rechaza en `/join`.
- **Ni en torneos ni en partida rápida.** Sus jugadores los pone el servidor.
- **Cambiar de papel quita el «Listo»** solo de quien cambia.

## Lo que no entra

- Bajar los 12 segundos. Haría falta que el DLL avise cuándo entró cada jugador.
- Avisar cuando alguien tiene mapas distintos. La sala compara tres archivos (`ModHashService.DefaultProbeFiles`) y ninguno es de `RM4`. Está recomendado, pero no dibujado ni pedido.
- Lo de observar desde el launcher, del paquete `design_observar_170`.

## Los archivos

| Archivo | Qué es |
| --- | --- |
| `specs/1-servidor.md` | Cambiar de papel y pedir permiso |
| `specs/2-launcher.md` | A: los cuatro arreglos. B: la plaza y el permiso |
| `PROMPT.md` | Los textos para pegar, uno por sesión |
| `Modo observador.dc.html` | El prototipo. Los botones de arriba de cada sala cambian de caso |
| `capturas/` | Cada caso |

Si algo no coincide, mandan las especificaciones, después el prototipo y después `.claude/rules/`. Si una regla choca y aquí no se dice, pregunta.
