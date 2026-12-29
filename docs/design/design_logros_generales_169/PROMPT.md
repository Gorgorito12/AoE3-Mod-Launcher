# Textos para pegar en Claude Code

Son tres, uno por sesión y en este orden. El tercero necesita el servidor ya desplegado.

Copia la carpeta `design_logros_generales_169` dentro de `docs/design/` del repo del launcher.

## 1. La marca de grabar

En la raíz del repo del launcher:

---

Lee `docs/design/design_logros_generales_169/README.md` y la parte **A** de `docs/design/design_logros_generales_169/specs/2-launcher.md` antes de escribir código. Haz solo la A: las demás necesitan el servidor.

`Logros generales.dc.html` es el prototipo y `capturas/` enseña los casos. Enseña también «Generales», que todavía no toca. No copies su código: cambia el WPF que ya existe.

Antes de escribir código, dame un plan corto: qué hay hoy y en qué archivos (se leyó `b531431`), y qué choca con `CLAUDE.md`, `.claude/rules/` o con un test. Espera a que te diga que está bien.

Al implementar:

- Qué medalla necesita la grabación lo decide `MedalRecording`, como hoy. No hagas otra lista.
- La marca no puede tapar el tooltip de la medalla.
- Al terminar, sigue la skill `verify` y enséñame tus capturas junto a `02-generales.jpg`, `05-que-cuenta.jpg` y `06-marcas-en-las-guerras.jpg`.
- Prueba en español y en inglés, en la ventana más estrecha y con el texto al 125 %.
- Actualiza `.claude/rules/mp-elo-replays.md`.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---

## 2. El servidor

Copia `specs/1-servidor.md` y la carpeta `specs/servidor` a la raíz del repo `wol-launcher-lobby-node`, abre ahí una terminal, lanza `claude` y pega esto:

---

Lee `1-servidor.md` completo antes de escribir código. En `servidor/` hay una migración y ocho pruebas que ya se probaron contra `493c6d3` en una copia aparte.

Dame primero un plan corto: qué cambia, qué tests hay que cambiar y si algo ya no coincide con el código. Espera a que te diga que está bien.

Al implementar:

- No borres ni cambies ninguna fila de `player_achievements`. La migración solo agrega.
- Los launchers que ya están instalados tienen que ver las mismas medallas, las mismas fechas y los mismos totales que hoy. Enséñame `GET /users/:id/achievements?mod=wol` antes y después de la migración, con un jugador que tenga medallas en dos mods.
- Unas 50 pruebas esperan cada medalla en su mod y van a fallar. Cámbialas para que busquen la general en su lista. No borres ninguna sin decírmelo.
- Pasa `npm run typecheck` y `npm test`, y agrega el archivo de pruebas nuevo a la lista de `package.json`.
- Antes de desplegar, prueba la migración en una copia de la base de datos real y dime cuántas medallas generales crea y cuántos jugadores tienen.
- No subas `1-servidor.md` ni la carpeta `servidor/` al repo. No hagas pull, commit ni push sin que te lo pida, y el commit con `git commit -s`.

---

## 3. «Generales» en el launcher

Con el servidor ya desplegado, en la raíz del repo del launcher y en una sesión nueva:

---

Lee `docs/design/design_logros_generales_169/README.md` y `docs/design/design_logros_generales_169/specs/2-launcher.md` antes de escribir código. La parte A ya está hecha. Haz de la **B a la F**. `specs/1-servidor.md` dice lo que manda el servidor.

Antes de escribir código, dame un plan corto:

1. Qué hay hoy y en qué archivos. Si algo cambió desde `b531431`, dime el equivalente.
2. Qué choca con las reglas o con un test. `MedalsByGameTests` fija que la pestaña abre en el juego con más medallas, y eso cambia: dime cómo queda cada prueba. No borres ninguna sin decírmelo.
3. En qué orden lo haces, con algo que se pueda probar al final de cada paso.

Espera a que te diga que el plan está bien.

Al implementar:

- Con un servidor que no mande la lista general, todo tiene que seguir como hoy.
- «Generales» no es un mod: no puede salir en la Biblioteca, en los filtros de mods, al crear una sala ni en Mazos.
- Al terminar cada paso, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`.
- Prueba en español y en inglés, en la ventana más estrecha, con el texto al 125 % y solo con el teclado.
- Actualiza las reglas de `.claude/rules/` que correspondan.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---
