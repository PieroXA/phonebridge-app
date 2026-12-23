# Registro de cambios

Formato: [Keep a Changelog](https://keepachangelog.com/es-ES/1.1.0/) · versionado: [SemVer](https://semver.org/lang/es/)
(reglas del proyecto en [`docs/versioning.md`](docs/versioning.md)).

## [Sin publicar]

INI-05 (conexión USB automática) e INI-06 (micrófono). La versión (`0.4.0`, y `0.5.0` para el micrófono) se fija al
cerrar cada iniciativa.

### Añadido (INI-07, PR 3: protocolo v4, cámara)
- **Protocolo v4** (cambio de contrato aprobado el 2026-12-23): saludo de **cámara** de 24 bytes (los 12 de siempre con
  versión 4, función 2 y audio a 0, más 12 de vídeo: códec H.264, ancho, alto, fps y bitrate en kbps), paquetes de
  vídeo con la misma cabecera de 12 bytes y límite de 4 MiB (el de audio sigue en 64 KiB), petición de fotograma
  clave PC → teléfono (1 byte, `'K'`) y detector de IDR en H.264 Annex B. El saludo v4 **no es un saludo de audio**: el
  analizador de audio lo rechaza, así que la bocina y el micrófono no cambian. Cambiado a la vez en `StreamProtocol.cs`
  y `StreamProtocol.kt`, con bytes de referencia idénticos. Solo dominio: aún **no hay** captura en Android ni
  servidor de cámara (el servidor actual rechaza un saludo v4 como «saludo inválido»).

### Añadido (INI-06, PR 1: protocolo v3)
- **Protocolo v3** (cambio de contrato aprobado el 2026-12-12): el saludo de 12 bytes pasa a poder declarar la **función**
  de la conexión en el byte 7 (antes «reservado»): `0` bocina, `1` micrófono. La bocina no cambia (el servidor sigue
  enviando su saludo v2 y un cliente v2 funciona igual). Para otra función el cliente habla primero con un saludo v3 y el
  servidor responde con otro v3 que acepta; un servidor que en 300 ms no recibe nada trata la conexión como bocina.
  Cambiado a la vez en `StreamProtocol.cs` y `StreamProtocol.kt`, con bytes de referencia idénticos en las pruebas de
  ambos lados. Aún **no hay** servidor ni cliente de micrófono (PR 2 y 3): este cambio es solo dominio.
- Android: el receptor de la bocina rechaza (error de protocolo) un saludo que no sea de la bocina.

### Añadido (INI-03, PR 3: informe de viabilidad de la cámara)
- `docs/camara-viabilidad.md`: **la cámara virtual propia no pudo comprobarse porque Smart App Control bloqueó la DLL
  sin firmar** (eventos 3077/3033 de Code Integrity al registrarla con `regsvr32`). No se desactivó ni se eludió la
  protección. Opciones (firmar los binarios, C++ nativo, cámara virtual de terceros, ventana de vista previa), coste,
  efectos en el PC, comparativa MJPEG/H.264 y recomendación. Se ejecutó `install` con permiso expreso: copió archivos y
  falló el registro; `uninstall` dejó el sistema como estaba (comprobado con `status`, antes y después).

### Añadido (INI-03, PR 2: prueba de la cámara virtual; estudio, no es producto)
- `desktop/tools/camera-spike/`: fuente de medios COM en C# (`IMFMediaSourceEx`, `IMFGetService`, `IKsControl`,
  `IMFMediaStream2`) que emite un patrón de prueba a 30 fps (NV12 y RGB32), y `camera-spike.exe` con autoprueba,
  `changes`, `status`, `install`/`uninstall` (administrador), `serve` y `verify`. **Solo se compiló y se ejecutó la
  autoprueba y los comandos de solo lectura; todavía no se ha registrado nada en el sistema.**
- Dependencia nueva **solo del estudio**: `DirectN` 1.18.0 (MIT), ver `docs/licenses/directn.md`. No está en
  `PhoneBridge.sln`; el producto, el protocolo y Android no cambian.

### Añadido (INI-06, PR 2a: servidor de micrófono en Windows)
- `TcpPacketServer` atiende **bocina y micrófono a la vez** en el mismo puerto (una conexión por función). Al aceptar
  espera 300 ms el saludo del cliente: si no llega nada es un cliente v1/v2 y se trata como bocina (**la bocina tarda
  ahora ~300 ms más en conectar**; se medirá en el teléfono real); si llega, declara su función.
- Puertos `IMicrophoneIngress` e `IPcmOutput`, caso de uso `MicrophoneReceiver` (orden, pérdidas, descartes, nivel) y
  `MicrophoneStats`. **El micrófono se rechaza salvo que el usuario lo active en el PC** (el protocolo no autentica).
- Todavía **no suena nada**: la salida WASAPI y la elección de dispositivo son el PR 2b; no hay interfaz ni Android.

### Añadido (INI-05)
- **USB automático (Windows):** con la transmisión iniciada, PhoneBridge detecta el teléfono por USB, abre
  `adb reverse` y abre la app del teléfono ya conectada, sin comandos. Si se desconecta y vuelve a conectar el cable, se
  repite solo. El panel «Usar USB» muestra el estado en lenguaje llano (sin teléfono, sin autorizar, sin respuesta,
  listo, conectando, conectado, app no instalada, fallo) en los 5 idiomas, con la guía para activar la depuración USB,
  «Reintentar», y el comando manual como último recurso si adb falla.
- Puerto `IUsbBridge`, caso de uso `UsbLink` y adaptador `AdbUsbBridge`: habla el protocolo del servidor adb
  (`127.0.0.1:5037`) y usa el `adb.exe` incluido solo para arrancar un servidor si no hay ninguno (se detiene al cerrar
  solo si lo arrancó PhoneBridge), así que no reinicia el adb de Android Studio.
- **Binario de terceros:** adb de Google (Platform-Tools 37.0.3, Apache 2.0) en `desktop/third_party/adb/`, firma
  Authenticode válida de Google LLC, origen y SHA-256 en `docs/licenses/adb-platform-tools.md` (una prueba comprueba los
  hashes).
- **Android:** `MainActivity` (`singleTask`) acepta la orden de conexión automática (`pb.autoconnect`, `pb.host`,
  `pb.port`) **solo hacia loopback** (`127.0.0.1`, `localhost`, `::1`); no pisa la IP guardada para Wi-Fi ni
  interrumpe una conexión en marcha.

### Cambiado
- El panel «Usar USB» ya no muestra pasos manuales (los textos `usb_step1..3` desaparecen).

### Verificado
- Android: 89 pruebas JVM en verde (84 + 5 nuevas); control negativo: aceptar cualquier host hace fallar 2.
- Protocolo adb real contra el servidor del usuario y el emulador (`emulator-5554`): `track-devices`, `reverse:forward`
  (confirma con un segundo OKAY) y `shell:am start` coinciden con lo que implementa `AdbUsbBridge`; con la app
  instalada se abrió sola e intentó conectar por el túnel; sin la app, la salida (`Error type 3` / `does not exist`) se
  reconoce como «app no instalada». Se dejó el emulador como estaba (regla quitada, app desinstalada).

### Conocido / no verificado
- `dotnet test` de Windows solo corre en el CI (Smart App Control bloquea las DLL en el PC del usuario): las pruebas
  nuevas de `UsbLink`, `AdbUsbBridge` (con servidor adb falso) y del ViewModel se verifican allí.
- **Probado con la app de Windows real y el emulador** (`BPM_API35`, reutilizando el servidor adb del usuario): al pulsar
  «Iniciar transmisión» el panel pasó a «Teléfono conectado por USB.» (menos de 1 s en el sondeo), el túnel
  `tcp:48123` existía, la app del emulador quedó en primer plano y registró «Reproduciendo»; tras quitar el túnel y
  `adb reconnect`, PhoneBridge lo recreó solo en 1,2 s y el teléfono volvió a reproducir; sin la app instalada el panel
  mostró «Instala PhoneBridge…» con «Reintentar», que conectó al reinstalarla. Al cerrar no quedó proceso ni puerto.
- **Sin probar:** criterio 1 y 3 con el teléfono físico (A56; aceptar «¿Permitir depuración USB?»), que la app de
  Windows arranque su propio servidor adb (el de la prueba ya existía), que Smart App Control o el antivirus permitan
  ejecutar el `adb.exe` incluido, y audio de extremo a extremo por USB.
- «Detener transmisión» deja el túnel `adb reverse` abierto hasta cerrar la app (inocuo).

## [0.3.0] — 2026-12-12

INI-02 (interfaz nueva) cerrada: Android y Windows, con el proyecto renombrado a PhoneBridge. **Cambio incompatible en
Android** (`applicationId`, ver «Cambiado»); en `0.x` va en un MENOR.

### Añadido (accesibilidad, Android)
- El menú inferior y el nombre de la marca ya no se acortan con «…» al 200 % de texto: `FitText` parte del tamaño del
  sistema y se encoge solo lo necesario; la píldora de estado pasa a la línea siguiente (`FlowRow`) en vez de apretar
  el nombre.

### Añadido (Windows)
- Windows: interfaz nueva según el mockup: barra de título propia del color del tema (con minimizar, maximizar y
  cerrar), panel lateral (Inicio, Funciones, Ajustes), tarjeta de estado con la acción principal, dirección del PC con
  «Copiar» y «Usar USB» (pasos provisionales hasta INI-05), tarjetas de funciones con medidor de nivel, y «Detalles
  técnicos» plegables.
- Windows: tema claro, oscuro o automático (sigue el de Windows; respeta el alto contraste) y 5 idiomas con cambio
  instantáneo. Se guardan en `%APPDATA%\PhoneBridge\settings.json` (puerto `ISettingsStore`).
- Windows: `MainViewModel` escrito a mano (sin paquetes nuevos), manifiesto `PerMonitorV2`.

### Añadido (Android)
- Android: interfaz nueva con estructura extensible: inicio (filtros, carrusel y lista de herramientas), menú inferior
  (Inicio, Herramientas, Dispositivos, Más), hoja «Más», pantalla de la bocina (volumen y detalles técnicos plegables)
  y pantalla «Dispositivos» (dirección y puerto del PC). Solo la bocina está disponible; las demás herramientas
  aparecen como «Próximamente».
- Android: tema claro, oscuro o automático y 5 idiomas (ES, EN, PT, FR, DE) cambiables en la app, con la fuente
  Lexend (licencia OFL en `docs/licenses/`).
- Dependencias nuevas (aprobadas): `androidx.appcompat` 1.7.0 y `androidx.navigation:navigation-compose` 2.8.5.

### Cambiado
- Android: el estado del enlace usa un tipo (`LinkIssue` + `detail`) en vez de un texto en español, para poder traducirlo.
  `ReceiverStats.message` desaparece.
- Android: el idioma por defecto de los recursos es inglés (`values/`); el español está en `values-es/`.
- **Renombrado del proyecto a PhoneBridge** (antes *PC Speaker*), porque el alcance se amplió a varias herramientas:
  ensamblados y espacios de nombres C# `PCSpeaker.*` → `PhoneBridge.*` (`PhoneBridge.sln`, `PhoneBridge.Desktop.exe`),
  paquetes Kotlin `com.pcspeaker` → `com.phonebridge`, nombre visible, documentación y etiqueta de registro
  (`logcat -s PhoneBridge`). Sin cambios de comportamiento ni del protocolo de red.
- Integración continua en GitHub (`.github/workflows/ci.yml`): compila y corre `dotnet test` de `desktop/` en
  `windows-latest` en cada PR y en `main`. Se añadió porque Smart App Control bloquea en el PC del usuario las DLL
  recién compiladas con el nombre nuevo (no es una prueba de Android: esas se corren en local).
- **Incompatible (Android):** el `applicationId` pasa de `com.pcspeaker` a `com.phonebridge`; Android lo trata como
  otra app. Hay que **desinstalar la anterior** del teléfono, y se pierden los ajustes guardados en ella (host, puerto,
  volumen, tema, idioma). Los nombres de versiones anteriores de este archivo se dejan como estaban.

### Verificado
- Android: 84 pruebas JVM en verde (82 + 2 de contraste); capturas en emulador en tema claro y oscuro, en los 5 idiomas.
  Un test de contraste halló un par bajo 4,5:1 (`accentText` claro) y se corrigió.
- Android: texto al 200 % (`font_scale` 2,0) comprobado en emulador en inglés, portugués y alemán: etiquetas del menú
  y marca completas, sin «…».

### Verificado (Windows)
- Windows: 90 pruebas en verde, 3 pasadas seguidas (49 anteriores + 41 nuevas: ViewModel con fakes, 5 idiomas con las
  mismas claves y marcadores, contraste WCAG de los temas, almacén JSON). Controles negativos: con un color gris claro
  y una clave de texto borrada, 2 pruebas fallan. En el PC del usuario `dotnet test` ya no carga las DLL
  `PhoneBridge.*` (Smart App Control): las 90 pruebas se verifican en el CI de GitHub (3 ejecuciones seguidas).
- Windows: app real recorrida con UI Automation y capturas (claro, oscuro, maximizada, 5 idiomas, ajustes guardados,
  error «puerto en uso» con una segunda instancia, transmisión esperando teléfono con captura WASAPI real).

### Conocido / no verificado
- Texto al 200 % (Android): sin comprobar en francés ni español (solo inglés, portugués y alemán). Con etiquetas largas
  el menú inferior muestra tamaños de letra distintos entre pestañas (cada una se ajusta sola).
- Sin probar con TalkBack ni en teléfono físico. En Windows: sin Narrador, sin modo de alto contraste real (solo se
  comprueban las claves del tema) y sin el estado «transmitiendo» con un teléfono real.
- Los mensajes de estado de la capa de aplicación siguen en español (solo se ven en «Detalles técnicos»).
- «Usar USB» muestra pasos manuales (provisional); la conexión USB automática es INI-05 (propuesta).

## [0.2.0] — 2026-12-12

Fase 2: medir la latencia y adaptar el búfer. **La 2b queda implementada pero NO cerrada** (ver «Conocido»).

### Añadido
- **Protocolo v2** (`docs/protocol.md`): trama de control de longitud 0 con ping/pong para medir el RTT.
  El cliente acepta v1 y v2; un cliente v1 rechaza el saludo v2.
- Android: estadísticas de latencia (RTT mediana y p95, audio en búfer, objetivo y latencia estimada) en la UI.
- Android: **búfer adaptativo** (`LatencyTarget`): objetivo de 40 ms (rango 20–120 ms) que sube tras cada corte
  y baja tras 10 s sin cortes; descarta audio entrante cuando lo acumulado supera objetivo + margen.
- Puerto `PcmSink.setBufferSizeMs`: el tamaño del búfer del `AudioTrack` sigue al objetivo de latencia.
- Windows: el servidor responde a los ping sin contarlos en las estadísticas; `probe rtt`.
- Reglas de trabajo: skills `clean-code-principles` y `ui-ux-guidelines`, `docs/proposal-multifuncion.md`,
  `docs/versioning.md`.

### Cambiado
- Capacidad del búfer del `AudioTrack` de 100 ms a 250 ms (el nivel real lo fija `setBufferSizeMs`).
- `AudioTrackSink.bufferedFrames` usa aritmética u32 (sobrevive al giro del contador).

### Corregido
- El `AudioTrack` no arrancaba hasta llenar su búfer (≈200 ms en el emulador) y el descarte del búfer adaptativo
  lo mantenía por debajo: se descartaba casi todo el audio y no sonaba. Con `setBufferSizeMs` suena sin
  descartar y la latencia estimada baja de 176–223 ms a ≈51 ms en el emulador.

### Verificado
- Android: 67 pruebas JVM, 3 pasadas seguidas sin fallos (incluye regla de dependencia y controles negativos).
- Windows: 49 pruebas en la última ejecución completa; **hoy no se pueden ejecutar** (Control de aplicaciones de
  Windows bloquea `PCSpeaker.Domain.dll`, 0x800711C7). No hay cambios en `desktop/` desde esa ejecución.

### Conocido / no verificado
- **Fase 2b, criterio 6 sin cumplir**: en el soak de 10 min con el emulador, los contadores de Android se
  congelan a partir del minuto ≈1 (el servidor sigue enviando sin descartar). Sin diagnosticar si es la app o el
  emulador sobrecargado. Se repetirá en reposo y con logs.
- Sin medir en teléfono físico por Wi-Fi (criterios 4 y 7).
- La fórmula de latencia estimada (`RTT/2 + búfer`) puede contar dos veces la espera del pong.

## [0.1.0] — 2026-12-11 (sin etiqueta: anterior a git)

### Añadido
- MVP: captura WASAPI en loopback, conversión a PCM16 48 kHz estéreo, transporte TCP (Wi-Fi o `adb reverse`) y
  reproducción en Android con reconexión.
- Fase 1.5: migración a Clean Architecture + hexagonal en Windows y Android, con prueba de regla de dependencia.
