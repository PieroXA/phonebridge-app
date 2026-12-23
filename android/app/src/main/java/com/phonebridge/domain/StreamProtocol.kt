package com.phonebridge.domain

import java.nio.ByteBuffer
import java.nio.ByteOrder

data class AudioStreamFormat(val sampleRate: Int, val channels: Int, val bitsPerSample: Int) {
    val bytesPerFrame: Int get() = channels * bitsPerSample / 8
}

/** Función de la conexión (protocolo v3): qué herramienta usa este socket. [code] es el byte 7 del saludo. */
enum class StreamFunction(val code: Int) {
    /** Audio del PC al teléfono (la única función hasta la v2). */
    SPEAKER(0),
    /** Audio del teléfono al PC. */
    MICROPHONE(1);

    companion object {
        fun fromCode(code: Int): StreamFunction? = entries.firstOrNull { it.code == code }
    }
}

/** Saludo interpretado: formato de audio, versión del protocolo que habla quien lo envía y función de la conexión. */
data class StreamHello(
    val format: AudioStreamFormat,
    val version: Int,
    val function: StreamFunction = StreamFunction.SPEAKER,
) {
    /** Los servidores v1 no entienden el sondeo de latencia. */
    val supportsPing: Boolean get() = version >= 2
}

/** Códec del vídeo de la cámara (protocolo v4). [code] es el byte 12 del saludo de cámara. */
enum class VideoCodec(val code: Int) {
    /** H.264 en formato Annex B (códigos de inicio 00 00 01), un fotograma por paquete. */
    H264(1);

    companion object {
        fun fromCode(code: Int): VideoCodec? = entries.firstOrNull { it.code == code }
    }
}

/** Formato del vídeo que el teléfono declara en el saludo de cámara. Ancho y alto pares (requisito de H.264). */
data class VideoStreamFormat(val codec: VideoCodec, val width: Int, val height: Int, val fps: Int, val bitrateKbps: Int)

/** Cabecera de trama. [payloadLength] == 0 es una trama de control (solo v2): un [Pong]. */
data class PacketHeader(val payloadLength: Int, val sequence: Long, val timestampMs: Long) {
    val isControl: Boolean get() = payloadLength == 0
}

/** Respuesta del servidor a un ping: eco del id y de la hora del cliente. Los tiempos son u32 (Long sin signo). */
data class Pong(val id: Long, val clientTimeMs: Long, val serverTimeMs: Long)

/**
 * Protocolo de transporte v3 (little-endian). Debe mantenerse idéntico a
 * desktop/src/domain/StreamProtocol.cs (ver docs/protocol.md).
 *
 * Saludo (12 bytes, en ambos sentidos): "PCSP" | versión u8 (1, 2 o 3) | canales u8 | bits u8 |
 *   función u8 (v3: 0 bocina, 1 micrófono; en v1/v2 era «reservado», siempre 0) | sampleRate u32
 * La bocina no cambia: el servidor envía su saludo v2 al conectar. Para otra función el cliente habla primero con
 * un saludo v3 ([encodeHello] con función) y el servidor responde con otro v3 que acepta; un servidor que en
 * [LEGACY_CLIENT_GRACE_MS] no recibe nada trata la conexión como bocina (clientes v1/v2).
 * Trama: longitud u32 | secuencia u32 | marca de tiempo ms u32 | payload PCM16 entrelazado
 *   longitud 0 = trama de control (v2): sigue el cuerpo de un Pong de 12 bytes (id u32 | eco t_cliente u32 | t_servidor u32)
 * Ping (cliente → servidor, 9 bytes): 'P' | id u32 | t_cliente u32
 */
object StreamProtocol {
    /** Versión del saludo de la bocina (sin cambios desde la v2). */
    const val VERSION = 2
    /** Versión de los saludos que declaran función (cliente → servidor y aceptación del servidor). */
    const val FUNCTION_VERSION = 3
    const val MIN_SUPPORTED_VERSION = 1
    const val MAX_SUPPORTED_VERSION = FUNCTION_VERSION
    /** Espera del servidor al saludo del cliente antes de tratarlo como un cliente v1/v2 (bocina). */
    const val LEGACY_CLIENT_GRACE_MS = 300
    const val HELLO_SIZE = 12
    const val PACKET_HEADER_SIZE = 12
    const val MAX_PAYLOAD_BYTES = 64 * 1024

    // --- Cámara (v4, INI-07): teléfono → PC. Ver docs/protocol.md ---

    /** Versión del saludo de cámara. No es un saludo de audio: [parseHello] la rechaza. */
    const val CAMERA_VERSION = 4
    /** Valor del byte 7 del saludo de cámara. */
    const val CAMERA_FUNCTION_CODE = 2
    /** Saludo de cámara: los 12 bytes de siempre (audio a 0) + 12 bytes de vídeo. */
    const val CAMERA_HELLO_SIZE = HELLO_SIZE + 12
    /** Un fotograma clave de 1080p supera con facilidad los 64 KiB del audio. */
    const val MAX_VIDEO_PAYLOAD_BYTES = 4 * 1024 * 1024
    /** PC → teléfono: «envía un fotograma clave (IDR) ya». Un solo byte, sin cuerpo. */
    const val KEYFRAME_REQUEST_MARKER = 'K'.code
    const val KEYFRAME_REQUEST_SIZE = 1

    private const val MIN_VIDEO_SIDE = 16
    private const val MAX_VIDEO_WIDTH = 7680
    private const val MAX_VIDEO_HEIGHT = 4320
    private const val MIN_FPS = 1
    private const val MAX_FPS = 120
    private const val MIN_BITRATE_KBPS = 100L
    private const val MAX_BITRATE_KBPS = 200_000L

    const val PING_SIZE = 9
    const val PONG_BODY_SIZE = 12

    private const val UINT_MASK = 0xFFFFFFFFL
    private val MAGIC = byteArrayOf('P'.code.toByte(), 'C'.code.toByte(), 'S'.code.toByte(), 'P'.code.toByte())

    /** Saludo v3 que declara la función: el que el cliente envía primero (el servidor responde con otro igual). */
    fun encodeHello(format: AudioStreamFormat, function: StreamFunction): ByteArray =
        ByteBuffer.allocate(HELLO_SIZE).order(ByteOrder.LITTLE_ENDIAN)
            .put(MAGIC).put(FUNCTION_VERSION.toByte()).put(format.channels.toByte()).put(format.bitsPerSample.toByte())
            .put(function.code.toByte()).putInt(format.sampleRate).array()

    /**
     * Interpreta un saludo de cualquier versión (1–3). En v1/v2 el byte 7 es «reservado» y se ignora (= bocina);
     * en v3 debe ser una función conocida.
     */
    fun parseHello(data: ByteArray): StreamHello? {
        if (data.size < HELLO_SIZE) return null
        for (i in 0..3) if (data[i] != MAGIC[i]) return null
        val version = data[4].toInt()
        if (version !in MIN_SUPPORTED_VERSION..MAX_SUPPORTED_VERSION) return null
        val function = if (version >= FUNCTION_VERSION) {
            StreamFunction.fromCode(data[7].toInt() and 0xFF) ?: return null
        } else {
            StreamFunction.SPEAKER
        }
        val rate = ByteBuffer.wrap(data, 8, 4).order(ByteOrder.LITTLE_ENDIAN).int
        val format = AudioStreamFormat(rate, data[5].toInt() and 0xFF, data[6].toInt() and 0xFF)
        val valid = rate in 8_000..192_000 && format.bitsPerSample == 16 && format.channels in 1..2
        return if (valid) StreamHello(format, version, function) else null
    }

    /**
     * Saludo de cámara (24 bytes, cliente → servidor y aceptación servidor → cliente):
     *   [0..11]  "PCSP", versión 4, canales 0, bits 0, función 2, frecuencia 0 (el audio no aplica)
     *   [12] códec (1 = H.264) | [13] reservado, 0 | [14..15] ancho u16 | [16..17] alto u16 |
     *   [18..19] fotogramas por segundo u16 | [20..23] bitrate en kbps u32
     */
    fun encodeCameraHello(format: VideoStreamFormat): ByteArray =
        ByteBuffer.allocate(CAMERA_HELLO_SIZE).order(ByteOrder.LITTLE_ENDIAN)
            .put(MAGIC).put(CAMERA_VERSION.toByte()).put(0).put(0).put(CAMERA_FUNCTION_CODE.toByte()).putInt(0)
            .put(format.codec.code.toByte()).put(0)
            .putShort(format.width.toShort()).putShort(format.height.toShort()).putShort(format.fps.toShort())
            .putInt(format.bitrateKbps).array()

    /** Interpreta el saludo de cámara completo. Estricto: audio a 0, reservado a 0, rangos sensatos, medidas pares. */
    fun parseCameraHello(data: ByteArray): VideoStreamFormat? {
        if (data.size < CAMERA_HELLO_SIZE) return null
        for (i in 0..3) if (data[i] != MAGIC[i]) return null
        if (data[4].toInt() != CAMERA_VERSION || data[7].toInt() != CAMERA_FUNCTION_CODE) return null
        val buf = ByteBuffer.wrap(data, 0, CAMERA_HELLO_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        if (data[5].toInt() != 0 || data[6].toInt() != 0 || buf.getInt(8) != 0) return null
        val codec = VideoCodec.fromCode(data[12].toInt() and 0xFF) ?: return null
        if (data[13].toInt() != 0) return null
        val width = buf.getShort(14).toInt() and 0xFFFF
        val height = buf.getShort(16).toInt() and 0xFFFF
        val fps = buf.getShort(18).toInt() and 0xFFFF
        val bitrate = buf.getInt(20).toLong() and UINT_MASK
        val valid = width in MIN_VIDEO_SIDE..MAX_VIDEO_WIDTH && height in MIN_VIDEO_SIDE..MAX_VIDEO_HEIGHT &&
            width % 2 == 0 && height % 2 == 0 && fps in MIN_FPS..MAX_FPS &&
            bitrate in MIN_BITRATE_KBPS..MAX_BITRATE_KBPS
        return if (valid) VideoStreamFormat(codec, width, height, fps, bitrate.toInt()) else null
    }

    /** Cabecera de un paquete de VÍDEO (longitud 1..[MAX_VIDEO_PAYLOAD_BYTES]); mismo formato de 12 bytes. */
    fun parseVideoHeader(data: ByteArray): PacketHeader? = readHeader(data, MAX_VIDEO_PAYLOAD_BYTES, allowControl = false)

    /** Cabecera de un paquete de vídeo que el teléfono envía: longitud, secuencia y marca de tiempo en ms. */
    fun encodeVideoHeader(payloadLength: Int, sequence: Long, timestampMs: Long): ByteArray =
        ByteBuffer.allocate(PACKET_HEADER_SIZE).order(ByteOrder.LITTLE_ENDIAN)
            .putInt(payloadLength).putInt(sequence.toInt()).putInt(timestampMs.toInt()).array()

    fun parseKeyframeRequest(data: ByteArray): Boolean =
        data.size >= KEYFRAME_REQUEST_SIZE && (data[0].toInt() and 0xFF) == KEYFRAME_REQUEST_MARKER

    /**
     * ¿Este fotograma H.264 (Annex B) es un fotograma clave (IDR)? Decide la primera NAL de imagen: tipo 5 = sí,
     * tipo 1 = no. SPS, PPS, SEI y delimitadores (7, 8, 6, 9) se saltan. Sin NAL de imagen = no.
     */
    fun isH264Keyframe(annexB: ByteArray): Boolean {
        var i = 0
        while (i + 3 < annexB.size) {
            if (annexB[i].toInt() == 0 && annexB[i + 1].toInt() == 0 && annexB[i + 2].toInt() == 1) {
                when (annexB[i + 3].toInt() and 0x1F) {
                    5 -> return true
                    1 -> return false
                }
                i += 3 // pasa el código de inicio y la cabecera de la NAL
            } else {
                i++
            }
        }
        return false
    }

    /** [allowControl]: aceptar longitud 0 (trama de control), solo si el servidor habla v2. */
    fun parseHeader(data: ByteArray, allowControl: Boolean = false): PacketHeader? =
        readHeader(data, MAX_PAYLOAD_BYTES, allowControl)

    private fun readHeader(data: ByteArray, maxPayload: Int, allowControl: Boolean): PacketHeader? {
        if (data.size < PACKET_HEADER_SIZE) return null
        val buf = ByteBuffer.wrap(data, 0, PACKET_HEADER_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        val length = buf.int.toLong() and UINT_MASK
        val seq = buf.int.toLong() and UINT_MASK
        val ts = buf.int.toLong() and UINT_MASK
        if (length > maxPayload || (length == 0L && !allowControl)) return null
        return PacketHeader(length.toInt(), seq, ts)
    }

    /** [clientTimeMs] se trunca a 32 bits (el servidor solo lo devuelve). */
    fun encodePing(id: Long, clientTimeMs: Long): ByteArray =
        ByteBuffer.allocate(PING_SIZE).order(ByteOrder.LITTLE_ENDIAN)
            .put('P'.code.toByte()).putInt(id.toInt()).putInt(clientTimeMs.toInt()).array()

    fun parsePongBody(data: ByteArray): Pong? {
        if (data.size < PONG_BODY_SIZE) return null
        val buf = ByteBuffer.wrap(data, 0, PONG_BODY_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        return Pong(buf.int.toLong() and UINT_MASK, buf.int.toLong() and UINT_MASK, buf.int.toLong() and UINT_MASK)
    }

    /** Diferencia de relojes u32 con vuelta (wrap): `now - then` en ms. */
    fun elapsedMs(nowMs: Long, thenMs: Long): Long = (nowMs - thenMs) and UINT_MASK
}
