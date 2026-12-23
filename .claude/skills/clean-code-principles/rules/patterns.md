# Patrones de diseño (ALTO)

Un patrón es una solución a un problema que **ya tienes**. Si no puedes nombrar el problema
concreto, no uses el patrón. Cada patrón indica dónde se usa aquí y cuándo no.

## pattern-adapter — traducir una API externa a nuestro puerto

**Uso:** `WasapiCaptureSource` (NAudio → `ICaptureSource`), `AudioTrackSink` (`AudioTrack` → `PcmSink`),
`TcpPacketServer`, `LocalNetworkInfo`. Toda traducción de tipos de plataforma ocurre aquí.
**No:** lógica de negocio dentro del adaptador. Si el adaptador decide políticas (reintentos, descartes
de calidad), esa política pertenece a `application`.

## pattern-factory — crear objetos cuando el caso de uso decide cuándo y cuántos

**Uso:** `IPcmConverterFactory` (un conversor por formato de dispositivo), `Func<ICaptureSource>`
(una captura nueva en cada reinicio). **No:** fábricas para objetos que se crean una vez en la raíz de composición.

## pattern-facade-usecase — un punto de entrada simple para la UI

**Uso:** `TransmissionService` (iniciar/parar/estadísticas) oculta pipeline + transporte. La UI no
conoce el pipeline. **No:** convertirlo en un cajón de sastre; un caso de uso nuevo es una clase nueva.

## pattern-observer — eventos para notificar hacia fuera

**Uso:** `Status`, `ClientChanged`, `StateFlow<ReceiverStats>`. El emisor no conoce a los suscriptores.
**Reglas:** los eventos pueden llegar de cualquier hilo (la UI los reenvía con `Dispatcher.BeginInvoke`);
nunca se invocan bajo lock (`rt-locks`); los suscriptores no bloquean.
En Kotlin se prefiere `StateFlow` para **estado** y `SharedFlow`/callback para **eventos puntuales**.

## pattern-state — estados explícitos en lugar de banderas sueltas

**Uso:** `ConnectionState` (IDLE → CONNECTING → PLAYING → RECONNECTING). Un enum/sealed class con
transiciones centralizadas vence a tres booleanos que pueden contradecirse.
**Cuándo evolucionar:** si las transiciones crecen (Fase 3: descubrimiento, varios dispositivos) se
evalúa una máquina de estados explícita con eventos — **se pregunta antes** (es una decisión de arquitectura).

## pattern-strategy — intercambiar un algoritmo detrás de una interfaz

**Candidato (no implementado):** política de búfer (fijo vs. adaptativo, Fase 2) y códec (PCM vs. Opus).
**No antes de tiempo:** con una sola política, un `if` o un parámetro es suficiente (`core-yagni`).
Introducir la estrategia cuando exista la segunda implementación aprobada.

## pattern-anti — antipatrones prohibidos

| Antipatrón | Por qué | Alternativa |
|---|---|---|
| Singleton / estado estático global | Oculta dependencias, rompe pruebas | Inyección desde la raíz |
| Service locator | Dependencias ocultas | Constructor |
| God object (`Manager`, `Utils`) | Muchos motivos de cambio | Clases por responsabilidad |
| Modelo anémico + lógica en servicios dispersos | Invariantes sin dueño | Lógica en el tipo de dominio (`AudioPacketizer`) |
| Excepciones como flujo normal | Costoso y opaco | Resultados explícitos en el camino caliente |
| `catch {}` vacío | Oculta fallos | Capturar tipos concretos y registrar/propagar |
| Repetir el mismo `try/catch` en cada llamada | Duplicación | Centralizar en el límite |
| Herencia para reutilizar código | Acoplamiento | Composición |
| Banderas booleanas que se contradicen | Estados imposibles | Enum/sealed `state` |

## Repository y otros patrones de la skill original

`Repository` (acceso a datos) **no aplica**: no hay base de datos. Para ajustes de usuario se usa un
puerto `SettingsStore` (preferencias), que es la forma equivalente aquí. Decorator, Builder y
Command se añadirán cuando exista un caso concreto aprobado.
