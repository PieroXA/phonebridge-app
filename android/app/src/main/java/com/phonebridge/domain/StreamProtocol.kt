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

    /** [allowControl]: aceptar longitud 0 (trama de control), solo si el servidor habla v2. */
    fun parseHeader(data: ByteArray, allowControl: Boolean = false): PacketHeader? {
        if (data.size < PACKET_HEADER_SIZE) return null
        val buf = ByteBuffer.wrap(data, 0, PACKET_HEADER_SIZE).order(ByteOrder.LITTLE_ENDIAN)
        val length = buf.int.toLong() and UINT_MASK
        val seq = buf.int.toLong() and UINT_MASK
        val ts = buf.int.toLong() and UINT_MASK
        if (length > MAX_PAYLOAD_BYTES || (length == 0L && !allowControl)) return null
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
