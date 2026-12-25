# 2 · El scroll del perfil, y el de Matches

Capturas: `2-scroll` y `2-matches`. En el prototipo, la 157b y la 157f.

## Por qué

Las medallas de Wars of Liberty miden unas doce pantallas. Hoy cuesta moverse:

| | Perfil (`ProfileScroll`) | Matches (`MatchesScroll`) |
| --- | --- | --- |
| La rueda | 48 px por muesca, lo que trae WPF: unas 130 para llegar al final | Igual |
| Clic en la barra | No llega: la barra mide 6 y está pegada al borde, debajo de los 6 px con los que Windows cambia el tamaño de la ventana (`ResizeBorderThickness`) | No hace nada: la plantilla `MpOverlayScrollBar` solo tiene el tirador |
| Volver arriba | No hay | El botón «↑», a más de una pantalla del principio |

Jeison pidió que el perfil funcione como Matches, **sin un diseño nuevo**. Se lleva al perfil la barra de Matches y su botón «↑», y se arreglan la rueda y el clic **en los dos sitios** para que sean iguales. El botón cambia de color y de tamaño en los dos, porque casi no se notaba.

## La barra

Estos tres estilos, `MpOverlayScrollBar`, `MpOverlayScrollViewer` y `MpMatchesTopButton`, están en los recursos de `MultiplayerTab.xaml`, y `ProfileWindow` no los ve. Pasan a `Styles/Controls.xaml` con el mismo nombre.

**Lo que se ve no cambia:** un tirador de 4 de ancho, esquinas de 2, `MpListScrollThumb`. **Lo que crece es la zona donde se puede pulsar:**

- **`MpOverlayScrollBar`** pasa de 4 a 8 de ancho y pierde su margen derecho de 2. El tirador queda con 2 a cada lado: en los mismos píxeles que hoy. Los 8 son el hueco que las listas ya le dejan, así que no tapa nada.
- **En el perfil**, una variante para páginas, `MpPageScrollViewer`: la barra va encima del margen de la página, a 5 del lado derecho, con 14 de ancho y el tirador en el centro, y 4 libres arriba y abajo. Así empieza justo donde acaba el borde que cambia el tamaño. El margen más estrecho de la página es de 20, y no toca ninguna tarjeta.

La plantilla es una sola para las dos; solo cambian el ancho y el relleno.

- La raíz de la plantilla necesita `Background="Transparent"`: sin fondo, los clics la atraviesan.
- El tirador nunca mide menos de 30. En WPF sale de la mitad de `SystemParameters.VerticalScrollBarButtonHeightKey`, que se puede cambiar en los recursos del `Track`. Compruébalo con una prueba.
- Con `MpPageScrollViewer` la página ya mide todo el ancho, y el ajuste de margen del constructor de `ProfileWindow` sobra. Quítalo solo si la página sigue midiendo lo mismo con barra y sin ella.

**No quites ni achiques el borde de 6 de la ventana**, ni le pongas `IsHitTestVisibleInChrome` a la barra: la ventana dejaría de poder agrandarse por ese lado.

## Clic y arrastre

- **Un clic fuera del tirador lleva directo a ese punto**, con el tirador centrado en el ratón. No avanza página a página. `Track.ValueFromPoint` ya da ese valor.
- Sin soltar, se sigue arrastrando desde ahí.
- Un clic sobre el tirador lo agarra donde está, sin salto.

Va en el estilo de la barra, así que lo ganan también las otras listas que la usan: Salas, el historial y los destacados de Ranking. Es a propósito. La rueda de esas tres no cambia.

## La rueda

**120 px por muesca con el ajuste normal de Windows**, en `ProfileScroll` y en `MatchesScroll`:

- Paso = `SystemParameters.WheelScrollLines` × 40. Con 3 líneas, 120. Si Windows dice «una pantalla», el alto visible. Si dice 0, no se mueve.
- Se multiplica por `e.Delta / 120`. Un panel táctil manda valores pequeños y hoy WPF baja 48 con cada uno: así va suave.
- Sin animación.

`ScrollViewer` marca la rueda como atendida antes de que llegue a nadie más, por eso hay que escuchar `PreviewMouseWheel`. **No se hace cargo** si:

- está pulsado Ctrl;
- el ratón está sobre otra lista de dentro que todavía puede moverse hacia ese lado;
- hay un menú o un desplegable abierto y el ratón está sobre él.

El cuadro de Torneos usa la rueda para acercar y alejar. No se toca.

## Dónde va el código

Un solo sitio, por ejemplo `Controls/PageScroll.cs`, con propiedades adjuntas: una para la rueda, en los dos `ScrollViewer`, y otra para el clic, en el estilo de la barra. Las cuentas, en funciones puras: el nuevo desplazamiento según delta, líneas, alto visible y final; y si se ve «↑».

## El botón «↑»

**Es uno solo para el perfil y para Matches**, con el mismo estilo, tamaño y lugar. El de hoy, 34 y del color del fondo, casi no se nota: cambia en los dos sitios. Compara la 157b con la 157f.

`MpMatchesTopButton` queda así:

- Un círculo azul entero de 40, `MpAction` (`#2F7FE0`), con un aro de 3 alrededor del color de la página, `MpAppBg`. En total, 46 × 46. El aro lo separa de las tarjetas que tiene debajo, sin sombra ni `Effect`.
- La flecha, blanca y como trazo: 2,2 de grueso, puntas redondas, en una caja de 17. Dibujo sobre 13 × 13: `M6.5,12 V1.5 M2,6 L6.5,1.5 L11,6`.
- Con el ratón encima, el azul pasa a `#4A93EE`. El aro no cambia.
- El radio es la mitad exacta del lado, como dice hoy el comentario del estilo.

**Dónde va:** a 16 del borde derecho del contenido y a 16 de abajo, contando el aro. En Matches son los márgenes que ya tiene. En el perfil, `ProfileLayout.Side` + 16 desde el borde de la ventana: 40, o 36 con una columna.

En `ProfileWindow.xaml` va en la misma fila que `ProfileScroll`, después de él y **antes** de `ProfilePopupHost`, para que «Personalizar» lo tape.

- Sale cuando has bajado **más de una pantalla** (`VerticalOffset > ViewportHeight`), la misma regla de `UpdateMatchesTopButton`. Que la función sea una para los dos.
- Lleva arriba de golpe.
- Texto y nombre accesible: `MpMatchesBackToTop`, que ya existe. Se ponen en `ApplyStrings`, para que cambien con el idioma.

Vale para **todas las pestañas del perfil**. En las cortas, como el Resumen, no llega a salir.

## Pruebas

- Una muesca mueve 120 con 3 líneas, 40 con 1, una pantalla con «una pantalla» y nada con 0. Delta de 30: un cuarto. Nunca pasa del principio ni del final.
- Con el ratón sobre una lista de dentro que aún se mueve, la página no se mueve; cuando esa lista llega al final, sí.
- Un clic a media barra deja la página a la mitad. Un clic arriba del todo, al principio.
- «↑» no se ve al abrir, sale al bajar más de una pantalla y al pulsarlo vuelve a cero. `TheArrowAppearsDownTheListAndAFilterChangeGoesBackToTheTop` ya lo prueba en Matches: haz el mismo para el perfil.
- En Matches, saltar al final con la barra sigue pidiendo la página siguiente una sola vez.
- El tirador de Salas y de Ranking queda en los mismos píxeles.
- El botón del perfil y el de Matches usan el mismo estilo y miden lo mismo.
- Al final de la lista de Matches, el botón no tapa la última partida.

**A mano, con la ventana sin maximizar:** el borde derecho sigue agrandando la ventana, y al lado se agarra la barra. A 100 %, 125 % y 150 %. Arrastra de punta a punta en Wars of Liberty: si se traba, dímelo con los tiempos antes de tocar cómo se dibujan las medallas.
