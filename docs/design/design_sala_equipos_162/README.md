# La sala por equipos: sortear, cambiarse, ajustes y el dll · 26 de diciembre

Cuatro cambios en la sala, todos aprobados sobre el prototipo:

1. **Los equipos, lado a lado**, con la insignia de cada jugador y un botón para sortearlos parejos.
2. **Cambiarse de equipo con los equipos llenos.** Hoy el servidor responde `team_full` y nadie se puede mover.
3. **«Ajustes de la sala»**: el anfitrión cambia el tipo, las plazas, el nombre, quién entra y las reglas sin cerrar la sala.
4. **El dll de la entrada automática** pone a cada quien en su equipo dentro del juego, y el del anfitrión abre los huecos.

Toca tres repos, **en este orden**:

| Parte | Repo | Especificación |
| --- | --- | --- |
| 1. El servidor | `Gorgorito12/wol-launcher-lobby-node`, comparado con `e3e9534` | `specs/1-servidor.md` |
| 2. La sala del launcher | `Gorgorito12/AoE3-Mod-Launcher`, proyecto `WarsOfLibertyLauncher/`, comparado con `78a6a27` | `specs/2-launcher.md` |
| 3. El dll | `Gorgorito12/things-new`, comparado con `ff1bacb` | `specs/3-dll.md` |
| 4. El dll nuevo dentro del launcher | otra vez el launcher | `specs/4-dll-en-el-launcher.md` |

Cada parte se puede publicar sola. La 2 no depende de la 3: sin el dll nuevo, la sala dice que cada quien elige su equipo a mano, como hoy.

## Láminas

`Sala paso a paso.dc.html` es el prototipo. Ábrelo con un servidor local (`python -m http.server` en esta carpeta) y con internet. **Es referencia de diseño, no código para copiar.** El botón negro hace pasar lo siguiente; arriba se cambia entre anfitrión e invitado, y entre 2v2 y 3v3.

| Lámina | Qué enseña |
| --- | --- |
| **162a** | La sala a 1180 × 760, desde que se crea hasta el resultado |
| **162b** | La misma, a 900 × 600, que es el mínimo de la ventana. Sale debajo cuando la sala ya existe |

El panel claro de la derecha explica cada paso y **no va en el launcher**.

| Capturas | De qué |
| --- | --- |
| `01` a `03` | Van entrando y eligen equipo |
| `04` a `07` | El anfitrión, y «Cambiar equipos» |
| `08`, `09` | El sorteo, y volver a sortear cuando no hay otro igual de parejo |
| `10` a `12` | El invitado pide el cambio, espera, y así le llega al otro |
| `13` a `15` | Lo que dice la sala según quién tenga el dll |
| `16` a `18` | En partida, el resultado y un 3v3 |
| `20` a `22` | La ventana más pequeña |
| `23` a `26` | Los ajustes de la sala y lo que ve un invitado cuando cambia |

Los jugadores, su ELO, su puesto y los puntos son de muestra. Las probabilidades salen de `winProbability` del servidor con esos ELO.

## Qué manda si algo no coincide

1. Las especificaciones.
2. Las láminas.
3. `.claude/rules/` y `docs/design/design_handoff_README.md` del launcher. Si una regla choca con este paquete y la especificación no lo dice, pregunta antes de elegir.

## Lo que no entra

- Las salas de torneo y las de la partida rápida: ni botones nuevos ni ajustes. Sus equipos y su forma los pone el servidor.
- Que el anfitrión acomode en el juego los equipos de los demás. Cada dll pone solo al suyo.
- Una revancha en la misma sala. El servidor la cierra al recibir el resultado y eso sigue igual.
- La sala casual y la 1v1 se ven como hoy. Solo ganan el botón «Ajustes de la sala».
