# Insignias de rango con imagen (diseños 127, 132, 135, 137 y 138)

Siete imágenes, una por rango, en lugar del escudo que dibujaba el código. Manda **«Insignias
animaciones» (138)**; las medidas salen de v6 (132), v9 (135) y v11 (137), y el rango Nómada, de
«Insignias históricas» (127), opción A. Las páginas necesitan `support.js`, que va en esta carpeta.
v6, v9 y v11 también enseñan versiones anteriores de las imágenes que no se copiaron: esos huecos
salen vacíos.

El launcher usa `Assets/Badges/*.png`: los mismos dibujos que `insignias_r/`, sin el número de
versión en el nombre.

## Qué se construyó

- **La imagen y su sitio** (`Services/Multiplayer/RankBadgeArt.cs`): centro del escudo, centro y color
  del número. Lo que mide igual en todos los rangos es el **escudo**, no la imagen: la caja sigue
  siendo ancho × 7/6 y la corona, el laurel y los rayos sobresalen de ella. Por eso nada que contenga
  una insignia puede recortar su contenido.
- **Las luces** (`Services/Multiplayer/RankBadgeTiming.cs`): Nómada y Descubrimiento no tienen;
  Colonial, un barrido suave cada 10 s; Fortalezas, barrido cada 8 s, aura y pulso del número;
  Industrial, lo mismo y ascuas de sus dos chimeneas; Imperial (6 s) y Soberano (5,2 s), el golpe de
  luz con borde, destellos y ascuas.
- **Nómada**: quien no tiene ninguna partida puntuada en esa clasificación. Con una o más, y sin
  acabar el posicionamiento, es Descubrimiento. Si el servidor no dice cuántas lleva, también.
- **La insignia de equipos**: el escudo de atrás es la misma imagen, más pequeña y oscura, con el
  hueco del de delante recortado.

Para verlo: `--demo-elo=guide`, y `guide:sovereign`, `:industrial`, `:nomad` y `:team`.

## Decisiones del mantenedor (21 de diciembre de 2026)

- El número es **el puesto** en la clasificación, no el ELO.
- **Colonial va sin añadidos** (137 dibujaba dos variantes con adornos).
- La opción B de 127, que repartía los rangos por porcentaje de la tabla, se descarta: van por ELO.

## Dónde no se siguió al pie de la letra, y por qué

- **El número no baja de 7 px.** Con la escala del diseño, un puesto de dos cifras en una insignia de
  20 px mediría 5 y no se leería.
- **Ascuas y destellos, desde 34 px de ancho**, como pide 138b. La clasificación (20), el perfil (28) y
  las salas quedan por debajo: ahí se ven el barrido, el aura y el pulso. La cabecera de la guía sube
  a 48 para que se vean en algún sitio.
- **Los modos de mezcla del navegador no existen en WPF.** El brillo se hace con blanco
  semitransparente recortado con la silueta de la imagen.
- **Solo se mueven tu insignia y las tres primeras de cada clasificación**, a 30 fps, y nada con los
  efectos reducidos. Es la regla que ya había: una luz por fila congelaba los portátiles.
- **Fuera:** «Banner de platino», «Marco eléctrico» y «Cerco de rayos», que son efectos sobre el nombre
  del primero y no insignias.
