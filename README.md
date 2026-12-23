# PhoneBridge

**PhoneBridge** conecta un teléfono Android con un PC con Windows y está pensada como un conjunto de
herramientas (micrófono, cámara, pantalla, teclado, morse, control remoto…) que crecerá fase a fase.
Sin servidores externos ni nube.

Hoy incluye una sola herramienta: **la bocina**. Convierte el teléfono en una bocina inalámbrica para todo el
audio del PC, por Wi-Fi (misma red) o por USB (`adb reverse`). El proyecto se llamó antes *PC Speaker*; el nombre
cambió porque su alcance se amplió (ver [`CHANGELOG.md`](CHANGELOG.md)).

**Estado: Fase 1 (estabilización del MVP) completada y verificada; Fase 1.5 (capas Clean + Hexagonal) implementada y verificada, pendiente de tu confirmación.** Reglas de trabajo en [`CLAUDE.md`](CLAUDE.md) y [`docs/`](docs/) (flujo, arquitectura, protocolo, hoja de ruta). La arquitectura objetivo es Clean + Hexagonal ([`docs/architecture.md`](docs/architecture.md)); el código ya está migrado a capas en ambos lados.

## Arquitectura

```
Windows (.NET 8 / WPF)                                   Android (Kotlin / Compose)
─────────────────────────────────────────                ─────────────────────────────────
AudioCaptureService   WASAPI loopback (NAudio)           AudioReceiver   socket + reconexión
        ↓ formato nativo del dispositivo                         ↓ paquetes
PcmStreamConverter    float/PCM16/24/32 → PCM16 48 k estéreo     PcmSink / AudioTrackSink
        ↓                                                        (AudioTrack, baja latencia)
AudioPacketizer       paquetes de 10 ms con cabecera             SpeakerViewModel + Compose
        ↓
AudioPipeline         silencio sintético + reinicio de captura
        ↓
AudioServer           TCP :48123, cola acotada por cliente
```

Captura, conversión, transporte y reproducción están separados y cada pieza se prueba aislada.

### Protocolo de transporte v1 (little-endian)

Al conectar el servidor envía un **saludo** de 12 bytes y después **paquetes** de 10 ms:

| Saludo | | Paquete | |
|---|---|---|---|
| `0..3` | `"PCSP"` | `0..3` | longitud del payload (u32) |
| `4` | versión (1) | `4..7` | nº de secuencia (u32) |
| `5` | canales | `8..11` | marca de tiempo del stream, ms (u32) |
| `6` | bits (16) | `12..` | PCM16 entrelazado (1920 B = 480 frames) |
| `8..11` | frecuencia (u32) | | |

Las tramas evitan que TCP desalinee los canales y los saltos de secuencia permiten medir pérdidas.
Implementación en `desktop/src/app/Network/StreamProtocol.cs` y
`android/app/src/main/java/com/phonebridge/net/StreamProtocol.kt` (deben mantenerse idénticas).

### Decisiones técnicas importantes

- **Resampleo con estado** (`WdlResampler` en modo guiado por entrada). Remuestrear cada bloque por
  separado reinicia la fase y produce distorsión; `WdlResamplingSampleProvider` (guiado por salida)
  corrompe su estado si la fuente entrega menos de lo pedido: ambos se descartaron con pruebas.
- **Silencio sintético.** WASAPI loopback no entrega nada mientras Windows está en silencio; el
  pipeline genera silencio a ritmo real tras 100 ms sin datos. Así el flujo es continuo y el
  receptor detecta un enlace muerto por timeout (2 s sin datos).
- **Latencia acotada.** Cola de 8 paquetes por cliente (descarta lo más antiguo), búfer de envío
  de 16 KB, timeout de escritura de 3 s, búfer de recepción de 16 KB en Android, descarte de audio
  antiguo si el socket acumula > 120 ms y colchón de 40 ms que se reconstruye tras un underrun.
- **Un solo cliente**: un teléfono nuevo reemplaza al anterior.
- **Reinicio de captura** si Windows cambia el dispositivo de salida.

## Requisitos

- Windows 10/11 y .NET 8 SDK.
- Android Studio con SDK 35, JDK 17+ (se probó con JDK 21 y Gradle 8.14.3, ya incluido como wrapper).
- Teléfono con Android 8.0+ (API 26).
- Para USB: solo la depuración USB activada en el teléfono (la app de Windows incluye el `adb` de Google).

## Uso

### Windows
```
dotnet run --project desktop/src/app             # o abrir desktop/PhoneBridge.sln en Visual Studio 2022
dotnet run --project desktop/src/app -- --autostart   # arranca la transmisión al abrir
```
Permite la app en el Firewall (red privada) la primera vez. La ventana muestra el estado, un
medidor del nivel capturado, las estadísticas de envío y las IP locales (las de adaptadores
virtuales de VirtualBox/Hyper-V/WSL se marcan como `(virtual)` y van al final).

### Android
```
cd android
gradlew.bat assembleDebug        # APK en app/build/outputs/apk/debug/
```
Instala el APK, escribe la IP del PC y pulsa **Conectar**. La IP y el volumen se recuerdan.
Si el PC deja de transmitir, la app reintenta sola (0.5 s → 3 s) hasta que vuelva.

### Por USB (automático)
Activa la **depuración USB** en el teléfono (Ajustes → Acerca del teléfono → toca 7 veces «Número de compilación»;
luego Opciones de desarrollador → «Depuración USB») y acepta el aviso al conectar el cable. En Windows pulsa
**Iniciar transmisión**: PhoneBridge detecta el teléfono, abre el túnel y abre la app del teléfono ya conectada, sin
comandos. Si cambias o desconectas el cable, se restablece solo. La app del teléfono debe estar instalada.

No es audio USB nativo: usa ADB (se incluye el de Google en `desktop/third_party/adb/`, ver
[`docs/licenses/adb-platform-tools.md`](docs/licenses/adb-platform-tools.md)). Si adb falla, la app muestra el comando
manual `adb reverse tcp:48123 tcp:48123` y, en el teléfono, el host `127.0.0.1`.

## Pruebas

```
dotnet test desktop                        # 90 pruebas: dominio, aplicación (fakes), infraestructura, ViewModel, traducciones, contraste de temas
cd android && gradlew.bat testDebugUnitTest   # 84 pruebas: protocolo, receptor (fakes y TCP real), RTT, búfer adaptativo, regla de dependencia, idiomas, contraste, ViewModels
dotnet run --project desktop/tools/probe -- selftest        # audio REAL de Windows → TCP (≈8 s, suena un tono)
dotnet run --project desktop/tools/probe -- rtt                # RTT ping/pong (protocolo v2) por loopback; no suena nada
dotnet run --project desktop/tools/probe -- serve --tone    # servidor sin UI para probar el teléfono
```

`selftest` reproduce 440 Hz (izq) + 880 Hz (der) por el dispositivo predeterminado, lo captura con
WASAPI loopback, lo transmite con el servidor real y un cliente independiente comprueba: formato,
secuencia sin huecos, ritmo = tiempo real, frecuencia correcta en cada canal, ausencia de L/R
invertidos, flujo continuo durante el silencio y reanudación. Si el PC ya reproduce otra cosa,
detecta el audio ambiente y relaja las comprobaciones de pureza y silencio (para la versión
estricta, pausa otros sonidos).

> **Probar con un emulador:** inícialo con `-no-audio`. Si el emulador saca sonido por el PC,
> WASAPI loopback lo vuelve a capturar y se forma un bucle de realimentación.

## Fase 1 — Criterios de aceptación

| # | Criterio | Cómo se verificó | Resultado |
|---|---|---|---|
| 1 | Desktop compila sin errores | `dotnet build` | ✅ (el original no compilaba: faltaba `using System.IO`) |
| 2 | Android compila y genera APK | `gradlew assembleDebug` | ✅ |
| 3 | Cualquier formato WASAPI → PCM16 48 k estéreo, sin distorsión en los límites de bloque | pruebas de conversión (THD+N < 1 %, con control negativo que demuestra que la métrica detecta el método original) | ✅ |
| 4 | Audio real de Windows llega por TCP, canales correctos, sin huecos | `Probe selftest` sobre WASAPI loopback real | ✅ |
| 5 | Silencio y reanudación mantienen el flujo | `selftest` + pruebas de pipeline con captura simulada | ✅ |
| 6 | Fragmentación TCP no desalinea el audio | prueba con segmentos de 1–7 bytes, salida idéntica byte a byte | ✅ |
| 7 | Reconexión del cliente tras caída del servidor y enlace mudo | pruebas JVM + emulador (servidor matado y relanzado: recuperación en ≈6 s) | ✅ |
| 8 | Servidor estable: cliente lento no bloquea, reemplazo de cliente, parada/reinicio | pruebas de `AudioServer` | ✅ |
| 9 | Audio de Windows suena en un `AudioTrack` real de Android | emulador API 35 + app WPF real: `dumpsys audio` muestra el track `started` | ✅ |
| 10 | Rotar la pantalla no corta el audio | emulador: mismo `AudioTrack` tras 2 rotaciones | ✅ |
| 11 | Estabilidad | 90 s con la app WPF real y emulador: 9120 paquetes, 0 perdidos, 0 underruns | ✅ |

### Lo que NO está verificado todavía

- **No se ha oído** el audio en un teléfono físico: el emulador se ejecutó con `-no-audio`, así que
  se comprobó que el `AudioTrack` está activo y consume datos, no la calidad percibida.
- **Latencia extremo a extremo no medida.** Se estima en ~100–150 ms (captura 10 ms + paquete 10 ms
  + colchón 40 ms + AudioTrack + red) pero falta un instrumento para medirla (Fase 2).
- Wi-Fi real (solo se probó USB/loopback), distintos modelos de teléfono y dispositivos de audio
  con más de 2 canales (el downmix 5.1/7.1 está probado solo con señales sintéticas).

## Limitaciones conocidas

- Sin cifrado ni autenticación: usar solo en una red privada y de confianza.
- PCM sin comprimir (~1.5 Mbit/s). Opus se evaluará en la Fase 2.
- El audio se detiene si Android cierra la app: el servicio foreground llega en la Fase 4.
- Solo IPv4 en la lista de IP; no hay descubrimiento automático (Fase 3).

## Solución de problemas

- **No conecta por Wi-Fi:** misma red, sin "aislamiento de clientes"; permitir el puerto 48123 en el
  Firewall; probar con el perfil de red Privada. Usa la primera IP de la lista (la que no dice "virtual").
- **USB no conecta:** mira el mensaje del panel «Usar USB» (sin teléfono, sin autorizar, cable…). Si adb falla, usa
  el comando manual que muestra: `adb reverse tcp:48123 tcp:48123`.
- **Conecta pero no suena:** revisa el dispositivo de salida predeterminado de Windows y el volumen
  multimedia del teléfono. El medidor de la ventana de Windows debe moverse cuando suena algo.
- **"El puerto 48123 ya está en uso":** hay otra instancia de PhoneBridge abierta.

## Siguiente: Fase 2 (optimización de audio)

Medir la latencia real (ping/pong con marcas de tiempo), búfer adaptativo según el jitter,
evaluar Opus, y probar en un teléfono físico por Wi-Fi.

## Licencia

Código bajo licencia [MIT](LICENSE). Los componentes de terceros (`adb`, NAudio, DirectN, fuente Lexend) conservan sus
licencias: ver [`docs/licenses/`](docs/licenses/) y `desktop/third_party/adb/NOTICE.txt`.
