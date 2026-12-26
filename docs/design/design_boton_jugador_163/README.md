# 163 · El botón de cada jugador

Diseño aprobado para la lista **Jugadores** de Multijugador › Salas. Solo cambia el launcher: el servidor no se toca. No depende del paquete `design_sala_equipos_162`; se puede hacer antes o después.

**Hoy** cada fila tiene un globo que abre una conversación. Al entrar a una sala, el globo se cambia por otro botón que solo invita. El menú completo existe, pero únicamente sale con clic derecho.

**Queda así**

- Un solo botón de tres puntos en cada fila, estés o no en una sala. Abre ese mismo menú.
- Dentro de una sala, el menú empieza por «Invitar a mi sala».
- Si el jugador está en partida, esa opción sale apagada y dice «está jugando».
- Recién invitado, dice «Invitado» durante un minuto.
- El botón es translúcido, así que acompaña los tres niveles de «Transparencia».

| Archivo | Qué es |
| --- | --- |
| `specs/1-launcher.md` | Qué cambiar, los textos y las pruebas |
| `PROMPT.md` | El texto para pegar en Claude Code |
| `Botón de jugador.dc.html` | Prototipo que se puede pulsar (página 163) |
| `capturas/` | Cómo queda cada caso |

Los jugadores, las salas y los números son de ejemplo.

| Captura | Qué enseña |
| --- | --- |
| `01` | El botón de hoy, el nuevo, y el nuevo al pasar o abierto |
| `02` | Sin sala: no hay nada a qué invitar |
| `03` | En una sala: «Invitar a mi sala» primero |
| `04` | En una sala, y él está jugando |
| `05` | Recién invitado |
| `06` | El launcher entero, sin sala: un amigo que está en otra sala |
| `07` | El launcher entero, en tu sala: el menú se abre hacia arriba si no cabe abajo |
| `08` y `09` | Transparencia «Sólida» y «Máxima» |
