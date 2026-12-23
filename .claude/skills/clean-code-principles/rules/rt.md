# Audio y concurrencia (ALTO)

Origen: casi todos los bugs de la Fase 1 fueron de temporización, buffers y recursos, no de lógica.

## rt-hot-path — el hilo de captura/reproducción no espera a nadie

El callback de captura (WASAPI) y el bucle de escritura al `AudioTrack` son **críticos**:

- No hacer E/S bloqueante, no esperar a red, no tomar locks con contención larga, no `Thread.Sleep`.
- Entregar el trabajo con una operación **no bloqueante** (`Channel.Writer.TryWrite`).
- Evitar asignaciones por muestra; una por paquete (10 ms) es aceptable y está medido (≈100/s).
- Si hay que elegir entre perder audio viejo o retrasar el hilo: **se pierde audio viejo**.

## rt-bounded-queues — toda cola tiene tope y política de descarte

Una cola sin límite convierte un atasco en latencia infinita. Cada cola declara capacidad y qué
descarta: aquí `QueueCapacity = 8` con `DropOldest` (el audio antiguo no sirve en tiempo real).
Los descartes se **cuentan** y se muestran (`PacketsDropped`), no se silencian.

## rt-cancellation — todo trabajo largo es cancelable

- C#: `CancellationToken` en bucles y esperas; `OperationCanceledException` es el cierre normal, no un error.
- Kotlin: bandera `@Volatile cancelled` + cerrar el socket para desbloquear lecturas; esperas con `wait`, no `sleep`.
- `stop()` es **idempotente** y puede llamarse desde cualquier hilo.

## rt-resources — quien crea, libera; y en un solo sitio

`AudioTrack`, sockets, capturas y timers se liberan en `finally`/`using`/`use`. Un recurso tiene un
único dueño (el hilo de trabajo de la sesión); los demás hilos solo piden que se cierre. Cada sesión
nueva es independiente de la anterior: una sesión que termina de cerrarse **no toca el estado** de la nueva.

## rt-timeouts — ninguna E/S sin plazo

Conectar, leer y escribir tienen timeout (3 s conectar, 2 s sin datos en lectura, 3 s escribir). Un
Wi-Fi caído no cierra el socket: sin plazo, la sesión se queda colgada minutos.

## rt-locks — bajo un lock, solo lo imprescindible

- Nunca invocar **eventos o callbacks de terceros** con un lock tomado (riesgo de interbloqueo y de latencia).
- Secciones críticas cortas; sin `await` dentro de un `lock`.
- Prefiere estructuras ya acotadas y seguras (`Channel`, `Interlocked`, `StateFlow`) a locks propios.

> **Desviación conocida (`TransmissionPipeline`):** `PacketReady` se invoca bajo `_gate` para mantener
> el orden estricto de secuencia. Es seguro porque el único suscriptor (`Publish`) es no bloqueante;
> si cambia ese contrato, esta decisión se revisa.

## rt-time — el reloj de pared manda en lo temporal, el del audio en el contenido

El silencio sintético se calcula con el reloj monotónico (`Stopwatch`), no contando ticks de un
temporizador (en Windows `Task.Delay(10)` dura ≈15,6 ms). Las pruebas con tiempo usan tolerancias
y se repiten 3 veces antes de darlas por estables.
