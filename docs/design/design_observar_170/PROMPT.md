# Textos para pegar en Claude Code

Una sesión por texto, en este orden. **No pases al siguiente sin haber probado el anterior.** El paso 0 lo hacen personas: está en `specs/0-prueba-a-mano.md`.

Copia antes la carpeta `design_observar_170` dentro de `docs/design/` del repo del launcher.

---

# Observar en el juego

## 1. El servidor

Copia `specs/1-servidor.md` a la raíz de `wol-launcher-lobby-node`, abre ahí `claude` y pega esto:

---

Lee `1-servidor.md` completo. Haz solo la **A**. La B depende de una prueba que todavía no se ha hecho.

Dame primero un plan corto: qué cambia, dónde se cuenta hoy a los observadores como participantes o como asientos, y qué tests hay que cambiar. Espera a que te diga que está bien.

Al implementar:

- Empieza por A1, que es un fallo de hoy, y enséñame una prueba que falle antes y pase después.
- Los launchers ya instalados tienen que poder seguir en la misma sala.
- Pasa `npm run typecheck` y `npm test`. No borres ninguna prueba sin decírmelo.
- No subas `1-servidor.md` al repo. No hagas pull, commit ni push sin que te lo pida, y el commit con `git commit -s`.

---

## 2. El DLL

Copia `specs/2-dll.md` a la raíz de `things-new`, cambia a la rama `claude/lan-helper`, abre ahí `claude` y pega esto:

---

Lee `2-dll.md`. Haz solo la **A**.

Primero comprueba dos cosas en un lobby de Wars of Liberty, con dos copias en este PC, y dime el resultado antes de cambiar código: si se puede poner un tercer equipo con «Observer mode» marcado, y cómo se llama esa casilla en `MultiplayerGameSettings`.

Después, plan corto. Los equipos 1 y 2 tienen que seguir igual que hoy. No subas `2-dll.md` al repo, y no hagas commit ni push sin que te lo pida.

---

## 3. La sala

Con 1 y 2 hechos, en la raíz del repo del launcher:

---

Lee `docs/design/design_observar_170/README.md` y la parte **A** de `docs/design/design_observar_170/specs/3-launcher.md` antes de escribir código. La B espera a una prueba: no la empieces, y no dejes botones suyos a la vista.

`Observar una partida.dc.html` es el prototipo, y enseña también la B. No copies su código: cambia el WPF que ya existe.

La grabación real de una partida con observador está en: [pon aquí la ruta].

Antes de escribir código, dame un plan corto:

1. Qué hay hoy y en qué archivos. Si algo cambió desde `0586b48`, dime el equivalente.
2. Qué choca con las reglas o con un test.
3. En qué orden lo haces, con algo que se pueda probar al final de cada paso. A1 va primero.

Espera a que te diga que el plan está bien.

Al implementar:

- Sin observadores, la sala, los argumentos y el perfil tienen que quedar **exactamente** como hoy.
- «Observer mode» se quita siempre que no haya observadores. Si se queda puesta, alguien pierde su ciudad en la partida siguiente.
- Al terminar cada paso, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`, de la 01 a la 07 y la 18.
- Prueba en español y en inglés, en la ventana más estrecha y con el texto al 125 %.
- Actualiza `.claude/rules/mp-rooms-lobby.md`.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---

# Observar desde el launcher

## 4. La prueba de lectura

Se puede hacer en cualquier momento, sin esperar a lo de arriba. En `things-new`, con `2-dll.md` en la raíz:

---

Lee `2-dll.md`. Haz solo la **B**. Es una prueba para saber si se puede, no la función: una compilación aparte, que no se publica.

Dame primero un plan corto: desde qué punto del juego vas a leer y por qué es seguro, y qué datos ya están en `docs/engine-symbols.md`. Espera a que te diga que está bien.

Al terminar, enséñame los cinco resultados que pide el documento, con números. Si algo no se puede leer, dilo tal cual. No sigas con el servidor ni con el launcher.

---

## 5 y 6. El servidor y la ventana

Solo si la prueba salió bien. Los textos los preparamos entonces, con las medidas reales: cambian el tamaño de los trozos y lo que se puede enseñar.
