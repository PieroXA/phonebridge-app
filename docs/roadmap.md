# Hoja de ruta y criterios de aceptación

Una fase no empieza sin criterios escritos **y aprobados** por el usuario, y no se cierra hasta que la
tabla esté completa y el usuario confirme. Las fases 2–6 son **borradores**: se revisan y aprueban
antes de empezar.

## Visión del producto (nota del usuario, 2026-12-11; NO es alcance aprobado)

La app no será solo una bocina: al conectar el teléfono al PC se podrá usarlo también como **micrófono**,
**cámara** y otras funciones (quizá Bluetooth; sin decidir). Requisitos que se derivan:

- **Interfaz amigable** y pensada para crecer: cada función (bocina, micrófono, cámara…) debe poder añadirse
  sin rehacer la pantalla principal.
- La arquitectura debe admitir **varias funciones sobre una misma conexión** (hoy el protocolo transporta solo
  audio PC → teléfono). Eso afectará al protocolo y a las capas: se decide **preguntando** antes de implementar.
- Diseño propuesto y decisiones: [`docs/proposal-multifuncion.md`](proposal-multifuncion.md). Hasta que cada paso tenga criterios aprobados, el trabajo sigue la hoja de ruta de abajo (la bocina primero).

## Fase 1 — Auditoría y estabilización del MVP — ✅ completada (2026-12-11)

| # | Criterio | Cómo se verificó | Resultado |
|---|---|---|---|
| 1 | Desktop compila | `dotnet build` | ✅ (el original no compilaba) |
| 2 | Android compila y genera APK | `gradlew assembleDebug` | ✅ |
| 3 | Conversión a PCM16 48 kHz estéreo sin distorsión en los límites de bloque | pruebas (THD+N < 1 %, con control negativo del método original) | ✅ |
| 4 | Audio real de Windows llega por TCP, canales correctos, sin huecos | `probe selftest` (WASAPI real) | ✅ |
| 5 | Silencio y reanudación mantienen el flujo | `selftest` + pruebas de pipeline con captura simulada | ✅ |
| 6 | La fragmentación TCP no desalinea el audio | prueba con segmentos de 1–7 bytes | ✅ |
| 7 | Reconexión tras caída del servidor y enlace mudo | pruebas JVM + emulador (recuperación ≈ 6 s) | ✅ |
| 8 | Servidor estable (cliente lento, reemplazo, parada/reinicio) | pruebas de servidor | ✅ |
| 9 | El audio de Windows suena en un `AudioTrack` real | emulador API 35 + app WPF real (`dumpsys audio`: `started`) | ✅ |
| 10 | Rotar la pantalla no corta el audio | emulador: mismo `AudioTrack` tras 2 rotaciones | ✅ |
| 11 | Estabilidad | 90 s: 9120 paquetes, 0 perdidos, 0 underruns | ✅ |

**Pendiente de verificar (necesita hardware del usuario):** escucha real en un teléfono físico,
Wi-Fi real, latencia extremo a extremo medida, dispositivos de audio de más de 2 canales.

## Fase 1.5 — Migración a Clean + Hexagonal (cerrada 2026-12-11)

Objetivo: dividir el código en capas (`docs/architecture.md`) **sin cambiar el comportamiento**.

| # | Criterio | Evidencia | Estado |
|---|---|---|---|
| 1 | Las 50 pruebas anteriores siguen pasando, sin perder cobertura | las 35 de Windows y las 15 de Android existen adaptadas; hoy 41 + 30 = 71, verde (Android 3 corridas seguidas) | ✅ |
| 2 | Windows: `domain` y `application` no referencian NAudio, WPF ni `System.Net.Sockets` | `domain` no tiene referencias; `application` solo referencia `domain` (el compilador lo impone) | ✅ |
| 3 | Android: regla de dependencia comprobada y `AudioReceiver` no importa `java.net` | `DependencyRuleTest` (4 pruebas, con control negativo: una violación real en `application` la hizo fallar) | ✅ |
| 4 | Pipeline y receptor se prueban solo con fakes de puertos | `TransmissionPipelineTests`/`TransmissionServiceTests` (Windows) y `AudioReceiverTest` con `FakeConnector` (Android); los sockets reales quedan en `TcpAudioReceiverIntegrationTest` (infrastructure) | ✅ |
| 5 | `probe selftest` y el emulador dan el mismo resultado que en la Fase 1 | `selftest`: OK. Emulador API 35 (`-no-audio`): app instalada con la nueva raíz de composición, AudioTrack `started` (48 kHz estéreo), 0 perdidos / 0 saltados / 0 underruns, misma pista tras 2 rotaciones, servidor matado → «Reconectando… (sin datos)» y relanzado → recuperó en ≈3 s con 1 reconexión | ✅ |

Pendiente (no verificado): teléfono físico, Wi-Fi real y latencia extremo a extremo (igual que tras la Fase 1).

## Fase 2 — Optimización de audio (criterios aprobados 2026-12-11; RTT por ping/pong con protocolo v2)

Orden: **medir → adaptar → evaluar Opus**. No se pasa a la siguiente subfase sin cerrar la anterior.

### 2a. Instrumento de latencia

| # | Criterio | Cómo se verifica |
|---|---|---|
| 1 | El receptor muestra el RTT de red (mediana y p95) y los ms de audio acumulados en sus búferes | pruebas con conexión falsa que inyecta un retardo conocido (p. ej. 80 ms): el valor medido cae dentro de ±10 ms; control negativo: sin retardo no lo detecta |
| 2 | Una cifra de latencia estimada extremo a extremo (red/2 + búferes de Windows y Android) visible en la UI de Android y en `probe` | prueba + captura del emulador |
| 3 | El instrumento no altera el audio: 0 paquetes perdidos extra y mismo ritmo en `selftest` | `selftest` y pruebas de ambos lados |
| 4 | Medición real en teléfono físico por Wi-Fi (la hace el usuario con la APK) | informe con cifras; mientras no exista queda **no verificado** |

### 2b. Búfer adaptativo

| # | Criterio | Cómo se verifica |
|---|---|---|
| 5 | Con jitter simulado (ráfagas y huecos de 20–200 ms) no hay underruns y la latencia vuelve al objetivo tras cada ráfaga | pruebas con `FakeConnector` y perfiles de jitter |
| 6 | Sin acumulación de latencia ni cortes en 10 min continuos | prueba de resistencia en emulador (`serve`), cifras al final |
| 7 | El objetivo de latencia nunca baja del mínimo estable medido en el criterio 4 | decisión con datos del teléfono |

### 2c. Evaluación de Opus

| # | Criterio | Cómo se verifica |
|---|---|---|
| 8 | Informe comparativo PCM vs. Opus: ancho de banda, latencia añadida, CPU en Windows y Android, dependencias nuevas | medición; **la decisión de adoptarlo se pregunta** (dependencia nueva + cambio de protocolo) |

Decisión tomada: el RTT se mide con ping/pong (protocolo **v2**, formato aprobado y documentado en `docs/protocol.md`).

### Estado de la 2a (2026-12-11)

| # | Resultado | Evidencia | Estado |
|---|---|---|---|
| 1 | RTT (mediana y p95) y ms de búfer en `ReceiverStats` | `AudioReceiverTest`: retardo conocido → RTT exacto con reloj manual (80 → 80, 0 → 0, 150 → 150: control negativo), p95 ve lentos que la mediana oculta; prueba con socket real (RTT ≈30 ms en 25–400 ms) | ✅ |
| 2 | Latencia estimada visible en Android y `probe` | UI de Android (emulador): «Latencia estimada 176–223 ms · RTT 24–43 ms (p95 57–64) · Búfer 165–210 ms»; `probe rtt` en loopback: RTT 0,6–0,8 ms | ✅ (con la salvedad de abajo) |
| 3 | El instrumento no altera el audio | `selftest` OK tras la v2; 20 corridas alternadas de `probe rtt` (10 con pings, 10 sin): 0 huecos en todas; el servidor responde pings sin tocar el orden del audio ni las estadísticas (pruebas con control negativo) | ✅ (ver nota) |
| 4 | Medición en teléfono físico por Wi-Fi | — | ⏳ pendiente (la hace el usuario) |

Notas honestas:
- `selftest` (WASAPI real → TCP, con tono) se ejecutó tras la v2 con tu permiso: **RESULTADO: OK** (402 paquetes, 0 huecos, ×1.000 tiempo real, L=440 Hz / R=880 Hz sin intercambio, 962 enviados / 0 descartados).
- En 4 de ≈35 corridas de `probe rtt` hubo 1–4 huecos de secuencia, siempre justo después de compilar con la
  máquina ocupada (también 1 sin pings). Con la máquina en reposo: 0 de 26. Hipótesis (no demostrada): carga del PC.
- La fórmula «RTT/2 + búfer local» puede contar dos veces la espera del pong detrás del audio pendiente del
  socket, y supone un camino simétrico. **Definición de la métrica pendiente de decidir** con datos del teléfono.
- Hallazgo para la 2b: en el emulador el búfer local se mantiene en ≈165–210 ms (no crece), muy por encima del
  colchón de 40 ms: el AudioTrack opera casi lleno. Es la primera cifra real que justifica el búfer adaptativo.

### Estado de la 2b (2026-12-12) — implementada, **no cerrada**

| # | Resultado | Evidencia | Estado |
|---|---|---|---|
| 5 | Sin underruns con jitter simulado y la latencia vuelve al objetivo tras cada ráfaga | simulación en `LatencyTargetTest` (10 min simulados con baches de 50–200 ms: acotado a objetivo + margen + 1 paquete; control negativo: el receptor sin descarte acumula); pruebas del receptor y de integración con sockets reales | ✅ (en simulación y pruebas) |
| 6 | Sin acumulación de latencia ni cortes en 10 min continuos (emulador) | soak en emulador: suena, 0 saltados, 0 perdidos, latencia estimada ≈51 ms (antes 176–223 ms); **desde el minuto ≈1 los contadores de la app se congelan** (servidor sigue enviando, 0 descartes) | ❌ **sin cumplir** |
| 7 | El objetivo no baja del mínimo estable medido en teléfono | — | ⏳ pendiente (teléfono) |

Hallazgos:
- **Causa raíz corregida:** el `AudioTrack` no empieza a sonar hasta llenar su búfer (≈200 ms por defecto en el
  emulador). El descarte mantenía el total (60–80 ms) por debajo de ese nivel: se descartaba casi todo y no sonaba.
  Arreglo: `PcmSink.setBufferSizeMs`, con el tamaño igual al objetivo (≤ umbral de descarte), probado con un
  control negativo (`LatencyTargetTest`: un búfer fijo de 200 ms nunca arranca).
- **Sin diagnosticar:** el congelamiento tras ≈1 min. Datos: la app tiene su hilo vivo y sin excepciones, el socket
  del emulador sin bytes en cola, el servidor sigue enviando sin descartar, el `AudioTrack` activo pero vacío, y el
  emulador va a ≈4 fps con la máquina cargada. Hipótesis (no demostradas): saturación del emulador/`adb reverse`
  o un bloqueo en la app. Siguiente paso propuesto: repetir el soak con la máquina en reposo y registrando los logs.
- Pendiente de decidir con datos: el goteo tras un corte («diente de sierra» del objetivo) y qué hacer si el
  reproductor deja de consumir (hoy no hay vigilante).

## Fase 3 — Conectividad (borrador)

Descubrimiento automático, gestión de conexiones, reconexión robusta, USB y Wi-Fi estables.
Se revisa si la conexión necesita una máquina de estados explícita.

## Fase 4 — Android: servicio foreground (borrador)

Servicio foreground, notificación con botón de parar, reproducción con pantalla apagada,
volumen y estado. Criterio clave: el audio sigue con la pantalla apagada ≥ 30 min.

## Fase 5 — Windows: interfaz (borrador)

Bandeja del sistema, ViewModel/MVVM completo, estadísticas, configuración persistente,
volumen de transmisión, calidad configurable.

## Fase 6 — Versión estable (borrador)

Pruebas de rendimiento y compatibilidad, APK firmado, instalador EXE, documentación de instalación.
