# Interfaz amigable y extensible (ambos lados)

Principios comunes a Android y Windows. Parten de las reglas de UX de la fuente (estados,
divulgación progresiva, una acción primaria, errores con salida) aplicadas a este producto: una
bocina hoy, más funciones mañana (micrófono, cámara…). Las reglas de plataforma están en
`compose.md` y `wpf.md`.

## Comunicación con el usuario (ALTO)

### fb-status-plain — el estado se dice en español llano
Una frase que responde "¿funciona?": qué pasa y, si hace falta, qué hacer.
- Do: "Conectado al PC. Sonando.", "Buscando el PC…", "Se perdió la conexión. Reintentando (2 de 5)…".
- Don't: "RECONNECTING", "SocketTimeoutException", "Estado: 3".
- Los estados del dominio (`ConnectionState`) se **traducen** a texto en presentación, nunca se muestran tal cual.

### fb-error-next-step — todo error ofrece una salida
Causa en palabras simples + una acción concreta (reintentar, revisar, abrir ajustes).
- Do: "No se encontró el PC. Comprueba que ambos estén en la misma red Wi-Fi. [Reintentar]".
- Don't: "Error de conexión." sin más; mensajes que desaparecen solos si el usuario debe actuar.
- Los errores críticos permanecen hasta resolverse o descartarse; solo las confirmaciones leves se autodescartan (3–5 s).

### fb-empty-state — "todavía no hay nada" también se diseña
- Do: pantalla sin PC configurado → explicación breve + botón primario ("Añadir mi PC").
- Don't: lista o pantalla en blanco; ceros sin contexto.

### fb-confirm-destructive — confirmar lo difícil de revertir
- Do: confirmar o permitir **deshacer** antes de borrar ajustes guardados; acción destructiva separada visualmente de la primaria.
- Don't: confirmar acciones triviales (iniciar/parar transmisión); poner "Borrar" junto a "Conectar".

### fb-disclosure-stats — lo técnico, a un toque de distancia
RTT, tamaño de búfer, paquetes perdidos, *underruns*, reconexiones: útiles para diagnosticar, ruido para casi todos.
- Do: vista principal con **estado + una acción**; las estadísticas dentro de un panel plegable "Detalles técnicos" (cerrado por defecto) o una pantalla aparte; etiquetas con unidad ("Latencia: 42 ms").
- Don't: mostrar todos los contadores en la pantalla de inicio; abreviaturas sin explicar.
- Excepción útil: un único indicador resumido ("Buena conexión / Inestable") con color **y** texto.

## Estructura extensible (ALTO)

### shell-home — el inicio es un contenedor, no una función
La pantalla de inicio muestra un **resumen por función** (tarjetas) y estado global (conectado al PC o no).
Nada del inicio asume que existe solo la bocina.
- Do: inicio = título + estado de conexión + lista de funciones disponibles.
- Don't: poner los controles de volumen de la bocina directamente en el inicio.

### shell-feature-card — una función = una tarjeta + una pantalla
Cada función aporta: **nombre, icono, resumen de estado, acción primaria y pantalla de detalle**. Sus
textos, estado y controles no se mezclan con los de otra función.
```kotlin
// Android (presentation): datos de la tarjeta; sin lógica de la función.
data class FeatureCardUi(val id: FeatureId, @StringRes val title: Int, val icon: ImageVector,
                         val statusText: String, val primaryLabel: String, val enabled: Boolean)
```
```csharp
// Windows (app): mismo concepto como valor inmutable que el ViewModel del inicio expone en una lista.
public sealed record FeatureCard(string Id, string Title, string StatusText, string PrimaryLabel, bool IsEnabled);
```
- Do: una lista de tarjetas (`LazyColumn`/`ItemsControl` con `DataTemplate`); la tarjeta se arma a partir del estado de su función.
- Don't: un `if` por función dentro del inicio; copiar y pegar una tarjeta por función.

### shell-add-feature — añadir una función no toca el inicio
Para añadir micrófono o cámara debe bastar con: (1) su caso de uso y puertos (`application`), (2) su
ViewModel y pantalla de detalle, (3) **una entrada** en la lista de funciones de la raíz de composición.
- Do: la raíz de composición arma la lista (`MainActivity`/`App`) cableada a mano.
- Don't: contenedor de DI, registro por reflexión ni "motor de plugins": no hay complejidad que lo justifique hoy (`docs/architecture.md`, "Qué NO hacemos").
- Hoy solo existe una función. **No se crea** la lista ni la tarjeta hasta que un cambio aprobado lo pida; se diseña el inicio pensando en ellas.

### shell-one-primary — una acción primaria por pantalla
- Do: un botón relleno/destacado por pantalla ("Iniciar transmisión"); el resto, secundario o texto.
- Don't: dos botones del mismo peso compitiendo; la acción primaria cambia de sitio entre estados (cambia su etiqueta, no su lugar).

### shell-nav-limit — navegación simple y predecible
- Do: hasta 3–4 destinos de primer nivel (inicio, funciones, ajustes); con más, ajustes/ayuda en un menú secundario; Atrás siempre vuelve a la pantalla anterior.
- Don't: mezclar pestañas, menú lateral y barra inferior en el mismo nivel; reiniciar la pila sin avisar.
- Android: barra inferior (≤ 5 elementos con icono **y** texto). Windows: panel lateral o cabecera simple. Una biblioteca de navegación es **requiere preguntar: dependencia nueva**.

## Coherencia entre plataformas

- Mismos nombres de estado y mismos textos en ambos lados (el usuario ve "Transmitiendo" en el PC y "Sonando" en el móvil; se decide un vocabulario y se mantiene).
- Cada plataforma usa sus convenciones (Material 3 en Android, controles y teclado de Windows en WPF); no se copia la forma de una en la otra.
- Los textos nuevos se escriben en español y se revisan juntos cuando cambia un estado compartido (protocolo: `docs/protocol.md`).

## Qué NO hacemos (a propósito)

Sin sistema de diseño exhaustivo, sin catálogo de estilos ni generación de paletas automática, sin
plantillas de página web (*landing*), sin gráficos hasta que exista un dato que graficar. Elegir
identidad visual (paleta, tipografía de marca, estilo) es una **decisión**: se pregunta.
