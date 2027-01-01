# Textos para pegar en Claude Code

Son dos sesiones. La segunda es opcional y necesita los dos repos.

Copia antes la carpeta `design_medalla_grande_169` dentro de `docs/design/` del repo del launcher.

## 1. La medalla y la pintura

En la raíz del repo del launcher:

---

Lee `docs/design/design_medalla_grande_169/README.md` y las partes **A** y **B** de `docs/design/design_medalla_grande_169/specs/launcher.md` antes de escribir código. La C necesita el servidor: déjala.

`Logros generales.dc.html` es el prototipo. No copies su código: cambia el WPF que ya existe.

Antes de escribir código, dame un plan corto: qué hay hoy y en qué archivos (se leyó `0586b48`), cómo vas a mover la pintura en WPF sin que se note a saltos, y qué choca con `CLAUDE.md`, `.claude/rules/` o con un test. Espera a que te diga que está bien.

Al implementar:

- Haz primero la A entera y enséñamela. Después la B.
- Las listas, los filtros y la marca de grabar no cambian.
- Al terminar cada parte, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`. De la pintura, enséñame también un momento a medio camino.
- Prueba en español y en inglés, en la ventana más estrecha, con el texto al 125 %, solo con el teclado y con los efectos reducidos.
- Actualiza `.claude/rules/mp-elo-replays.md`.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---

## 2. «Ver la partida»

Primero el servidor. Copia `specs/servidor.md` a la raíz de `wol-launcher-lobby-node`, abre ahí `claude` y pega esto:

---

Lee `servidor.md` completo. Dame un plan corto con qué cambia y qué tests tocan. Espera a que te diga que está bien. Pasa `npm run typecheck` y `npm test`. No subas `servidor.md` al repo. No hagas pull, commit ni push sin que te lo pida, y el commit con `git commit -s`.

---

Con eso desplegado, en el repo del launcher:

---

Haz la parte **C** de `docs/design/design_medalla_grande_169/specs/launcher.md`. A y B ya están hechas. Con un servidor que no mande `match`, todo tiene que seguir como está. Plan corto antes de escribir código, y no hagas commit ni push sin que te lo pida.

---
