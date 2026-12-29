# 3. Amigos: siempre hay algo que hacer

Leído en `9b5b391`. Rutas dentro de `WarsOfLibertyLauncher/`. Prototipos: `Amigos conectados.dc.html` (A a D) y `Amigos en partida.dc.html` (E a G). Las medidas, los colores y los botones son los que ya tiene `SocialWindow`.

## A. Invitar a varios

La tarjeta «Juega con tus amigos» de «Ahora mismo» (`BuildPlayCard`) pasa a dejarte elegir a quién invitas.

- **Sube de sitio:** va justo debajo de la sala abierta de un amigo, y encima de «Sin leer». Al final de la lista casi no se veía.
- Una casilla por amigo conectado, en tres columnas (dos si la ventana es estrecha): foto 32 con insignia 22, nombre, dónde está y el cuadro para marcar. 50 de alto.
- Orden: en línea, en otra sala, en partida. Quien juega sale apagado, con «está jugando», y no se marca.
- Hasta 5 marcados. Con más de 9 amigos conectados, el mismo buscador de la lista de invitar.

| Marcados | Sala | Botón |
| --- | --- | --- |
| 0 | — | «Abrir sala para amigos», como hoy |
| 1 | 1v1 | «Abrir e invitar» |
| 2 o 3 | 2v2 | «Abrir e invitar a 2» |
| 4 o 5 | 3v3 | «Abrir e invitar a 4» |

Al lado del botón dice «Sala 2v2 · falta 1 jugador, puede entrar otro amigo», o «están completos».

- El botón abre «Crear sala» con ese formato (`SelectKind`) y «Solo amigos» (`SelectAccess`) ya elegidos. Todo se puede cambiar ahí. Si cambias a un formato más chico, se invita igual a todos: entra quien llegue primero.
- Al crearla, se invita a cada uno con `SendInvite`. Si alguien empezó a jugar mientras tanto, a ese no se le manda.
- Si cancelas «Crear sala», las marcas siguen puestas.
- **«Tu sala está abierta»** enseña primero a los invitados, y dice «Ya entró» cuando entran. Llena la sala, los demás ya no llevan «Invitar».
- Sin amigos conectados, la tarjeta queda como hoy.
- No sale mientras estás en una sala o buscando rival, igual que ahora.

## B. La partida, en el chat

Cuando dos amigos juegan, queda una línea entre sus mensajes:

> **Ganaste** a Malinche **+9**
> Competitiva 1v1 · Andes · 24 min · 20:41

- **No es un mensaje.** El launcher la arma con tu propio historial, que ya tiene: las partidas donde salen los dos (como `VersusView.For`). No se guarda, no cuenta como sin leer, no sale en la vista previa de la lista y no se puede responder.
- Va en su hora, entre los mensajes. Solo de los últimos 30 días, lo mismo que duran los mensajes.
- Qué dice: «Ganaste a X», «Perdiste contra X». Si jugaron en el mismo equipo, «Ganaron juntos» o «Perdieron juntos». Sin ganador, «Jugaste con X, sin resultado».
- El número es **el tuyo**. No va en casual, si no puntuó, ni si estás en posicionamiento.
- Centrada, 470 de ancho como mucho, radio 10, con el icono del mod de 32. Corta el grupo de globos.
- Una conversación sin mensajes pero con partidas también las enseña.
- El historial se pide al abrir la conversación si tiene más de 5 minutos, y al terminar una partida.

**«Revancha»** sale solo en la última, si terminó hace menos de una hora, fue 1v1, y tu amigo está en línea y sin sala.

- Abre una sala igual (mod, formato y reglas) y lo invita, **sin pasar por «Crear sala»**. Es lo que hace `RematchAsync`, que hoy lee los datos de la sala que acaba de terminar: separa la parte que crea e invita, y úsala en las dos.
- Después dice «✓ Invitado».
- No sale si estás en una sala, buscando rival, o no tienes ese mod instalado.

## C. «Contra ti»

El recuadro de la cabecera se pulsa. Lleva una flecha pequeña al lado del texto y abre una tarjeta debajo:

- «Tú contra Kaiser», «Ganaste 8, perdiste 11 · 19 partidas entre los dos», las tres últimas con su fecha, mapa y resultado, y «Ver su perfil».
- Es el contenido de `BuildVersusCard`. Los totales salen de `HeadToHead`, como el recuadro; las tres últimas, de tu historial.
- 344 de ancho, el aspecto de la tarjeta del engranaje pero **sin oscurecer el resto**. Se cierra con Esc, al pulsar fuera o al cambiar de conversación.

## D. La insignia

La insignia grande de la cabecera, con su nombre y su puesto, es un botón que abre la guía de rangos, en 1v1 o Equipos según cuál sea.

## E. La franja: una acción para cada caso

Hoy `StripOf` no devuelve nada para un amigo en línea, en una sala llena o sin conexión. El orden completo queda así, y sale el primero que toque:

| Caso | Franja | Botón |
| --- | --- | --- |
| Bloqueado, o te pide amistad | Como hoy | Como hoy |
| En una sala con hueco | Como hoy | Unirse |
| **Acaba de jugar** (parte G) | «Halcón ganó» | Felicitar · Jugar |
| Tienes una sala abierta | Como hoy | Invitar |
| En partida | Como hoy, y se despliega (parte F) | Avisarme |
| **En una sala llena** | El nombre y «sala llena, 4 de 4» | Avisarme si hay hueco |
| **En línea** | «Malinche está en línea» | Jugar |
| **Sin conexión** | «Bicorne está sin conexión» | Avisarme |
| Solicitud enviada, o no es tu amigo | Como hoy | Como hoy |

- **«Jugar»** es la parte A con una sola persona: «Crear sala» en 1v1 y «Solo amigos», y al crearla lo invita. También va en el menú de la persona, como «Abrir sala e invitar», antes de «Enviar un mensaje». No sale si estás en una sala o buscando rival.
- **Con «Revancha» a la vista** (parte B), la franja «está en línea» no sale: serían dos botones para casi lo mismo.
- **«Avisarme si hay hueco»** es el mismo aviso de Salas, `RoomAlertKind.SeatFrees`.
- **Sin conexión**, solo si tienes apagado «Se conecte» en la tarjeta del engranaje: encendido, ya te avisa de todos. Es un aviso, una sola vez, y se guarda aunque cierres el launcher. Hasta 20. Se olvida si dejan de ser amigos o lo bloqueas.
- Pedido, dice «Te avisamos» en verde y otro clic lo quita, como hoy.

## F. La partida en curso (necesita el servidor)

En «En partida» de «Ahora mismo» y en la franja de la conversación, una flecha despliega la partida:

1. Los dos lados: foto 36, insignia 25, nombre y ELO. Por equipos, cada uno con los suyos.
2. En medio, los minutos que lleva, y una barra hasta lo que suelen durar.
3. Una barra con la probabilidad de cada lado. Debajo, **«Probabilidad de ganar, antes de empezar»**, y «Entre ellos 3–2».

| Caso | Qué dice |
| --- | --- |
| Pasó de lo normal | La barra se llena y pasa a ámbar: «más de lo normal, 22» |
| Por equipos, alguien ya salió | «Boyero ya salió del juego: quedan 2 contra 1», y su nombre se apaga |
| Alguien en posicionamiento | «Sin pronóstico: Lautaro todavía está en posicionamiento» |
| Alguien con ELO privado | «Sin pronóstico: alguien tiene su ELO privado». Sin decir quién |
| Casual | «Sin pronóstico: es casual y no cambia el ELO de nadie» |
| El servidor no manda algo | Esa parte no sale. Sin nada, no hay flecha |

- **La frase «antes de empezar» no se quita.** Sin ella parece que dice cómo va, y no es así.
- El porcentaje no se mueve durante la partida, tampoco cuando alguien sale.
- En la conversación se abre sola. En «Ahora mismo», sola si hay un amigo jugando, y plegada si hay dos o más. Si la pliegas, se queda así hasta cerrar la ventana.
- Por debajo de 900 de ancho empieza plegada.
- Desplegada, la línea de arriba no repite los minutos.
- Se pide con `GetLobbyLiveAsync` al desplegarla y luego **cada 30 segundos**, solo con la ventana a la vista y sin minimizar. Los minutos los cuenta el launcher.
- Las fotos y los nombres abren su perfil. El ELO pasa por `RatingLine`.

## G. Cómo terminó

Cuando un amigo sale de una partida con el launcher abierto, se pide el resultado una vez, como `ReadRoomResultAsync` (que ya reintenta a los 3,5 segundos).

- **En la lista**, su segunda línea dice «Ganó hace 1 min» en verde o «Perdió hace 1 min» en rojo suave. Un mensaje sin leer va antes.
- **En «Ahora mismo»**, una tarjeta «Acaban de jugar», donde estaba «En partida».
- **En la conversación**, la franja de la parte E.
- Dura 15 minutos, o hasta que entra a otra sala o partida. Sin ganador guardado, no sale nada.
- **«Felicitar»** solo si ganó: abre la conversación con «¡Bien jugado!» escrito, **sin enviarlo**. Si ya había algo escrito, no lo toca (`OpenSocial` ya lo hace con `draft`).
- Si la partida fue contra ti, no sale: ya está la línea de la parte B.
- Dos amigos en la misma partida: una sola fila si van juntos, y las dos si iban en contra.
- No agrega ningún aviso flotante. El de «Avisarme» sigue igual.

## Pruebas

- `StripOf` y la lista de acciones del menú, con cada fila de la tabla E y las combinaciones: sala propia y amigo jugando, «Revancha» a la vista, aviso general encendido.
- Cuántos marcados da qué formato. Quien empieza a jugar mientras estaba marcado, se desmarca.
- Las líneas de partidas: orden con los mensajes, cambio de día, juntos y en contra, sin ganador, y que no cambian el contador de sin leer.
- La parte F con cada caso de su tabla, y con un servidor que no manda ninguno de los cuatro campos.
- Que no se pida nada con la ventana minimizada o cerrada.
- En español y en inglés, a 1040 × 720 y a 720 × 460, con el texto al 125 % y solo con el teclado.
