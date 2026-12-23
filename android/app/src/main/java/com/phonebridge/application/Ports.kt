package com.phonebridge.application

import com.phonebridge.domain.LatencyPolicy
import com.phonebridge.domain.ThemeMode
import java.io.Closeable
import java.io.IOException

// Puertos de salida de la capa de aplicación. Los implementa infrastructure (sockets, AudioTrack,
// preferencias). Solo usan tipos del dominio o de la biblioteca estándar: nada de android.* ni java.net.

/** Destino de audio PCM (AudioTrack en producción). */
interface PcmSink {
    /** Empieza la reproducción (el búfer ya puede contener el colchón de silencio inicial). */
    fun play()

    /** Escribe todo el bloque, bloqueando si el búfer está lleno. Lanza IOException si falla. */
    fun write(data: ByteArray, offset: Int, length: Int)

    fun setVolume(volume: Float)

    /**
     * Tamaño del búfer interno en ms de audio (mejor esfuerzo; el dispositivo puede ajustarlo).
     * Importa porque el reproductor **no empieza a sonar hasta llenar este búfer**: debe ser como mucho
     * el umbral de descarte del receptor, o el audio se descartaría antes de poder llenarlo y nunca sonaría.
     */
    fun setBufferSizeMs(ms: Int)

    /** Frames ya escritos que todavía no han sonado (búfer pendiente de reproducir). */
    val bufferedFrames: Int

    /** Veces que la reproducción se quedó sin datos (acumulado). */
    val underrunCount: Int

    /** Libera el recurso. Seguro de llamar más de una vez. */
    fun release()
}

data class ConnectionOptions(
    val connectTimeoutMs: Int,
    /** Sin datos durante este tiempo = enlace muerto ([LinkSilentException]). */
    val readTimeoutMs: Int,
    val receiveBufferBytes: Int,
)

/** Conexión abierta hacia el PC. [close] es seguro desde cualquier hilo y desbloquea lecturas en curso. */
interface PacketConnection : Closeable {
    /**
     * Lee exactamente [length] bytes.
     * @throws LinkSilentException si no llega nada dentro del timeout.
     * @throws StreamClosedException si el PC cierra la conexión.
     * @throws LinkException para cualquier otro fallo de red.
     */
    fun readFully(buffer: ByteArray, offset: Int, length: Int)

    /** Envía bytes al PC (sondeos de latencia). @throws LinkException si falla. */
    fun write(data: ByteArray)

    /** Bytes ya recibidos y pendientes de leer (para detectar atascos). */
    fun available(): Int

    override fun close()
}

fun interface PacketConnector {
    /**
     * Conecta (bloquea hasta [ConnectionOptions.connectTimeoutMs]).
     * @throws ConnectFailedException si no se puede abrir la conexión.
     */
    fun connect(host: String, port: Int, options: ConnectionOptions): PacketConnection
}

/** Ajustes persistentes del usuario. */
interface SettingsStore {
    var host: String
    var port: String
    var volume: Float
    /** Aspecto de la app (el idioma lo guarda el sistema: ver `LanguageController`). */
    var themeMode: ThemeMode
}

// Errores de enlace con tipo propio: el receptor decide (reconectar, avisar) sin analizar textos.
open class LinkException(message: String, cause: Throwable? = null) : IOException(message, cause)
class ConnectFailedException(message: String, cause: Throwable? = null) : LinkException(message, cause)
class LinkSilentException(cause: Throwable? = null) : LinkException("sin datos", cause)
class StreamClosedException(cause: Throwable? = null) : LinkException("el PC cerró la conexión", cause)
class ProtocolViolationException(message: String) : LinkException(message)

data class ReceiverConfig(
    val connectTimeoutMs: Int = 3_000,
    /** El PC envía ≈100 paquetes/s (audio o silencio): 2 s sin datos = enlace muerto. */
    val readTimeoutMs: Int = 2_000,
    val backoffStartMs: Long = 500,
    val backoffMaxMs: Long = 3_000,
    /** Búfer adaptativo: colchón inicial, límites y reglas de subida/bajada (ver [LatencyPolicy]). */
    val latency: LatencyPolicy = LatencyPolicy(),
    val receiveBufferBytes: Int = 16 * 1024,
    val statsIntervalMs: Long = 250,
    /** Cada cuánto se mide el RTT con ping/pong (solo servidores v2). */
    val pingIntervalMs: Long = 1_000,
) {
    val connection: ConnectionOptions
        get() = ConnectionOptions(connectTimeoutMs, readTimeoutMs, receiveBufferBytes)
}
