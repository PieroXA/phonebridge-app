# Android — Compose y Material 3

Todo esto vive en `presentation` (`docs/architecture.md`). Los composables **no importan** adaptadores
(`AudioTrack`, `Socket`): reciben estado y lambdas. Sin Hilt, sin módulos por función, sin
colecciones persistentes: **un módulo Gradle, cableado a mano**.

## Accesibilidad (CRÍTICO)

### a11y-contrast — contraste mínimo
Texto normal ≥ 4,5:1 (grande ≥ 3:1); iconos y bordes que significan algo ≥ 3:1. Medir en claro **y** oscuro.
- Do: `MaterialTheme.colorScheme.onSurface` sobre `surface`; `onSurfaceVariant` para texto secundario.
- Don't: gris claro sobre gris (`Color(0xFF999999)` sobre `0xFFEEEEEE`) ni bajar `alpha` del texto para "atenuarlo".

### a11y-labels — todo control tiene nombre
```kotlin
IconButton(onClick = onStop) {
    Icon(Icons.Filled.Stop, contentDescription = stringResource(R.string.stop_listening))
}
Icon(Icons.Filled.Wifi, contentDescription = null) // decorativo: ya hay texto al lado
```
- Do: `contentDescription` en iconos que actúan o informan solos; `null` si son decorativos; `Modifier.semantics(mergeDescendants = true)` para que una tarjeta se lea como un bloque.
- Don't: icono sin descripción dentro de un botón; descripciones tipo "icono" o "botón".
- Estado que cambia (conectado, reconectando): `Modifier.semantics { liveRegion = LiveRegionMode.Polite }` en el texto de estado, sin mover el foco.

### a11y-not-color-only — el color nunca es el único aviso
- Do: estado "error" = color de error + icono + texto ("No se pudo conectar").
- Don't: punto verde/rojo sin texto.

### a11y-text-scale — texto escalable
- Do: tamaños en `sp` por `MaterialTheme.typography`; contenedores que crecen (`heightIn(min=…)`, sin alto fijo); probar con fuente al 200 %.
- Don't: `Modifier.height(40.dp)` sobre un texto; `maxLines = 1` en mensajes de error.

## Interacción (CRÍTICO)

### touch-target — 48 dp mínimo
- Do: usar componentes M3 (ya cumplen) o `Modifier.minimumInteractiveComponentSize()` si el icono es pequeño.
- Don't: `Modifier.size(24.dp).clickable { }` sin ampliar el área.

### touch-spacing — separación entre objetivos
- Do: ≥ 8 dp entre botones/controles tocables (`Arrangement.spacedBy(8.dp)`).
- Don't: dos botones pegados; un botón destructivo junto al primario.

### state-feedback — todo lo tocable responde
- Do: `Button`, `Switch`, `Slider` de M3 (ripple y estados incluidos); para tarjetas, `Card(onClick = …)` o `Modifier.clickable(role = Role.Button, onClickLabel = …)`.
- Don't: `Modifier.clickable(indication = null, …)` sin otra señal visual; cambiar el tamaño al pulsar (mueve el contenido).

### state-disabled — desactivado se ve y se entiende
- Do: `enabled = false` (M3 baja el énfasis solo) **y** decir por qué cerca: "Indica la IP del PC para conectar".
- Don't: botón que parece activo y no hace nada; ocultar el control sin explicar.

### state-loading — esperas con señal
- Do: mientras conecta, indicador + texto ("Conectando con el PC…") y botón de cancelar; desactivar la acción que se repetiría.
- Don't: pantalla congelada o spinner sin texto; permitir doble toque en "Conectar".

## Layout (ALTO)

### layout-scale — escala de espaciado 4/8
Tokens en un solo sitio (`presentation/theme/Spacing.kt`):
```kotlin
object Spacing { val xs = 4.dp; val s = 8.dp; val m = 16.dp; val l = 24.dp; val xl = 32.dp }
```
- Do: `padding(Spacing.m)`, `spacedBy(Spacing.s)`.
- Don't: `padding(13.dp)`, `padding(15.dp)`: valores sueltos sin ritmo.

### layout-adaptive — pantalla pequeña, grande y horizontal
- Do: contenido scrollable (`verticalScroll`) en pantallas con mucho contenido; limitar el ancho en tabletas (`Modifier.widthIn(max = 600.dp)` centrado); probar en horizontal.
- Don't: columnas con alto fijo que recortan; scroll dentro de scroll; `LazyColumn` dentro de `Column` con scroll.
- Ventanas adaptativas con `WindowSizeClass`: requiere preguntar: dependencia nueva (`material3-window-size-class`).

### layout-no-fixed-size — sin tamaños fijos en contenido
- Do: `fillMaxWidth()`, `weight(1f)`, `Modifier` para ajustar en vez de envolver en `Box` extra.
- Don't: `width(360.dp)` en la pantalla principal; `Box` solo para dar padding.

### layout-insets — barras del sistema
- Do: `Scaffold` y aplicar su `paddingValues`; con `enableEdgeToEdge()` el contenido respeta `WindowInsets.safeDrawing`.
- Don't: botones bajo la barra de gestos o el notch; teclado tapando el campo de IP (`imePadding()`).

## Tipografía y color (MEDIO)

### type-roles — roles de M3
- Do: `MaterialTheme.typography.titleLarge / bodyMedium / labelLarge`; negrita solo para jerarquía.
- Don't: `fontSize = 17.sp` suelto; más de 4–5 tamaños distintos por pantalla.

### color-tokens — colores del tema, no hex
```kotlin
Text(text, color = MaterialTheme.colorScheme.onSurfaceVariant)
Surface(color = MaterialTheme.colorScheme.surfaceContainer) { … }
```
- Do: roles semánticos (`primary`, `error`, `surface`, `onSurface`…); definir un color extra de "éxito/conectado" **una vez** en el tema.
- Don't: `Color(0xFFF29D35)` dentro de un composable.
- Elegir paleta de marca o color dinámico (Android 12+, `dynamicColorScheme`) es una **decisión**: se pregunta.

### color-dark — claro y oscuro diseñados juntos
- Do: `isSystemInDarkTheme()` en el tema; `@Preview` en ambos; comprobar contraste por separado en cada modo.
- Don't: invertir colores; definir estados (pulsado, error) solo para un modo.

### icon-vector — iconos vectoriales y coherentes
- Do: `Icons.Filled`/`Icons.Outlined` de Material (un solo estilo por nivel), tamaño 24 dp por defecto. Un paquete extendido de iconos es **requiere preguntar: dependencia nueva**.
- Don't: emojis como iconos de navegación o de estado; PNG que se ven borrosos.

## Movimiento (MEDIO)

### motion-purpose / motion-nonblocking
- Do: animar para explicar un cambio (`AnimatedVisibility`, `animateColorAsState`), 150–300 ms, interrumpible.
- Don't: animaciones decorativas en bucle; bloquear la entrada durante una transición.

### motion-reduced — respetar "quitar animaciones"
```kotlin
@Composable fun rememberAnimationsEnabled(): Boolean {
    val resolver = LocalContext.current.contentResolver
    return remember { Settings.Global.getFloat(resolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) != 0f }
}
```
- Do: si es `false`, cambios de estado inmediatos (`snap()`), sin parpadeos ni pulsos.

## Estructura de la UI (MEDIO)

### ui-stateless — composables sin lógica
```kotlin
@Composable fun StatusCard(state: StatusUiState, onPrimary: () -> Unit, modifier: Modifier = Modifier)
```
- Do: estado hacia abajo, eventos hacia arriba; `modifier` como primer parámetro opcional; componentes pequeños.
- Don't: llamar a casos de uso o adaptadores desde un composable; `remember` para estado de negocio.

### ui-state-model — un estado de UI explícito
- Do: `sealed interface`/`data class` de UI construido en el ViewModel a partir de `ReceiverStats` (dominio); exponer `StateFlow` de solo lectura (`asStateFlow()`); el texto de cada estado se decide aquí o en `stringResource`.
- Don't: varios `Boolean` sueltos (`isLoading`, `isError`…) que permiten combinaciones imposibles; mostrar `ConnectionState.name` al usuario.
- `collectAsStateWithLifecycle` es mejor que `collectAsState`, pero **requiere preguntar: dependencia nueva** (`lifecycle-runtime-compose`; hoy se usa `collectAsState`).

### ui-text-es — texto de UI en español, en recursos
- Do: `stringResource(R.string.…)` en `res/values/strings.xml`; identificadores en inglés (`R.string.connect_to_pc`), valores en español.
- Don't: cadenas literales dentro de composables; mensajes técnicos ("SocketTimeoutException") al usuario.

### ui-preview — una vista previa por estado
- Do: `@Preview` para normal, cargando, error, vacío y oscuro; datos falsos pasados como parámetros.
- Don't: previews que construyen el ViewModel real o abren sockets.

## Navegación

Con pocas pantallas basta un estado de pantalla en el ViewModel y `BackHandler` (ya disponible vía
`activity-compose`). `navigation-compose` es **requiere preguntar: dependencia nueva**; se evalúa al
tener 3 o más destinos (ver `shell-nav-limit`). El botón Atrás siempre vuelve a la pantalla anterior
y nunca reinicia la pila.
