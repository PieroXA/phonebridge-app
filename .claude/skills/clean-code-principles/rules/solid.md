# SOLID (CRÍTICO)

## solid-srp-class — una clase, un motivo de cambio

Pregunta de control: "¿quién me pediría cambiar esta clase?". Si son dos actores distintos
(p. ej. "el formato de audio" y "el protocolo de red"), son dos clases.

```csharp
// ✓ Cada pieza cambia por una sola razón
PcmStreamConverter  → formato de audio        (infrastructure)
AudioPacketizer     → tramado del protocolo   (domain)
TcpPacketServer     → sockets y colas         (infrastructure)
TransmissionPipeline→ orquestación y silencio (application)
```

**Señales de alerta:** nombre con "Manager/Helper/Utils/Service" genérico; más de ~7 dependencias;
campos usados solo por la mitad de los métodos. **Cuándo no:** no partir una clase cohesiva en
cinco por contar líneas; dos métodos que siempre cambian juntos viven juntos.

## solid-srp-function — una función, una cosa, un nivel de abstracción

Una función se lee como una frase. Si necesitas "y" para describirla, pártela. Un `if/else` largo
que mezcla validación, transformación y efectos es candidato a extracción.

**Cuándo no:** un bucle de audio de tiempo real puede ser una sola función a propósito
(`rt-hot-path`) si extraer métodos añade asignaciones; en ese caso, comentarios por bloque.

## solid-ocp — abierto a extensión, cerrado a modificación

Un cambio de comportamiento debería ser **un adaptador nuevo**, no editar el caso de uso.
Ejemplo hipotético (Opus no está aprobado): añadir un códec sería un adaptador nuevo detrás de un
puerto de codificación, sin tocar `TransmissionPipeline`. Hoy no existe ese puerto (`core-yagni`).

```kotlin
// ✓ AudioReceiver no cambia si el sink es AudioTrack, Oboe o un fake
interface PcmSink { fun write(data: ByteArray, offset: Int, length: Int) /* … */ }
```

**Cuándo no (YAGNI):** no crear el punto de extensión hasta tener el **segundo** caso real. Con una
sola implementación, una interfaz solo es válida si es un puerto (`arch-ports-adapters`).

## solid-lsp — los subtipos respetan el contrato

Un adaptador debe comportarse como promete su puerto: mismas precondiciones, mismas garantías,
mismos errores. Ejemplo de contrato de `IPacketTransport.Publish`: **nunca bloquea**. Un adaptador
que bloquee cuando el cliente es lento rompe el pipeline aunque compile.

- Documenta el contrato en el puerto (`/// <summary>… No debe bloquear nunca.</summary>`).
- El fake de pruebas respeta el mismo contrato (un fake que bloquea miente).

## solid-isp — interfaces pequeñas y por cliente

Divide por quién las usa. El pipeline necesita *publicar*; la UI necesita *ciclo de vida y
estadísticas*. Si un consumidor solo usa 2 de 12 miembros, la interfaz es demasiado ancha.

**Cuándo no:** no fragmentar hasta tener interfaces de un solo método sin motivo; agrupa por cohesión.

## solid-dip — depende de abstracciones, inyecta desde fuera

- Las dependencias se reciben por **constructor**; no se crean dentro con `new` (salvo valores y objetos puros).
- Prohibido el acceso estático a reloj, red, sistema de archivos o ajustes dentro de lógica de negocio.

```csharp
// ✗ var capture = new WasapiCaptureSource();            // dentro del caso de uso
// ✓ public TransmissionPipeline(Func<ICaptureSource> captureFactory, …)   // inyectada
```

Se usa `Func<T>` o una fábrica cuando el caso de uso necesita **crear varias** instancias
(reinicio de captura al cambiar de dispositivo).
