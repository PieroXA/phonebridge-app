# Arquitectura: Clean Architecture + Hexagonal

**Estado:** implementado en la Fase 1.5 (2026-12-11), en Windows y Android. Las reglas de abajo
se cumplen y se comprueban con pruebas (ver [Cómo se hace cumplir la regla](#cómo-se-hace-cumplir-la-regla)).

## Por qué

Los bugs de la Fase 1 vinieron de mezclar lógica de negocio con la plataforma (NAudio, `AudioTrack`,
sockets): no se podían probar sin hardware y los fallos aparecían tarde. Separar el núcleo de los
detalles de plataforma hace que la lógica de audio, protocolo, latencia y reconexión se pruebe en
memoria, rápido y de forma determinista.

## Regla de dependencia (inviolable)

```
presentación ─┐
              ├──▶ aplicación ──▶ dominio
infraestructura ┘
```

- Las dependencias apuntan **hacia dentro**. El dominio no conoce a nadie.
- La aplicación define **puertos** (interfaces); la infraestructura los **implementa** (adaptadores).
- Los puertos usan solo tipos del dominio o primitivos: nunca `WaveFormat`, `AudioTrack`, `Socket`…
- Solo la **raíz de composición** (`app` en Windows, `MainActivity`/`Application` en Android) conoce
  todas las capas y las conecta. No hay contenedor de inyección por ahora: se cablea a mano.

## Capas

| Capa | Contiene | Puede depender de | No puede usar |
|---|---|---|---|
| **domain** | Entidades y valores (`AudioStreamFormat`, `PacketHeader`, estado de conexión, estadísticas), protocolo de red (`StreamProtocol`), empaquetado (`AudioPacketizer`), reglas puras | nada | I/O, hilos, reloj, SDKs, frameworks |
| **application** | Casos de uso y orquestación (`TransmissionPipeline`, `AudioReceiver`), política de latencia/reconexión, **puertos** | domain | NAudio, WPF, `android.*`, `java.net`, `System.Net.Sockets` |
| **infrastructure** | Adaptadores: WASAPI, conversor WDL, servidor/cliente TCP, `AudioTrack`, preferencias, red local | application, domain, librerías | presentation |
| **presentation** | UI (WPF/Compose), ViewModels, navegación, servicio foreground | application, domain | acceso directo a adaptadores (se reciben por interfaz) |

## Puertos

### Windows (`desktop/src`)

| Puerto (application) | Adaptador (infrastructure) | Notas |
|---|---|---|
| `ICaptureSource` — emite bloques PCM nativos con un `CaptureFormat` neutral | `WasapiCaptureSource` (NAudio) | reemplaza `IAudioCaptureSource`/`WaveFormat` |
| `IPcmConverter` (+ fábrica por formato) | `WdlPcmConverter` | float/PCM16/24/32 → PCM16 48 kHz estéreo |
| `IPacketTransport` — `Publish(packet)`, eventos de cliente, estadísticas | `TcpPacketServer` | cola acotada por cliente |
| `ILocalAddressProvider` | `LocalNetworkInfo` | IP locales |
| `ISettingsStore` — tema e idioma (`AppSettings`) | `JsonSettingsStore` | `%APPDATA%\PhoneBridge\settings.json`; un archivo ilegible = valores por defecto |
| `IUsbBridge` — vigila el teléfono, abre `adb reverse` y lanza la app (`UsbLink` es el caso de uso) | `AdbUsbBridge` | habla el protocolo del servidor adb (`127.0.0.1:5037`); el `adb.exe` incluido solo arranca un servidor si no hay ninguno y se detiene al cerrar solo si lo arrancó PhoneBridge |

| `IMicrophoneIngress` — entrada del micrófono del teléfono (`AcceptMicrophone`, eventos de conexión y paquetes; `MicrophoneReceiver` es el caso de uso) | `TcpPacketServer` (el mismo servidor y puerto que la bocina: una conexión por función, protocolo v3) | el micrófono se rechaza salvo que el usuario lo active en el PC (el protocolo no autentica) |
| `IPcmOutput` + `PcmOutputFactory` — salida de audio del micrófono | *(PR 2b de INI-06: WASAPI en el dispositivo elegido)* | hasta entonces solo existen fakes en las pruebas |

Además, `TransmissionService` (application) es el único punto de entrada de la UI: une
`TransmissionPipeline` e `IPacketTransport`. **`IClock` se descartó** (`core-yagni`): las pruebas del
silencio sintético pasan con el reloj real y tolerancias; se añadirá si aparece un caso que lo exija.

### Android (`android/app`)

| Puerto (application) | Adaptador (infrastructure) | Notas |
|---|---|---|
| `PcmSink` | `AudioTrackSink` | ya existe |
| `PacketConnection` (+ fábrica) — conectar, leer saludo y paquetes | `TcpPacketConnection` (`Socket`) | hoy el receptor usa `Socket` directo |
| `SettingsStore` | `SharedPrefsSettingsStore` | host, puerto, volumen |
| `Clock` | `SystemClock` | |

## Estructura objetivo

```
desktop/
  PhoneBridge.sln
  src/
    domain/            net8.0, sin dependencias
    application/       net8.0, referencia domain
    infrastructure/    net8.0-windows, referencia application + NAudio
    app/               WPF: ViewModels, vistas, raíz de composición
  tests/               pruebas por capa (domain, application con fakes, infrastructure)
  tools/probe/         verificación con audio real

android/
  app/src/main/java/com/phonebridge/
    domain/            sin imports de android.* ni java.net
    application/       solo puertos + casos de uso
    infrastructure/    AudioTrack, sockets, SharedPreferences
    presentation/      ViewModel, Compose, Activity, (servicio foreground)
  app/src/test/        pruebas JVM; incluye la prueba de regla de dependencia
```

Un solo módulo Gradle en Android (paquetes por capa). Multimódulo es excesivo para este tamaño.

## Cómo se hace cumplir la regla

- **Windows:** proyectos separados; las referencias entre `.csproj` imponen el sentido de las dependencias
  (domain no referencia nada, application solo domain…). El compilador impide romperla.
- **Android:** un único módulo, así que el compilador no basta. Una prueba JVM recorre los fuentes de
  cada paquete y **falla** si `domain` importa `android.*`/`java.net`/`kotlinx.coroutines.flow`…, o si
  `application` importa `android.*`/`java.net`/`javax.*`, o si algo fuera de `presentation` importa Compose.
- Las pruebas de cada capa usan **fakes** de los puertos, no hardware.

## Qué NO hacemos (a propósito)

- Sin contenedor de inyección de dependencias, bus de eventos genérico ni CQRS: no hay complejidad
  que lo justifique. Si la máquina de estados de conexión crece (Fase 3), se evalúa un modelo de
  eventos explícito **preguntando antes** (ver `workflow.md`).
- Sin capas "por si acaso": una capa existe si tiene contenido real.

## Mapa de la migración (hecha)

El código de la Fase 1 era monolítico por lado. Dónde quedó cada pieza
(sin cambiar comportamiento; las 50 pruebas de entonces fueron la red de seguridad):

| Hoy | Destino |
|---|---|
| `Network/StreamProtocol.cs` (tipos de protocolo) | domain |
| `Audio/AudioPacketizer.cs` | domain |
| `Audio/AudioPipeline.cs` | application (`TransmissionPipeline`, sobre puertos) |
| `Audio/IAudioCaptureSource` | application (puerto `ICaptureSource`, formato neutral) |
| `Audio/AudioCaptureService.cs` | infrastructure (`WasapiCaptureSource`) |
| `Audio/PcmStreamConverter.cs` | infrastructure (`WdlPcmConverter`) |
| `Network/AudioServer.cs` | infrastructure (`TcpPacketServer`) |
| `Network/LocalNetwork.cs` | infrastructure |
| `MainWindow*` | app (con `MainViewModel`; se elimina el código en code-behind) |
| Android `net/StreamProtocol.kt`, `ReceiverStats`, `ConnectionState` | domain |
| Android `audio/AudioReceiver.kt` | application (usa `PacketConnection` en vez de `Socket`) |
| Android `audio/PcmSink.kt` (`AudioTrackSink`) | puerto en application, adaptador en infrastructure |
| Android `SpeakerViewModel`, `MainActivity` | presentation |

**Desviaciones conocidas (aceptadas hasta la fase indicada):**

- ~~`MainWindow` conserva código en code-behind~~ — resuelta el 2026-12-12 (INI-02): `MainViewModel` escrito a mano (sin paquetes) con `RelayCommand`; el code-behind solo mantiene el temporizador y los botones de la barra de título.
- Los mensajes de estado de `application` (`TransmissionService.Status`, texto en español) no están traducidos: la interfaz deriva el estado de las estadísticas y solo muestra el último mensaje crudo en «Detalles técnicos». Tiparlos es un cambio de contrato (pendiente de preguntar).
- `TransmissionPipeline.PacketReady` se invoca con el candado tomado (documentado en el código).
- `StreamProtocol` está duplicado en C# y Kotlin (se cambian juntos, ver `docs/protocol.md`).
- Android: `presentation/MainActivity` importa `PhoneBridgeApp` (raíz de composición) solo para obtener la fábrica del ViewModel.
- Android: `AudioReceiver` escribe el ping de latencia (9 bytes/s) en el hilo de reproducción (`DESVIACIÓN rt-hot-path`, aprobada 2026-12-11): el timeout de lectura de 2 s detecta antes un enlace muerto.
- Windows: el pong comparte la cola acotada del audio (así el RTT incluye la espera real); `TcpPacketServer` no lo cuenta en `PacketsSent`/`BytesSent`/`PacketsDropped`.
