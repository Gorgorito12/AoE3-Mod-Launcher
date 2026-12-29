# Textos para pegar en Claude Code

Son dos, y el orden es este. El launcher funciona aunque el servidor todavía no tenga su parte; solo faltarían las insignias de quien no está conectado.

Copia la carpeta `design_chat_comunidad_164` dentro de `docs/design/` del repo del launcher.

## 1. El servidor

Copia `specs/1-servidor.md` a la raíz del repo `wol-launcher-lobby-node`, abre ahí una terminal, lanza `claude` y pega esto:

---

Lee `1-servidor.md` completo antes de escribir código. Es un cambio pequeño en el chat global: que el historial lleve también los datos de la insignia de quien ya no está conectado.

Dame primero un plan corto: qué cambia, qué tests agregas y si algo ya no coincide con el código (se escribió leyendo `a251dfa`). Espera a que te diga que está bien.

Al implementar:

- Los launchers que ya están instalados tienen que seguir igual.
- Nada de lo nuevo puede enseñar el número de alguien en posicionamiento, un ELO privado, ni que alguien que aparece desconectado está conectado.
- Pasa `npm run typecheck` y `npm test`, y enséñame un `global_state` real con un autor conectado y otro que no.
- No subas `1-servidor.md` al repo. No hagas pull, commit ni push sin que te lo pida, y el commit con `git commit -s`.

---

## 2. El launcher

Abre una terminal en la raíz del repo del launcher, lanza `claude` y pega esto:

---

Lee `docs/design/design_chat_comunidad_164/README.md` y `docs/design/design_chat_comunidad_164/specs/2-launcher.md` antes de escribir código. Son arreglos del chat, de las insignias y de la actividad de la comunidad. `specs/1-servidor.md` dice lo que manda el servidor. `Chat y comunidad.dc.html` es un prototipo de referencia y `capturas/` enseña cómo queda: no copies su código, cambia el WPF que ya existe.

Antes de escribir código, dame un plan corto:

1. Qué hay hoy y en qué archivos. Los nombres salen de leer `9b5b391`; si algo cambió, dime el equivalente.
2. Qué choca con `CLAUDE.md`, `.claude/rules/`, `docs/design/design_handoff_README.md` o con un test. En cada caso dime qué propones; no borres un test sin decírmelo.
3. Para la parte G, cuál de las cuatro causas puedes repetir. Si ninguna, dímelo antes de arreglar.
4. En qué orden lo haces, con algo que se pueda probar al final de cada paso. Propongo: el chat (A, B y C), las insignias y los recuadros (D, E y F), los dos botones de la barra (H) y la actividad (G).

Espera a que te diga que el plan está bien.

Al implementar:

- La parte A se hace una vez en `ChatSelection` y vale para los tres chats. No rompas la selección de varios mensajes ni «Reply».
- Tiene que funcionar también con un servidor que no mande `authors`.
- Al terminar cada paso, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`.
- Prueba en español y en inglés, a 900 × 620 y a 1280 × 1010, con el texto al 125 % y solo con el teclado.
- Actualiza `.claude/rules/mp-rooms-lobby.md`.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---
