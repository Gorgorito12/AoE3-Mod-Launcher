# 166, 167 y 168 · Todo conectado

Tres propuestas que se completan: que cada nombre, partida, torneo, civilización y mapa del launcher lleve a su sitio (168), y que en Amigos siempre haya algo que hacer con cada persona (166 y 167).

Escrito leyendo el launcher en `9b5b391` (v1.2.0g) y el servidor en `a251dfa`. Parte de `design_amigos` y de `design_boton_jugador_163`, que ya están hechos, y va **después** de `design_chat_comunidad_164`.

**La guía de rangos.** El 164 la deja solo en Clasificación. Este agrega dos sitios más, y ninguno otro: la insignia grande de la cabecera del perfil, y la de la cabecera de una conversación de Amigos. En las listas, las salas, los torneos y el chat, la insignia es parte del jugador y abre lo mismo que su nombre.

## El orden

| Paso | Qué | Dónde | Servidor |
| --- | --- | --- | --- |
| 1 | Un fallo: «Se puntuó una partida tuya» abre el perfil, no la partida | `specs/2-conexiones.md`, A | No |
| 2 | Jugadores, partidas, torneos y civilizaciones llevan a su sitio, con «Volver» | `specs/2-conexiones.md`, B a F | No |
| 3 | Insignia, puesto y mods | `specs/2-conexiones.md`, G y H | No |
| 4 | Amigos: invitar a varios, la partida en el chat, «Contra ti» y la insignia | `specs/3-amigos.md`, A a D | No |
| 5 | Amigos: «Jugar», «Avisarme si hay hueco» y quien está sin conexión | `specs/3-amigos.md`, E | No |
| 6 | La partida en curso de un amigo, y cómo terminó | `specs/3-amigos.md`, F y G | **Sí** |
| 7 | Los mapas | `specs/2-conexiones.md`, I | **Sí** |

Cada paso se puede publicar solo.

## Lo que no se puede hacer

**Un marcador en vivo.** El juego escribe la grabación al cerrarse, así que nadie sabe cómo va la partida por dentro. Lo que se enseña es lo que se sabe de verdad: la probabilidad con la que empezó, el historial entre ellos, cuánto lleva y si alguien ya salió. No lo presentes como si fuera el estado de la partida.

## Los archivos

| Archivo | Qué es |
| --- | --- |
| `specs/1-servidor.md` | Cuatro datos nuevos en `/lobbies/:id/live` y un filtro en `/matches` |
| `specs/2-conexiones.md` | Los enlaces en todo el launcher |
| `specs/3-amigos.md` | La ventana de Amigos |
| `PROMPT.md` | Los textos para pegar en Claude Code, uno por sesión |
| `Todo conectado.dc.html` | Prototipo (168). Lo de borde ámbar es nuevo; hay un botón para quitar las marcas |
| `Amigos en partida.dc.html` | Prototipo (166) |
| `Amigos conectados.dc.html` | Prototipo (167). Incluye también lo de la 166 |
| `capturas/` | Cómo queda cada caso |

En el prototipo 168 las páginas van resumidas y todo ocurre en una sola ventana. **No copies su aspecto**: cada página del launcher se queda como está, y solo cambia lo que se puede pulsar. Los jugadores, las partidas y los números son de ejemplo.
