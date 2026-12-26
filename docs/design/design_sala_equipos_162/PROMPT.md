# Textos para pegar en Claude Code

Son cuatro, en este orden. Espera a que cada parte esté probada antes de pasar a la siguiente. La 3 puede ir en paralelo con la 2.

Copia la carpeta `design_sala_equipos_162` dentro de `docs/design/` del repo del launcher.

## 1. El servidor

Copia `specs/1-servidor.md` a la raíz del repo `wol-launcher-lobby-node`, abre ahí una terminal, lanza `claude` y pega esto:

---

Lee `1-servidor.md` completo antes de escribir código. Son cambios aprobados en la sala: sortear los equipos, mover a varios, pedir el cambio a otro jugador y cambiar los ajustes sin cerrarla.

Dame primero un plan corto: qué cambia en cada archivo, qué tests agregas y si algo de lo que dice el documento ya no coincide con el código (se escribió leyendo `e3e9534`). Espera a que te diga que está bien.

Al implementar:

- Los launchers que ya están instalados tienen que seguir funcionando en la misma sala que uno nuevo.
- El sorteo, la regla de los ajustes y la de pedir el cambio van en funciones puras con su test.
- No toques las salas de torneo ni las de partida rápida, salvo para rechazar lo nuevo.
- Pasa `npm run typecheck` y `npm test`, y enséñame los frames reales de un sorteo, de un cambio pedido y aceptado, y de pasar un 2v2 a casual.
- No subas `1-servidor.md` al repo. No hagas pull, commit ni push sin que te lo pida, y el commit con `git commit -s`.

---

## 2. La sala del launcher

Abre una terminal en la raíz del repo del launcher, lanza `claude` y pega esto:

---

Lee `docs/design/design_sala_equipos_162/README.md` y `docs/design/design_sala_equipos_162/specs/2-launcher.md` antes de escribir código. Es un cambio ya aprobado en la sala: los equipos lado a lado, sortearlos, cambiarse de lugar y los ajustes de la sala. `specs/1-servidor.md` dice los frames. `Sala paso a paso.dc.html` es un prototipo de referencia y `capturas/` enseña cómo queda cada momento: no copies su código, cambia el WPF que ya existe.

Antes de escribir código, dame un plan corto:

1. Qué hay hoy y en qué archivos. Los nombres salen de leer `78a6a27`; si algo cambió, dime el equivalente.
2. Qué choca con `CLAUDE.md`, `.claude/rules/`, `docs/design/design_handoff_README.md` o con un test. En cada caso dime qué propones; no borres un test sin decírmelo.
3. En qué orden lo haces, con algo que se pueda probar al final de cada paso. Propongo: el panel (A, D y E), cambiarse (B y C) y los ajustes (F).

Espera a que te diga que el plan está bien.

Al implementar:

- Tiene que funcionar también con un servidor que no mande `room_edit`.
- No toques el dll ni los argumentos del juego: es la parte 4.
- La casual, la 1v1, los torneos y la partida rápida se ven como hoy.
- Al terminar cada paso, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`.
- Prueba en español y en inglés, a 900 × 600 y a 1180 × 760, con el texto al 125 %, solo con el teclado, como anfitrión y como invitado, en 2v2 y en 3v3.
- Actualiza `.claude/rules/mp-rooms-lobby.md`.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---

## 3. El dll

Copia `specs/3-dll.md` a la raíz del repo `things-new`, abre ahí una terminal, lanza `claude` y pega esto:

---

Lee `3-dll.md` completo antes de escribir código. Hay que ampliar `lanAutoStart` para que, ya dentro de la sala LAN, ponga a este jugador en su equipo y, si es el anfitrión, abra los huecos.

Primero **solo investiga**: contesta los cinco puntos de «Lo que hay que averiguar» con lo que leas en el ejecutable y lo que midas en el juego, y dime qué se puede hacer y qué no. Dime también dónde están `src/lanhelper.cpp` y el target `LanHelper`. No escribas código hasta que te diga que sigas.

Al implementar:

- Nunca escribas el equipo de otro jugador.
- Si la página del juego no es la que conoces, no hagas nada y anótalo en el registro.
- Pídeme las pruebas con dos juegos abiertos; yo las hago.
- No subas `3-dll.md` al repo. No hagas pull, commit ni push sin que te lo pida.

---

## 4. El dll nuevo dentro del launcher

Cuando el dll esté probado, en la raíz del repo del launcher:

---

Lee `docs/design/design_sala_equipos_162/specs/4-dll-en-el-launcher.md` y `WarsOfLibertyLauncher/Assets/LanHelper/README.md`. El dll nuevo está en [ruta del archivo]. Cámbialo, pásale el equipo y las plazas al abrir el juego, y avisa a la sala quién lo tiene.

Dame un plan corto y espera a que te diga que está bien. No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---
