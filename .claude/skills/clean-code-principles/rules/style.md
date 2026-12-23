# Estilo (MEDIO)

Idioma: **identificadores en inglés; comentarios, mensajes de UI y documentación en español**.

## style-naming — nombres que revelan intención

- Nombra por **qué es**, no por cómo se implementa: `PacketsDropped`, no `counter2`.
- Unidades en el nombre cuando no son obvias: `readTimeoutMs`, `SocketSendBufferBytes`, `prefillMs`.
- Booleanos como pregunta: `HasClient`, `IsRunning`, `isFloat`.
- Interfaces C# con prefijo `I`; en Kotlin sin prefijo. Adaptadores con nombre de la tecnología
  (`WasapiCaptureSource`, `TcpPacketServer`, `AudioTrackSink`); puertos con nombre del rol (`ICaptureSource`, `PcmSink`).
- Sin abreviaturas crípticas ni notación húngara. Sin números mágicos: constante con nombre.

## style-functions — pequeñas, pocos parámetros, sin sorpresas

- Una función ≈ una pantalla como máximo; más de 4 parámetros → agrupa en un objeto/record.
- Separa **consultas** (no cambian estado) de **comandos** (cambian estado, no devuelven datos de consulta).
- Sin efectos laterales ocultos en nombres que suenan a lectura (`GetX` no abre sockets).
- Retorno anticipado (`guard clauses`) antes que `if` anidados profundos.

## style-comments — explica el porqué, no el qué

Un comentario vale la pena si explica una restricción oculta o una decisión no obvia:

```csharp
// WASAPI loopback no entrega nada en silencio: sin datos no se distingue "silencio" de "conexión muerta".
```

No comentes lo que el código ya dice. Comentarios de desviación: `// DESVIACIÓN <regla>: motivo`.
Los comentarios desactualizados son bugs: se actualizan en el mismo cambio.

## style-csharp — idiomas de C# 12 / .NET 8

- `Nullable` activado; sin `!` salvo prueba evidente. `record`/`readonly record struct` para valores (`CaptureFormat`).
- `sealed` por defecto; `readonly` en campos que no cambian; `using`/`IDisposable` para recursos.
- `async`/`await` de punta a punta; **sin `.Result`/`.Wait()`** salvo en el límite documentado
  (`Dispose` síncrono). En bibliotecas (application, infrastructure) usar `ConfigureAwait(false)`.
- `Span<byte>`/`ReadOnlySpan<byte>` en el camino caliente; arrays nuevos solo cuando la propiedad se transfiere (cola).
- WPF: `Dispatcher.BeginInvoke` desde hilos de audio/red (nunca `Invoke`, riesgo de bloqueo).
- `using System.IO;` explícito en proyectos WPF (no está en los implicit usings).

## style-kotlin — idiomas de Kotlin

- Sin `!!`. `val` por defecto; `data class` para valores; `sealed`/`enum` para estados.
- Hilos y estado: `@Volatile` para banderas; `StateFlow` para estado observable; un hilo dueño de cada recurso.
- Sin `GlobalScope`; las corrutinas viven en un `CoroutineScope` con dueño y cancelación.
- Evita `Thread.sleep` en lógica de aplicación: usa `wait`/`delay` cancelables.
- `android.*` solo en `infrastructure` y `presentation` (`arch-dependency-rule`).
- `runCatching` no sustituye al manejo de errores: no lo uses para tragar excepciones (`err-no-swallow`).
