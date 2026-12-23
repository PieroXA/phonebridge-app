# PROPUESTA: app multifunción (bocina, micrófono, cámara…)

**Estado: decisiones de protocolo y orden tomadas el 2026-12-11 (ver sección 7); el resto sigue como propuesta.** Nada de esto está implementado. Nace de la
visión del usuario (2026-12-11): al conectar el teléfono al PC se podrá usar también como micrófono,
cámara y otras cosas (quizá Bluetooth), con una interfaz amigable que admita más funciones.

## 1. Qué cambia respecto a hoy

| Hoy | Con la visión |
|---|---|
| Una función: audio PC → teléfono | Varias: bocina (PC→tel), micrófono (tel→PC), cámara (tel→PC), …|
| Una conexión TCP con un solo tipo de trama | Hay que identificar de qué función es cada flujo |
| Una pantalla con IP, puerto y botón | Pantalla principal con una tarjeta por función, estado claro y un botón por función |
| Windows: ventana simple | Windows: bandeja + panel por función (Fase 5) |

## 2. Lo que NO sabemos aún (hay que investigar antes de prometer)

Estas son las partes de riesgo. Se proponen **estudios cortos (spikes)** antes de decidir el alcance:

1. **Micrófono en Windows.** Para que Windows vea al teléfono como un micrófono hace falta un dispositivo
   de audio virtual. Windows no ofrece una API en modo usuario para crearlo: habría que (a) depender de un
   driver de terceros ya instalado (p. ej. un cable de audio virtual) o (b) escribir y firmar un driver propio
   (costoso). **No sabemos cuál es viable para este proyecto.**
2. **Cámara en Windows.** Windows 11 tiene una API de cámara virtual en modo usuario; hay que comprobar con una
   prueba mínima que funciona con apps reales (Teams, OBS, navegador) y qué versiones de Windows cubre.
3. **Bluetooth.** No está claro qué se quiere (¿audio por Bluetooth en lugar de Wi-Fi/USB?, ¿emparejar el
   teléfono como altavoz/auricular?). Cada caso es muy distinto. Se pregunta cuál antes de investigar.
4. **Vídeo**: códec (H.264 por hardware en Android), ancho de banda y latencia: otro estudio aparte.

## 3. Propuesta de protocolo (decisión pendiente)

Todas las opciones mantienen la bocina actual funcionando.

| Opción | Cómo | A favor | En contra |
|---|---|---|---|
| **A. Una conexión, tramas multiplexadas** | La cabecera gana un identificador de canal; audio, vídeo y control comparten el TCP | Una sola conexión y un solo estado de reconexión | Un vídeo pesado retrasa el audio (bloqueo de cabeza de línea); cambia el formato de todas las tramas (v3) |
| **B. Una conexión por función** (recomendada) | Mismo puerto; el saludo de cada conexión declara su función (`speaker`, `mic`, `camera`, `control`). La bocina v2 actual es la función `speaker` sin cambios | Cada flujo está aislado: el vídeo no retrasa el audio; una función caída no tira a las demás; se añaden funciones sin tocar las existentes | Más conexiones; cada una necesita su reconexión (se resuelve con un gestor de sesión común) |
| **C. Control TCP + datos UDP** | TCP solo para sesión y control; audio/vídeo por UDP | Menor latencia | UDP exige manejar pérdidas, orden y cortafuegos: gran complejidad, descartable por ahora (`core-yagni`) |

**Recomendación: B**, con una conexión extra de **control** (capacidades del teléfono y del PC, qué funciones
están activas, ping/pong de latencia) que además alimenta la pantalla principal. Es compatible hacia atrás
(el saludo actual v2 sigue valiendo para `speaker`) y encaja con Clean + Hexagonal: cada función es un caso
de uso con sus puertos.

## 4. Propuesta de arquitectura

- **Concepto «función» (feature):** identificador + estado (apagada, conectando, activa, error) + sus propios
  casos de uso y puertos. `speaker` es la primera; `mic` y `camera` se añaden como paquetes nuevos, sin tocar las existentes.
- **Gestor de sesión** (capa application, ambos lados): sabe qué funciones están activas, las reconecta y expone
  un estado global a la interfaz. Hoy esa lógica vive dentro de `AudioReceiver`; se extraería cuando llegue la segunda función, no antes.
- **Android — interfaz:** una pantalla principal con **tarjetas por función** (estado en palabras sencillas,
  un interruptor por función), estadísticas técnicas (RTT, búfer) ocultas bajo «Detalles», y estados de error con
  el siguiente paso. Se construye con la skill `ui-ux-guidelines` (adaptada de ui-ux-pro-max, en preparación).
- **Windows — interfaz:** bandeja del sistema + panel con la misma lista de funciones (Fase 5, con MVVM).
- **Android: servicio foreground** (Fase 4) pasa a ser el dueño de las funciones activas: sin él, ni micrófono ni cámara siguen con la pantalla apagada.

## 5. Orden propuesto (la bocina sigue primero)

| Paso | Contenido | Por qué en este orden |
|---|---|---|
| 1 | **Terminar la Fase 2** (búfer adaptativo, medición en teléfono real, Opus) con la bocina | La bocina es lo único que ya existe y se puede medir |
| 2 | **Spikes de viabilidad** (micrófono virtual, cámara virtual) en `desktop/tools/` | Determinan qué funciones son posibles antes de diseñarlas |
| 3 | **Protocolo multifunción + gestor de sesión + pantalla principal con tarjetas** (con solo la bocina dentro) | Deja el esqueleto extensible; no se añaden funciones aún |
| 4 | Servicio foreground (Fase 4 actual) sobre ese esqueleto | Evita hacerlo dos veces |
| 5 | Micrófono, luego cámara (cada una con sus criterios aprobados) | Según el resultado de los spikes |

Cada paso necesita criterios de aceptación **escritos y aprobados** antes de empezar (`docs/workflow.md`).

## 6. Decisiones que se piden

1. Opción de protocolo (A / B / C).
2. Si se hacen los spikes de viabilidad **antes** de seguir con la Fase 2.
3. Qué significa «Bluetooth» para el usuario (ver 2.3).
4. Orden de los pasos (sección 5).

## 7. Decisiones tomadas (2026-12-11)

| Decisión | Respuesta |
|---|---|
| Protocolo | **B: una conexión por función** (mismo puerto; el saludo declara la función; `speaker` v2 actual sin cambios; conexión `control` para capacidades y latencia). Los detalles del formato se aprueban aparte, al implementar (cambio de protocolo = pregunta) |
| Orden | **Terminar la Fase 2 con la bocina y después los estudios de viabilidad** (micrófono y cámara virtuales en Windows) |
| Bluetooth | **Sin definir**: queda anotado como idea; no se investiga hasta que el usuario lo precise |
| Pasos de la sección 5 | Sin cambios; cada paso necesita criterios escritos y aprobados antes de empezar |
