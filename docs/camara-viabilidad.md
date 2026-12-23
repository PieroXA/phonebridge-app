# Informe de viabilidad: la cámara del teléfono como cámara web del PC (INI-03)

**Fecha:** 2026-12-12. **Resultado en una línea:** la ruta .NET **no pudo comprobarse**: Windows con Smart App Control
bloqueó la DLL sin firmar antes de que Frame Server llegara a cargarla. Sin firma de código, una cámara virtual no es
viable en un PC con Smart App Control activo. El resto del camino (Android, vídeo, protocolo) sí es viable.

## 1. Qué se hizo y qué se midió

| Paso | Resultado |
|---|---|
| Investigación de la API (`MFCreateVirtualCamera`, Frame Server) | Requiere Windows 11 build ≥ 22000 (el PC tiene la 26300). La fuente es una DLL COM que carga Frame Server (cuenta *Local Service*, sesión 0) y se registra en `HKLM` con administrador. Fuentes al final |
| Fuente de medios en C# (`desktop/tools/camera-spike/source`) | Compila sin errores ni avisos. Implementa `IMFMediaSourceEx`, `IMFGetService`, `IKsControl`, `IMFMediaStream2`; patrón de prueba a 30 fps en NV12 y RGB32 |
| Autoprueba del patrón (`camera-spike selftest`) | 3 de 3 ejecuciones correctas (RGB32 y NV12, 8 contadores; control negativo: una imagen gris no decodifica) |
| `install` (copia, permiso de LocalService, registro COM) | Copia y permiso correctos; **el registro falló**: `regsvr32` salió con código 3 (no pudo cargar la DLL) |
| `serve` / `verify` (cámara visible y fotogramas desde otra app) | **No llegaron a ejecutarse**: sin registro COM no hay nada que crear |

### Mensaje real del bloqueo (Code Integrity, evento 3077)

> Code Integrity determined that a process (`\Windows\System32\regsvr32.exe`) attempted to load
> `\ProgramData\PhoneBridgeCameraSpike\bin\PhoneBridge.CameraSpike.Source.comhost.dll` that did not meet the Enterprise
> signing level requirements or violated code integrity policy.

El evento 3033 repite lo mismo; el 3118 es «Smart App Control Block Details». `Get-AuthenticodeSignature` da `NotSigned`
y `VerifiedAndReputablePolicyState = 1` (Smart App Control activo). **No se desactivó ni se eludió**: es irreversible y
estaba fuera de lo autorizado.

Con la DLL sin firmar, Frame Server (que es quien la carga de verdad) la habría bloqueado igual. Lo que sigue **sin
saberse** es lo que la prueba debía responder: si Frame Server carga bien un componente .NET (comhost) una vez firmado,
y si el `sourceId` de `MFCreateVirtualCamera` es la clase de la fuente o un activador.

## 2. Reversibilidad (criterio 2): cumplido

| Comprobación (`camera-spike status`) | Antes | Tras instalar a medias | Después de `uninstall` |
|---|---|---|---|
| Clave `HKLM\SOFTWARE\Classes\CLSID\{7d3a6c52-…}` | no existe | no existe (el registro falló) | no existe |
| `C:\ProgramData\PhoneBridgeCameraSpike` | no existe | existe (6 archivos, 5,4 MB; permiso LocalService) | borrada |
| Frame Server | parado | parado | parado |
| Procesos con la DLL cargada | ninguno | ninguno | ninguno |
| Cámaras de vídeo visibles | ninguna | ninguna | ninguna |

Cambios en el sistema durante la prueba: solo la carpeta y su permiso, ambos retirados al borrar la carpeta. No se
tocó Smart App Control, antivirus, firewall, directivas ni otros servicios.

## 3. Opciones y coste (criterio 3)

El esfuerzo es una **estimación de trabajo** (días de una persona), no una medición.

| Opción | Qué es | Esfuerzo | Efectos en el PC del usuario | Riesgo principal |
|---|---|---|---|---|
| **A. Cámara virtual propia, firmada** (C# o C++) | La fuente actual, con todos sus binarios (`comhost.dll`, `DirectN.dll`, la DLL propia) firmados con un certificado de una CA de confianza de Microsoft o con *Trusted Signing* | 5–10 días tras conseguir la firma | Instalador con **administrador**; escribe en `HKLM` y en `ProgramData`/`Program Files`; hace falta desinstalador | No se sabe si Frame Server carga .NET (sin probar) y la firma tiene coste y alta (certificado o cuenta de Azure) |
| **B. Misma idea en C++ nativo** | Sin runtime .NET dentro de un servicio del sistema | 10–15 días + instalar Visual Studio Build Tools (decisión del usuario) | Igual que A | **No evita la firma**: un DLL nativo sin firmar se bloquea igual |
| **C. Driver de cámara (INF + stub)** | La ruta completa de la documentación de Frame Server | semanas; firma WHQL/atestación | Instalación de controlador | Desproporcionado para este producto |
| **D. Apoyarse en una cámara virtual de terceros ya firmada** (p. ej. OBS Virtual Camera) | PhoneBridge entrega el vídeo y el usuario lo saca por esa cámara | 3–5 días | El usuario instala otro programa | Depende de software ajeno; licencias y API **sin investigar** |
| **E. Sin cámara virtual: ventana de vista previa** | PhoneBridge muestra el vídeo del teléfono en una ventana y el usuario la comparte («compartir ventana») en Meet/Zoom/OBS | 2–4 días | **Ninguno**: no instala nada, no necesita firma | No es una webcam: no sirve donde solo se puede elegir cámara |

**Riesgo Smart App Control: confirmado, no hipotético.** Microsoft ([guía de firma](https://learn.microsoft.com/windows/apps/develop/smart-app-control/code-signing-for-smart-app-control))
indica que Smart App Control solo deja ejecutar binarios reconocidos por su inteligencia en la nube o firmados con un
certificado de una CA del Programa de Raíces de Confianza de Microsoft, o con *Trusted Signing*; que hay que firmar
**todos** los binarios (exe, dll…) y que solo admite firmas RSA. Un certificado autofirmado no sirve. Los costes y las
condiciones de alta del certificado o de *Trusted Signing* **no se han verificado** y hay que comprobarlos antes de
decidir.

**Alcance del bloqueo.** Smart App Control es un estado de este PC (puede estar apagado en otros). Sin él puede que la
DLL sin firmar sí cargue, pero **no se ha probado** y no se puede construir un producto para quien lo tenga encendido.

## 4. Camino del vídeo (criterio 4, propuesta sin implementar)

Las cifras son **cálculos y estimaciones habituales**, no mediciones de este proyecto.

| | Sin comprimir | **MJPEG** (JPEG por fotograma) | **H.264** (codificador por hardware del móvil) |
|---|---|---|---|
| 720p a 30 fps | 1280×720×1,5 B×30×8 ≈ **330 Mbit/s** (inviable) | ≈ 8–20 Mbit/s | ≈ 2–5 Mbit/s |
| 1080p a 30 fps | ≈ 750 Mbit/s | ≈ 20–40 Mbit/s | ≈ 4–8 Mbit/s |
| Android | — | CameraX entrega JPEG/YUV; compresión sencilla | `MediaCodec` con hardware; más configuración |
| Windows | — | Decodificación nativa (WIC/Media Foundation) | Decodificador H.264 de Media Foundation |
| Latencia esperada | — | baja (un fotograma, sin dependencias entre ellos) | 1–3 fotogramas extra del codificador con configuración de baja latencia |
| Pérdidas / reconexión | — | cada fotograma es independiente: se recupera al instante | necesita fotograma clave (IDR) para recuperarse |
| Complejidad | — | **baja** | media-alta |

Con adb por USB (túnel `adb reverse`) cualquiera de los dos cabe de sobra; por Wi-Fi 1080p MJPEG ya es exigente.

**Encaje en el protocolo v3:** el byte 7 del saludo admitiría un valor nuevo (`camera` = 2), pero hoy el saludo solo
describe audio PCM (canales 1–2, 16 bits, frecuencia). Para vídeo hace falta **añadir al saludo** códec, ancho, alto y
fotogramas por segundo (un saludo más largo o una versión 4). Es un **cambio de contrato: se aprueba aparte**, en INI-07.

**Recomendación del vídeo:** MJPEG a 720p/30 como primera versión (simple, robusto, sin dependencias entre
fotogramas) y H.264 solo si el ancho de banda lo exige.

## 5. Recomendación

1. **No abrir INI-07 (cámara completa) todavía.** La opción A depende de dos cosas sin resolver: conseguir una firma
   de código y comprobar que Frame Server carga .NET ya firmado.
2. **Decisión del usuario pendiente:** ¿se quiere pagar o gestionar una firma de código para PhoneBridge? Si **sí**, el
   siguiente paso barato es repetir esta misma prueba con los binarios firmados (el criterio 1 se podría cerrar en un
   día). Si **no**, la opción E (ventana de vista previa) es lo único entregable sin firma ni instalador, y D es la
   alternativa con otro programa.
3. Una firma también serviría para el resto del producto (el `adb.exe` incluido va firmado por Google, pero las DLL de
   PhoneBridge no): conviene decidirlo una sola vez para todo.

## Fuentes

- [MFCreateVirtualCamera](https://learn.microsoft.com/en-us/windows/win32/api/mfvirtualcamera/nf-mfvirtualcamera-mfcreatevirtualcamera) y [Frame Server: fuente de medios personalizada](https://learn.microsoft.com/en-sg/WINDOWS-HARDWARE/DRIVERS/stream/frame-server-custom-media-source)
- [VCamSample](https://github-redirect.dependabot.com/smourier/VCamSample) y [VCamNetSample](https://github.imc.re/smourier/VCamNetSample) (ejemplos de referencia; no se copió código)
- [Smart App Control: firma de código](https://learn.microsoft.com/windows/apps/develop/smart-app-control/code-signing-for-smart-app-control) y [visión general](https://learn.microsoft.com/windows/apps/develop/smart-app-control/overview)
