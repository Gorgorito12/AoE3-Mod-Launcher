# Logros por juego y el scroll del perfil · 25 de diciembre

Repo: `Gorgorito12/AoE3-Mod-Launcher`, proyecto WPF `WarsOfLibertyLauncher/`. Comparado con el código en `ad6e361`.

| # | Qué | Especificación | Capturas |
| --- | --- | --- | --- |
| 1 | En Logros se ve de qué juego son las medallas y que hay más juegos | `specs/1_logros_por_juego.md` | `1-*` |
| 2 | El scroll del perfil: la rueda, la barra y el botón «↑», y lo mismo en Matches | `specs/2_scroll.md` | `2-*` |

Los dos bloques son independientes. **No hace falta tocar el servidor:** ya manda cuántas medallas hay en cada juego.

El prototipo es `Logros por juego.dc.html`. Ábrelo con un servidor local (`python -m http.server` en esta carpeta) y con internet. **Es referencia de diseño, no código para copiar.**

| Lámina | Qué es |
| --- | --- |
| **157b** | Lo que hay que construir, a 1100 × 760. La rueda, la barra y «↑» se mueven como deben hacerlo en el launcher |
| **157e** | Lo mismo a 780 × 640, en el perfil de otro jugador |
| **157f** | Matches, con el mismo botón «↑», la misma rueda y el clic en la barra |
| 157a | Cómo está hoy. Sirve para comparar |
| 157c, 157d | Opciones descartadas. No se construyen |

Los botones de arriba cambian cuántos juegos tienen medallas y qué mod está en la Biblioteca.

## Qué manda si algo no coincide

1. La especificación de cada bloque.
2. La 157b, la 157e y la 157f.
3. `docs/design/design_handoff_README.md` y `.claude/rules/`. Si una regla choca con este paquete y la especificación no lo dice, pregunta antes de elegir.

**Las medallas ganadas son de ejemplo.** Las listas y los totales de cada juego son los del servidor.

## Al terminar

Actualiza la parte de perfiles de `.claude/rules/mp-elo-replays.md` (en qué juego abre Logros y qué cuenta el número de la pestaña) y añade a `.claude/rules/ui-layout.md` una línea sobre `PageScroll` y la barra compartida.
