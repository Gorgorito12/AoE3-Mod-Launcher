# Texto para pegar en Claude Code

Una sola sesión, en la raíz del repo del launcher. Copia antes la carpeta `design_campana_171` dentro de `docs/design/`.

---

Lee `docs/design/design_campana_171/README.md` y `docs/design/design_campana_171/specs/launcher.md` antes de escribir código.

`La campana.dc.html` es el prototipo: la opción elegida es la **171d**. No copies su código: cambia el WPF que ya existe.

Antes de escribir código, dame un plan corto: qué hay hoy y en qué archivos (se leyó `0586b48`), y qué choca con `CLAUDE.md`, `.claude/rules/` o con un test. Espera a que te diga que está bien.

Al implementar:

- La decisión de vibrar va en una clase pura con pruebas. La ventana solo la pinta.
- El botón de Amigos usa el mismo estilo y la misma `ShakeTile`: no puede cambiar.
- Comprueba con el Administrador de tareas que, con la campana tranquila y con el launcher en la bandeja, no gasta CPU.
- Prueba en español y en inglés, con el texto al 125 %, con la ventana más estrecha y con los efectos reducidos.
- Al terminar, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`.
- Actualiza `.claude/rules/ui-layout.md` si corresponde.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---
