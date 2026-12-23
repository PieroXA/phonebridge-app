# Arquitectura (CRÍTICO) — Clean + Hexagonal

Detalle y mapa de capas en `docs/architecture.md`. Aquí, las reglas verificables.

## arch-dependency-rule — las dependencias apuntan hacia dentro

`presentation/infrastructure → application → domain`. El dominio no importa nada del proyecto ni de
plataforma; la aplicación solo importa dominio.

- **C#:** lo impone el compilador (referencias entre `.csproj`). No añadas una `ProjectReference`
  hacia fuera de la capa para "salir del paso": es una violación, no un atajo.
- **Kotlin:** un único módulo, así que lo impone `DependencyRuleTest`. Prohibido en `domain`:
  `android.*`, `androidx.*`, `java.net.*`, `kotlinx.coroutines.*`. En `application`: `android.*`,
  `androidx.*`, `java.net.*`, `javax.*`.

```csharp
// ✗ application/TransmissionPipeline.cs
using NAudio.Wave;                       // dependencia de plataforma en el caso de uso

// ✓ application depende del puerto; infrastructure lo implementa con NAudio
public TransmissionPipeline(Func<ICaptureSource> capture, IPcmConverterFactory converters)
```

## arch-ports-adapters — todo lo externo entra por un puerto

Red, audio, disco, reloj, preferencias y UI son detalles. La aplicación define la **interfaz** (puerto)
con el vocabulario del dominio; la infraestructura la **implementa** (adaptador).

- El puerto lo define quien lo **usa** (application), no quien lo implementa.
- Un puerto por motivo de cambio (`ICaptureSource`, `IPacketTransport`, `IPcmConverter`…); no un
  `IPlatformServices` con todo dentro (`solid-isp`).
- No crees un puerto "por si acaso": solo para lo que de verdad toca el exterior o necesita un fake en pruebas.

## arch-composition-root — un único lugar conoce todas las capas

- Windows: `desktop/src/app/App.xaml.cs`. Android: la clase `Application`/contenedor de la raíz del paquete.
- Cableado manual. Sin contenedor de DI, sin *service locator*, sin singletons estáticos.
- Fuera de la raíz, nadie hace `new` de un adaptador ni de una dependencia con efectos.

```csharp
// ✓ App.xaml.cs: aquí, y solo aquí, se eligen los adaptadores
var pipeline = new TransmissionPipeline(() => new WasapiCaptureSource(), new WdlPcmConverterFactory());
var service  = new TransmissionService(pipeline, new TcpPacketServer());
```

## arch-no-leaky-types — los puertos no exponen tipos de plataforma

Un puerto usa tipos del dominio, primitivos o de la biblioteca estándar. Nunca `WaveFormat`,
`AudioTrack`, `Socket`, `SharedPreferences`, `Context`, `Intent`.

```csharp
// ✗ void Start(WaveFormat format)          // NAudio se filtra a application
// ✓ record CaptureFormat(int SampleRate, int Channels, int BitsPerSample, bool IsFloat)  // domain
```

La traducción ocurre **dentro del adaptador** (`WasapiCaptureSource.ToCaptureFormat`).

## arch-layer-tests — cada capa se prueba con lo que tiene debajo

- `domain`: pruebas puras, sin fakes.
- `application`: **fakes de los puertos**; sin hardware ni sockets reales.
- `infrastructure`: pruebas de integración con el recurso real (socket en localhost, NAudio sin dispositivo).
- `presentation`: lógica en ViewModels probables sin UI; la vista, mínima y sin decisiones.

Si una prueba de `application` necesita red o audio real, falta un puerto o sobra una dependencia.

## Cuándo NO aplicar

- No crear una capa o proyecto vacío: una capa existe si tiene contenido real.
- No mover código trivial entre capas solo por simetría.
- La vista WPF puede conservar código en *code-behind* hasta la Fase 5 (desviación conocida, documentada).
