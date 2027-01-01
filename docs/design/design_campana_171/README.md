# 171 · La campana se nota

La campana de la barra insiste cuando hay avisos sin ver, y dice qué llegó. Es solo del launcher: no toca el servidor.

Escrito leyendo el launcher en `0586b48`. Parte del diseño 164 (el botón azul con el número en rojo), que ya está hecho.

**La opción elegida es la 171d.** Las 171b y 171c del prototipo no se hacen.

## Por qué

- Hoy solo se mueve el dibujo, que mide 14 px, durante 0,8 s y una sola vez (`ShakeTile`). Si estabas jugando, te lo perdiste.
- Con el launcher delante no sale ningún globo de Windows (`ToastRouting.ShouldShowBalloon`), así que nada dice qué llegó hasta abrir la campana.
- **Un fallo:** `ItemAdded` mueve la campana por cualquier aviso, también por `MatchRated` y `RatingRefund`, que no salen dentro (`NotificationView.BelongsInTheBell`). La abres y no hay nada nuevo.

## Qué cambia

| Momento | Hoy | Queda |
| --- | --- | --- |
| Llega un aviso | Se mueve el dibujo | Tiembla el botón entero y un globo dice qué llegó durante 6 s |
| No la abres | Nada | Vibra cada 20 s. A los 2 minutos, cada minuto |
| La abres | — | Deja de insistir, aunque queden sin leer. Sigue azul y con el número |
| Vuelves de una partida | Nada | Vibra una vez y dice cuántos llegaron |
| Efectos reducidos | — | No se mueve: el botón se pone de azul lleno. El globo sale igual, sin animación |
| «No molestar» | — | Azul y con el número. Ni se mueve ni sale el globo |

El botón de Amigos **no cambia**.

## Los archivos

| Archivo | Qué es |
| --- | --- |
| `specs/launcher.md` | Medidas, tiempos, reglas y textos |
| `PROMPT.md` | El texto para pegar en Claude Code |
| `La campana.dc.html` | Prototipo. 171e tiene los tiempos de verdad |
| `capturas/` | Cada momento |
