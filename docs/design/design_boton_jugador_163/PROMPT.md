# Texto para pegar en Claude Code

Es uno solo. Copia la carpeta `design_boton_jugador_163` dentro de `docs/design/` del repo del launcher, abre una terminal en la raíz del repo, lanza `claude` y pega esto:

---

Lee `docs/design/design_boton_jugador_163/README.md` y `docs/design/design_boton_jugador_163/specs/1-launcher.md` antes de escribir código. Es un cambio ya aprobado en la lista Jugadores de Salas: un solo botón de tres puntos que abre el menú que hoy sale con clic derecho. `Botón de jugador.dc.html` es un prototipo de referencia y `capturas/` enseña cómo queda: no copies su código, cambia el WPF que ya existe.

Antes de escribir código, dame un plan corto:

1. Qué hay hoy y en qué archivos. Los nombres salen de leer `78a6a27`; si algo cambió, dime el equivalente.
2. Qué choca con `CLAUDE.md`, `.claude/rules/`, `docs/design/design_handoff_README.md` o con un test. En cada caso dime qué propones; no borres un test sin decírmelo.
3. Cómo evitas que la lista se rehaga con un menú abierto.

Espera a que te diga que el plan está bien.

Al implementar:

- No toques el servidor, la ventana de la sala ni lo que hace cada opción del menú.
- El clic derecho sobre la fila sigue abriendo el mismo menú.
- La regla de cuándo sale «Invitar a mi sala» va en una función pura con su test.
- Al terminar, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`.
- Prueba en español y en inglés, a 1100 × 700, con el texto al 125 %, en los tres niveles de transparencia y solo con el teclado.
- Actualiza `.claude/rules/mp-rooms-lobby.md`.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---
