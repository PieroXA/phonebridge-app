# Protocolo de transporte

**Versión actual: 4** (cámara, aprobada 2026-12-23, INI-07; ver [Cámara](#cámara-teléfono--pc-v4)). La bocina sigue en
v2 (aprobada 2026-12-11, Fase 2a); la v3 (formato aprobado 2026-12-12, INI-06) añadió la declaración de **función**
(ver [Funciones](#funciones-v3)) y el micrófono la usa. TCP, puerto `48123`, todo en
little-endian, sin cifrado ni autenticación.

Implementaciones que deben mantenerse **idénticas** (hay bytes de referencia compartidos en las pruebas de ambos lados):

- Windows: `desktop/src/domain/StreamProtocol.cs`
- Android: `android/app/src/main/java/com/phonebridge/domain/StreamProtocol.kt`

## Saludo (servidor → cliente, una vez, 12 bytes)

| Bytes | Campo | Valor |
|---|---|---|
| 0–3 | magic | `"PCSP"` |
| 4 | versión | `2` (el servidor siempre envía la suya) |
| 5 | canales | 1 o 2 (hoy 2) |
| 6 | bits por muestra | 16 |
| 7 | función (v3) / reservado (v1, v2) | v1/v2: siempre 0 y se ignora al leer. v3: `0` bocina, `1` micrófono; otro valor es inválido |
| 8–11 | frecuencia (u32) | hoy 48000 |

El cliente rechaza el saludo si el magic no coincide, si la versión no está en **1..3**, o si los valores son
inválidos (frecuencia fuera de 8000–192000, bits ≠ 16, canales fuera de 1–2). Un servidor ajeno (p. ej. HTTP)
se detecta aquí y no se crea ningún `AudioTrack`. Un cliente v2 acepta servidores v1 (sin medición de latencia);
un cliente v1 rechaza el saludo v2 (mensaje de error claro, regla de cambio 3).

## Funciones (v3)

Un mismo puerto atiende varias funciones, **una conexión por función** (sonar y hablar a la vez usan dos sockets).
El saludo de 12 bytes de arriba se usa en **ambos sentidos**:

- **Bocina (sin cambios):** el servidor envía su saludo **v2** al conectar. Un cliente v1/v2 no envía nada.
- **Otra función (micrófono):** el cliente habla primero con un saludo **v3** (byte 7 = función, canales y frecuencia
  que quiere enviar). El servidor responde con un saludo v3 igual si lo acepta, o cierra la conexión si no puede
  (función ocupada, formato no soportado). Después el audio fluye con la misma cabecera de 12 bytes (longitud,
  secuencia, marca de tiempo) **en el sentido del cliente al servidor**.
- **Cliente heredado:** al aceptar una conexión, el servidor espera `LegacyClientGraceMs` = **300 ms** el saludo del
  cliente. Si llegan 12 bytes que empiezan por `"PCSP"` es un saludo v3; si no llega nada, trata la conexión como
  bocina y envía el saludo v2 como siempre. (Un ping `'P'` nunca puede llegar antes del saludo del servidor, así que
  no hay ambigüedad en esos primeros bytes.)
- **Saludo tardío:** la distinción por tiempo es inevitable con clientes v1/v2 (no dicen nada). Si un saludo v3 llega
  pasada la espera (equipo o red muy cargados), el servidor ya trató la conexión como bocina y le respondió con el
  saludo v2. Por eso **el cliente de micrófono debe comprobar que la respuesta es de su función** (v3, micrófono) y, si
  no lo es, cerrar y reintentar.
- **Compatibilidad hacia atrás:** un servidor v2 viejo interpreta una `P` inicial como un ping y cierra la sesión si lo
  que sigue no cuadra. Por eso **un cliente solo envía saludo v3 para funciones nuevas (micrófono)**, nunca para la
  bocina: así un teléfono nuevo sigue funcionando con un PC viejo (la bocina) y el PC viejo simplemente no ofrece
  micrófono. Un cliente de bocina que reciba un saludo de otra función lo rechaza.

### Micrófono (teléfono → PC)

- **Formato fijo:** PCM16, **48 kHz, mono** (`AudioStreamFormat.Microphone`). El servidor rechaza (cierra) un saludo con
  otro formato.
- **Aceptación:** el servidor solo acepta el micrófono si el usuario lo activó en la app de Windows
  (`AcceptMicrophone`); si no, cierra la conexión sin responder (el protocolo no autentica y no se deja que un equipo
  ajeno haga sonar audio). Una conexión de micrófono nueva reemplaza a la anterior.
- **Flujo:** tras el saludo de aceptación (v3, función micrófono) el cliente envía tramas con la misma cabecera de 12
  bytes (longitud > 0, secuencia +1 por paquete, marca de tiempo en ms) y el payload PCM. El servidor **no envía nada
  más** en esa conexión. Longitud 0 o > 64 KiB termina la sesión.
- **Pérdidas y orden:** un salto de secuencia se cuenta como paquetes perdidos; uno repetido o atrasado se descarta
  (no se reproduce fuera de orden); un payload que no sea múltiplo de un frame (2 bytes) se descarta. La primera
  secuencia de una conexión puede ser cualquiera.
- **Enlace muerto:** 3 s sin bytes del teléfono terminan la sesión (el teléfono envía sin parar).

### Cámara (teléfono → PC, v4)

Calidad primero: H.264 por hardware del teléfono, a la resolución y fps más altos que soporte. Aprobado el 2026-12-23
(INI-07). **Solo el dominio está implementado**; la captura (Android) y el servidor (Windows) llegan en los siguientes PR.

- **Saludo de cámara (24 bytes)**, el cliente habla primero y el servidor responde con el mismo si acepta (o cierra):

| Bytes | Campo | Valor |
|---|---|---|
| 0–3 | magic | `"PCSP"` |
| 4 | versión | `4` |
| 5–6 | canales, bits | `0`, `0` (el audio no aplica) |
| 7 | función | `2` (cámara) |
| 8–11 | frecuencia | `0` |
| 12 | códec | `1` = H.264 Annex B |
| 13 | reservado | `0` |
| 14–15 | ancho (u16) | par, 16–7680 |
| 16–17 | alto (u16) | par, 16–4320 |
| 18–19 | fotogramas por segundo (u16) | 1–120 |
| 20–23 | bitrate en kbps (u32) | 100–200000 |

  El servidor lee 12 bytes, reconoce la cabecera de cámara (`"PCSP"`, versión 4, función 2) y lee los 12 de vídeo que
  faltan. Un saludo con cualquier campo fuera de rango, con audio distinto de 0 o con el reservado distinto de 0 se
  rechaza. **No es un saludo de audio**: el analizador de audio (v1–v3) lo rechaza, y un servidor v3 cierra la conexión
  (saludo inválido). La bocina y el micrófono no cambian.
- **Paquetes de vídeo:** la misma cabecera de 12 bytes (longitud, secuencia +1 por fotograma, marca de tiempo en ms) y
  un fotograma H.264 completo (Annex B, `00 00 01`) como payload. Longitud 0 o > **4 MiB** termina la sesión.
- **Fotograma clave:** el receptor lo reconoce por la primera NAL de imagen (tipo 5 = IDR, tipo 1 = no; SPS/PPS/SEI se
  saltan). Un salto de secuencia obliga a descartar hasta el siguiente IDR.
- **Petición de fotograma clave (PC → teléfono):** un solo byte `'K'` (`0x4B`). El teléfono responde con un IDR
  (con SPS/PPS) lo antes posible. El PC la envía al conectar y tras un descarte. Con ella el teléfono puede usar un GOP
  largo y dedicar el bitrate a la imagen en vez de a fotogramas clave periódicos.
- **Enlace muerto:** 3 s sin bytes del teléfono terminan la sesión.

*(La cabecera, el silencio sintético, los ping/pong y las invariantes de abajo describen la bocina.)*

## Tramas del servidor al cliente (continuo)

Cada trama empieza con una cabecera de 12 bytes:

| Bytes | Campo | Notas |
|---|---|---|
| 0–3 | longitud del payload (u32) | **> 0**: trama de audio (múltiplo del tamaño de frame; ≤ 65536). **= 0**: trama de control (solo v2) |
| 4–7 | secuencia (u32) | audio: +1 por paquete **generado**; un salto = paquetes descartados por el emisor. Control: 0 |
| 8–11 | marca de tiempo del stream, ms (u32) | audio: desde que arrancó el pipeline. Control: 0 |

- **Audio** (longitud > 0): sigue el payload PCM16 entrelazado (hoy 1920 bytes = 480 frames = 10 ms).
- **Control** (longitud = 0): sigue un cuerpo de 12 bytes = **Pong**:

| Bytes del cuerpo | Campo |
|---|---|
| 0–3 | id del ping (u32), eco |
| 4–7 | hora del cliente (u32 ms), eco |
| 8–11 | hora del servidor (u32 ms desde que arrancó el servidor) |

Las tramas de control no consumen secuencia ni cuentan como paquetes de audio. Un servidor v1 nunca las envía:
si un cliente recibe una de un servidor v1, es una violación de protocolo.

## Mensajes del cliente al servidor (solo v2, opcionales)

**Ping**, 9 bytes: `'P'` (0x50) | id (u32) | hora del cliente en ms (u32, reloj monótono del cliente; solo se devuelve).

El servidor contesta con un Pong **dentro del mismo flujo y en la misma cola que el audio**, por lo que el RTT
incluye la espera real en cola del servidor (es parte de la latencia que se quiere medir). El cliente calcula
`RTT = ahora − eco_hora_cliente` (aritmética u32 con vuelta). Un cliente que no envía nada (v1) funciona igual.
Si el servidor recibe bytes que no son un ping válido, cierra la sesión.

## Invariantes

- El flujo es continuo: si Windows no reproduce nada, el emisor envía **silencio sintético** a ritmo real
  (tras 100 ms sin datos). El receptor interpreta 2 s sin bytes como enlace muerto y reconecta.
- El emisor mantiene cola acotada por cliente y descarta lo **más antiguo** si el cliente no consume
  (un Pong también puede descartarse: esa medida simplemente se pierde).
- Un solo cliente **por función** a la vez: uno nuevo de la misma función reemplaza al anterior (la bocina y el
  micrófono no se estorban).
- La secuencia nunca se reinicia dentro de una conexión; entre conexiones la primera secuencia puede ser cualquiera.
- Si el cliente cierra su lado de escritura o envía basura, el servidor termina la sesión.

## Reglas de cambio

1. Cualquier cambio de formato incrementa la **versión** y se decide **preguntando** (ver `workflow.md`).
2. Se actualizan las dos implementaciones y sus pruebas en el mismo cambio.
3. Un servidor nuevo no debe romper a un cliente viejo sin un mensaje de error claro ("versión no soportada").
4. Candidatos futuros (no aprobados): códec Opus (Fase 2c), descubrimiento por UDP (Fase 3).

## Historial

- **v4 (2026-12-23):** saludo de cámara de 24 bytes (función 2), paquetes de vídeo de hasta 4 MiB y petición de
  fotograma clave `'K'`. Solo dominio implementado (INI-07 PR 3). Un saludo v4 no es de audio: los analizadores v1–v3
  lo rechazan. La bocina sigue en v2 y el micrófono en v3.
- **v3 (2026-12-12):** el byte 7 del saludo pasa de «reservado» a **función** (0 bocina, 1 micrófono) y el saludo
  puede ir también del cliente al servidor. La bocina sigue hablando v2 sin cambios. Solo el dominio está implementado
  (`StreamHello`, `StreamFunction`); el servidor y los clientes de micrófono llegan en los siguientes PR de INI-06.
- **v2 (2026-12-11):** ping/pong con trama de control de longitud 0 para medir RTT. El ping mide 9 bytes
  (`'P'` + 2×u32); la propuesta aprobada decía 13 por error de cuenta.
- **v1:** saludo + paquetes de audio.
