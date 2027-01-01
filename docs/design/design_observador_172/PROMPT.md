# Textos para pegar en Claude Code

Una sesión por texto, en este orden. Prueba cada uno antes de pasar al siguiente.

Copia antes la carpeta `design_observador_172` dentro de `docs/design/` del repo del launcher.

---

## 1. Los cuatro arreglos del launcher

No necesita el servidor: se puede publicar solo. En la raíz del repo del launcher, abre `claude` y pega esto:

---

Lee `docs/design/design_observador_172/README.md` y la parte **A** de `docs/design/design_observador_172/specs/2-launcher.md` antes de escribir código. La B necesita un cambio del servidor: no la empieces, y no dejes botones suyos a la vista.

`Modo observador.dc.html` es el prototipo y enseña también la B. No copies su código: cambia el WPF que ya existe.

Antes de escribir código, dame un plan corto:

1. Qué hay hoy y en qué archivos. Si algo cambió desde `e0815f2`, dime el equivalente.
2. Qué choca con las reglas o con un test.
3. En qué orden lo haces, con algo que se pueda probar al final de cada paso. A1 va primero.

Espera a que te diga que el plan está bien.

Al implementar:

- En A1, enséñame primero dos pruebas que fallen: entrar con el servidor lento, y salir y volver a entrar en la misma sala.
- En A2, los tiempos reales no cambian. Solo lo que se ve.
- Sin nadie observando, la sala, los argumentos y el perfil tienen que quedar **exactamente** como hoy.
- Al terminar cada paso, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`. Las de la A son la 03, de la 05 a la 09, de la 12 a la 14, la 16 y la 17.
- Prueba en español y en inglés, en la ventana más estrecha y con el texto al 125 %.
- Actualiza `.claude/rules/mp-rooms-lobby.md`.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---

## 2. El servidor

Copia `specs/1-servidor.md` a la raíz de `wol-launcher-lobby-node`, abre ahí `claude` y pega esto:

---

Lee `1-servidor.md` completo. Dame primero un plan corto: qué cambia, qué puedes reutilizar de `swapRequests.ts` y `roomSettings.ts`, y qué recibe un launcher ya instalado. Espera a que te diga que está bien.

Al implementar:

- Las plazas se cuentan en la misma escritura que cambia el papel. Enséñame la prueba de dos personas pidiendo la última a la vez.
- Los launchers ya instalados tienen que poder seguir en la misma sala.
- Pasa `npm run typecheck` y `npm test`. No borres ninguna prueba sin decírmelo.
- No subas `1-servidor.md` al repo. No hagas pull, commit ni push sin que te lo pida, y el commit con `git commit -s`.

---

## 3. La plaza y el permiso

Con el 1 hecho y el 2 desplegado, en la raíz del repo del launcher:

---

Lee `docs/design/design_observador_172/README.md` y la parte **B** de `docs/design/design_observador_172/specs/2-launcher.md`. La A ya está hecha.

Dame primero un plan corto, con lo que cambió desde que se escribió la especificación. Espera a que te diga que está bien.

Al implementar:

- Con un servidor que no mande `room_roles`, la sala queda como está ahora.
- Haz las salas de muestra de los dos lados del permiso: quien pide y el anfitrión.
- Pruébalo con dos launchers en la misma sala, uno con la versión publicada, para ver qué recibe el viejo.
- Sigue la skill `verify` y enséñame tus capturas junto a la 01, la 02, la 04, la 10, la 11, la 15 y la 18.
- Cambia en `.claude/rules/mp-rooms-lobby.md` la línea que dice que no se puede cambiar de papel dentro de la sala.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.
