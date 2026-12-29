# Textos para pegar en Claude Code

Son cuatro, uno por sesión. El orden recomendado es este, y cada uno se puede publicar solo. El del servidor hace falta antes del último.

Copia la carpeta `design_conexiones_168` dentro de `docs/design/` del repo del launcher.

## 1. Los enlaces del launcher

En la raíz del repo del launcher:

---

Lee `docs/design/design_conexiones_168/README.md` y `docs/design/design_conexiones_168/specs/2-conexiones.md` antes de escribir código. `design_chat_comunidad_164` tendría que estar ya hecho: si no lo está, dímelo antes de seguir. Haz las partes **A a H**. La parte I no, que necesita el servidor.

`Todo conectado.dc.html` es un prototipo de referencia y `capturas/` enseña los casos. Las páginas ahí van resumidas: no copies su aspecto ni su código. En el launcher solo cambia lo que se puede pulsar.

Antes de escribir código, dame un plan corto:

1. Qué hay hoy y en qué archivos. Los nombres salen de leer `9b5b391`; si algo cambió, dime el equivalente.
2. Qué choca con `CLAUDE.md`, `.claude/rules/`, `docs/design/design_handoff_README.md` o con un test. En cada caso dime qué propones; no borres un test sin decírmelo.
3. En qué orden lo haces, con algo que se pueda probar al final de cada paso. Propongo: A, que es un fallo; luego B, C, D y E; después «Volver» (F); y al final G y H.

Espera a que te diga que el plan está bien.

Al implementar:

- Un solo método para cada destino, y que todas las pantallas lo usen. Nada de repetir la lógica en cada una.
- Lo que hoy ya se pulsa tiene que seguir haciendo lo mismo.
- Nada de lo nuevo puede enseñar el número de alguien en posicionamiento ni un ELO privado.
- Al terminar cada paso, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`.
- Prueba en español y en inglés, a 900 × 620 y a 1280 × 1010, con el texto al 125 % y solo con el teclado.
- Actualiza las reglas de `.claude/rules/` que correspondan.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---

## 2. Amigos

En la raíz del repo del launcher, en una sesión nueva:

---

Lee `docs/design/design_conexiones_168/README.md` y `docs/design/design_conexiones_168/specs/3-amigos.md` antes de escribir código. Haz las partes **A a E**. F y G no, que necesitan el servidor o van con él.

`Amigos conectados.dc.html` es el prototipo, y enseña también partes de F y G que aún no tocan. No copies su código: cambia el WPF que ya existe.

Antes de escribir código, dame un plan corto: qué hay hoy y en qué archivos (se leyó `9b5b391`), qué choca con las reglas o con un test, y en qué orden lo haces. Propongo: la franja y «Jugar» (E), invitar a varios (A), «Contra ti» y la insignia (C y D), y la partida en el chat con «Revancha» (B).

Espera a que te diga que el plan está bien.

Al implementar:

- Las reglas nuevas van en `FriendsView`, sin ventana y con pruebas, como las que ya están.
- «Revancha» usa lo mismo que la de la sala: separa esa parte de `RematchAsync`, no la copies.
- No agregues peticiones periódicas.
- Al terminar cada paso, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`.
- Prueba en español y en inglés, a 1040 × 720 y a 720 × 460, con el texto al 125 % y solo con el teclado.
- Actualiza las reglas de `.claude/rules/` que correspondan.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---

## 3. El servidor

Copia `specs/1-servidor.md` a la raíz del repo `wol-launcher-lobby-node`, abre ahí una terminal, lanza `claude` y pega esto:

---

Lee `1-servidor.md` completo antes de escribir código. Son cuatro datos nuevos en `GET /lobbies/:id/live` y un filtro en `GET /matches`.

Dame primero un plan corto: qué cambia, qué tests agregas y si algo ya no coincide con el código (se escribió leyendo `a251dfa`). Espera a que te diga que está bien.

Al implementar:

- Los launchers que ya están instalados tienen que seguir igual.
- La probabilidad sale de `roomOdds`, no de una cuenta nueva. La desviación (`rd`) nunca sale en una respuesta.
- Nada de lo nuevo puede enseñar el número de alguien en posicionamiento ni un ELO privado, ni dejar que se deduzca.
- Pasa `npm run typecheck` y `npm test`, y enséñame una respuesta real de una partida 1v1 en curso y de una por equipos.
- No subas `1-servidor.md` al repo. No hagas pull, commit ni push sin que te lo pida, y el commit con `git commit -s`.

---

## 4. La partida en curso y los mapas

Con el servidor ya desplegado, en la raíz del repo del launcher y en una sesión nueva:

---

Lee `docs/design/design_conexiones_168/README.md`. Haz las partes **F y G** de `specs/3-amigos.md` y la **I** de `specs/2-conexiones.md`. `specs/1-servidor.md` dice lo que manda el servidor. `Amigos en partida.dc.html` y `Todo conectado.dc.html` son los prototipos.

Antes de escribir código, dame un plan corto: qué hay hoy y en qué archivos, qué choca con las reglas o con un test, y en qué orden lo haces. Espera a que te diga que está bien.

Al implementar:

- La probabilidad es la de antes de empezar, y tiene que decirlo siempre. No la presentes como si dijera cómo va la partida.
- Todo tiene que funcionar también con un servidor que no mande los campos nuevos ni aplique `map`.
- Se pregunta cada 30 segundos, solo con la partida desplegada y la ventana a la vista.
- Al terminar cada paso, sigue la skill `verify` y enséñame tus capturas junto a las de `capturas/`.
- Prueba en español y en inglés, con el texto al 125 % y solo con el teclado.
- No hagas pull, commit ni push sin que te lo pida. El commit, con `git commit -s`.

---
