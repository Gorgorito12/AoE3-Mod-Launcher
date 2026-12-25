# Texto para pegar en Claude Code

Copia la carpeta `design_logros_157` dentro de `docs/` del repo, abre una terminal en la raíz, lanza `claude` y pega esto:

---

Lee `docs/design/design_logros_157/README.md` y después las dos especificaciones de `docs/design/design_logros_157/specs/`, antes de escribir código. Son dos retoques ya aprobados sobre la ventana del perfil que ya existe. `Logros por juego.dc.html` es un prototipo de referencia y `capturas/` enseña cada pantalla: no copies su código, cambia el WPF que ya existe.

Los bloques:

1. **Las medallas, por juego** · `specs/1_logros_por_juego.md`
2. **El scroll del perfil y el de Matches** · `specs/2_scroll.md`

Antes de escribir código, dame un plan corto:

1. Qué hay hoy de cada bloque y en qué archivos. Los nombres salen de leer `ad6e361`; si algo cambió, dime el equivalente.
2. Qué choca con `CLAUDE.md`, `.claude/rules/`, `docs/design/design_handoff_README.md` o con un test. En cada caso dime qué propones; no borres un test sin decírmelo.
3. Qué estilos y pinceles reutilizas y cuáles declaras nuevos.
4. Los commits que propones: uno por bloque.

Espera a que te diga que el plan está bien.

Al implementar:

- Un bloque cada vez. Al terminar cada uno, sigue la skill `verify`, enséñame tus capturas junto a las de `capturas/` y espera mi visto bueno.
- No hagas pull, commit ni push sin que te lo pida. Los commits, con `git commit -s`.
- No quites nada que hoy funcione, salvo lo que la especificación manda quitar.
- No toques el servidor: ya manda todo lo que hace falta.
- Las medallas ganadas del prototipo son inventadas. Si falta un dato, usa el estado que dice la especificación; nunca un número de relleno.
- La lógica nueva va en funciones puras con su test.
- Los textos van en `Localization/Strings*.cs`, en español y en inglés. Prueba los dos: el inglés no puede cortar nada.
- Prueba el perfil a 780 × 480, 780 × 640, 1100 × 760 y 1600 × 1000, y con el texto al 125 %. Matches, a 900, 1100 y 1600 de ancho.
