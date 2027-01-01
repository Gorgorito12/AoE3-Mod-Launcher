# La campana · launcher

## Lo que hay hoy (`0586b48`)

- `MainWindow.xaml`: `NotificationBellButton`, `NotificationBellRotate`, `NotificationBadge`, `NotificationCount`.
- `Styles/Buttons.xaml`: el estilo `NotificationBellButton` (también lo usa Amigos), `BarTileBadge`, `BarTileCount`.
- `MainWindow.xaml.cs`: `_notifications.ItemAdded` (~404), `RefreshNotificationBadge`, `ShakeTile` (también lo usa Amigos en `MainWindow.Social.cs`).
- `MainWindow.Social.cs`: `DressBarTile`.
- `MainWindow.Notifications.cs`: el panel, `NotificationHost` y `PlaceNotificationPanel`.
- `Services/NotificationView.cs`, `Services/NotificationPlacement.cs`, `Services/ToastRouting.cs`.

## 1. Cuándo vibra

La decisión va en una clase pura y con pruebas, por ejemplo `Services/BellReminder.cs`. No sabe de WPF ni de relojes: recibe la hora.

**Vibra solo si se cumple todo:**
- hay avisos sin leer de los que van en la campana (`NotificationView.Unread` > 0);
- no se abrió el panel desde que llegó el último;
- el panel está cerrado y el ratón no está encima del botón;
- la ventana está activa, visible y sin minimizar, y no hay una partida abierta (`_isGameRunning` o `MultiplayerView.IsGameRunning`);
- «No molestar» está apagado y los efectos no están reducidos.

**Los tiempos:**
- Al llegar un aviso, vibra en el momento y la cuenta empieza de cero.
- Después, cada **20 s**. Pasados **2 minutos** desde el último aviso, cada **60 s**.
- Si algo la tiene quieta, la cuenta se para. Al quitarse, sigue por donde iba.
- **Al volver a la ventana** (`Activated`) con avisos que llegaron mientras no estabas: una vez, al momento.
- **Al abrir el launcher** con avisos sin leer de antes: una vez, y sigue la cuenta normal.

Un solo `DispatcherTimer`, parado cuando no hay nada que contar. Nada de un reloj corriendo con la campana tranquila o la ventana en la bandeja.

## 2. Cómo vibra

Tres animaciones a la vez. Los valores son los de la 171b y la 171d, iguales.

**El dibujo**, `RotateTransform`, origen `0.5, 0.12`, 1000 ms, suavizado de entrada y salida:

| ms | 0 | 80 | 200 | 330 | 460 | 600 | 760 | 1000 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- |
| grados | 0 | −26 | 24 | −20 | 16 | −10 | 5 | 0 |

**El botón entero**, `TranslateTransform.X`, 620 ms, lineal:

| % | 0 | 10 | 20 | 30 | 40 | 50 | 60 | 72 | 84 | 100 |
| --- | --- | --- | --- | --- | --- | --- | --- | --- | --- | --- |
| px | 0 | −2 | 2 | −2 | 2 | −2 | 2 | −1 | 1 | 0 |

**El número**, `ScaleTransform` desde su centro, 700 ms: 1 → 1,28 (30 %) → 0,95 (60 %) → 1.

`FillBehavior.Stop` en las tres, como hoy. El temblor no puede mover a sus vecinos: es una transformación de dibujo, no de medida.

`ShakeTile` se queda como está para Amigos.

## 3. El globo

Cuelga de la campana y dice el último aviso. **Solo sale al llegar uno y al volver**, nunca en las repeticiones.

- Ancho 312, a 10 px debajo del botón y con el borde derecho 4 px más allá del suyo. Esquinas de 12, flecha de 12 apuntando al centro de la campana.
- Fondo `#1B2F4D`, borde `#6B8CBCF5`, sombra suave. Al pasar el ratón, `#223A5F`.
- Dentro: el icono de 32 (el mismo `IconFor` del panel), el título (13,5, seminegrita, blanco) y el texto (12,5, `#C3D2E5`), hasta dos líneas.
- Entra en 220 ms, desde 6 px más arriba. Dura **6 s**. Con el ratón encima no se quita; al salir, se va a los 2,5 s.
- Pulsarlo hace lo mismo que pulsar la fila del panel: marca leído y abre lo que toque.
- Si llega otro aviso, cambia el texto y vuelve a contar.
- Al volver con más de uno: «2 avisos nuevos / Llegaron mientras jugabas.», con el icono del launcher. Pulsarlo abre el panel.
- Una medalla nueva (`AchievementUnlocked`) vibra **sin globo**: ya tiene su propio aviso.
- No tapa los clics de lo que hay debajo, salvo donde está él, y no le quita el foco a nada.

Va dentro de la ventana, como el panel: un `Popup` transparente pierde ClearType. No uses `NotificationHost` tal cual, porque su velo se queda con los clics de toda la ventana. La posición puede salir de `NotificationPlacement`.

## 4. Con efectos reducidos

Vale lo de siempre: `RankBadge.ReducedEffects` o `SystemParameters.ClientAreaAnimation` apagado.

- Sin leer: fondo `#2F7FE0`, borde `#8CBCF5` y la luz de atrás más fuerte (`#D92F7FE0`). No depende de que se haya abierto: dura hasta leerlos.
- El globo sale igual, sin animación.

Es un estado nuevo del estilo (por ejemplo `Tag="news steady"`), para no pintar a mano.

## 5. El fallo

En `ItemAdded`, si `!NotificationView.BelongsInTheBell(item.Kind)`: ni vibra ni sale el globo. **El sonido de esos avisos no cambia.**

## 6. Textos

| Dónde | Español | Inglés |
| --- | --- | --- |
| Globo, varios | {0} avisos nuevos | {0} new notices |
| Globo, uno | {título del aviso} | {título del aviso} |
| Debajo, tras una partida, varios | Llegaron mientras jugabas. | They arrived while you were playing. |
| Debajo, si no jugabas, varios | Llegaron mientras no estabas. | They arrived while you were away. |

## 7. Pruebas

- `BellReminder`: llega → vibra; a los 20 s otra vez; tras 2 min, cada 60 s; abrir la calla; uno nuevo la despierta; jugando no; al volver, una vez.
- `MatchRated` y `RatingRefund` no la mueven, y su sonido sigue.
- `BarTileTests`: el estado de efectos reducidos.
- Un `--preview-dialog` para verlo sin esperar a un aviso real.
- `NotificationCenterTests` cuenta `ItemAdded` (`heard`): no cambies cuándo se lanza, sino qué hace la ventana con él.
