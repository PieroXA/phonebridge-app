package com.phonebridge

import com.phonebridge.application.ConnectFailedException
import com.phonebridge.application.ConnectionOptions
import com.phonebridge.application.LinkException
import com.phonebridge.application.LinkSilentException
import com.phonebridge.application.PacketConnection
import com.phonebridge.application.PacketConnector
import com.phonebridge.application.StreamClosedException
import com.phonebridge.domain.StreamProtocol
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.CopyOnWriteArrayList
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit

/** Bytes del protocolo v1 para las pruebas (el formato real vive en `docs/protocol.md`). */
object TestPackets {
    fun hello(version: Int = 2): ByteArray =
        ByteBuffer.allocate(12).order(ByteOrder.LITTLE_ENDIAN)
            .put("PCSP".toByteArray()).put(version.toByte()).put(2).put(16).put(0).putInt(48000).array()

    /** Paquete de 10 ms cuyas muestras son un contador distinguible (detecta desalineaciones). */
    fun payload(seq: Int, frames: Int = 480): ByteArray {
        val b = ByteBuffer.allocate(frames * 4).order(ByteOrder.LITTLE_ENDIAN)
        for (i in 0 until frames * 2) b.putShort(((seq * 7919 + i * 31) % 30000 - 15000).toShort())
        return b.array()
    }

    fun packet(seq: Long, payload: ByteArray): ByteArray =
        ByteBuffer.allocate(12 + payload.size).order(ByteOrder.LITTLE_ENDIAN)
            .putInt(payload.size).putInt(seq.toInt()).putInt((seq * 10).toInt()).put(payload).array()
}

/** Trama de control de un pong (cabecera longitud 0 + cuerpo de 12 bytes). */
fun TestPackets.pongFrame(id: Long, clientTimeMs: Long, serverTimeMs: Long): ByteArray =
    ByteBuffer.allocate(24).order(ByteOrder.LITTLE_ENDIAN)
        .putInt(0).putInt(0).putInt(0)
        .putInt(id.toInt()).putInt(clientTimeMs.toInt()).putInt(serverTimeMs.toInt()).array()

/** Reloj manual: el tiempo solo avanza cuando la prueba lo dice (RTT exacto, sin dormir). */
class ManualClock(@Volatile var ms: Long = 1_000_000L) { fun now(): Long = ms }

/** Conexión en memoria: se alimenta con [send]; sin datos durante el timeout → [LinkSilentException]. */
class FakeConnection(private val readTimeoutMs: Long) : PacketConnection {
    private object EndOfStream

    private val queue = LinkedBlockingQueue<Any>()
    private var current = ByteArray(0)
    private var pos = 0
    @Volatile var closed = false
        private set

    fun send(bytes: ByteArray) { queue.put(bytes) }
    fun endOfStream() { queue.put(EndOfStream) }

    override fun readFully(buffer: ByteArray, offset: Int, length: Int) {
        var done = 0
        while (done < length) {
            if (pos >= current.size) {
                val item = queue.poll(readTimeoutMs, TimeUnit.MILLISECONDS)
                    ?: throw if (closed) StreamClosedException() else LinkSilentException()
                if (item === EndOfStream) throw StreamClosedException()
                current = item as ByteArray
                pos = 0
            }
            val n = minOf(length - done, current.size - pos)
            System.arraycopy(current, pos, buffer, offset + done, n)
            pos += n
            done += n
        }
    }

    /** Pings recibidos del receptor (id, hora del cliente). */
    val pings = CopyOnWriteArrayList<Pair<Long, Long>>()

    /**
     * Si se asigna, cada ping se contesta al instante con un pong que simula este retardo de red
     * (por turnos, repitiendo el último): el RTT que verá el receptor es exactamente ese.
     */
    @Volatile var pongDelaysMs: List<Long>? = null

    override fun write(data: ByteArray) {
        if (closed) throw LinkException("conexión cerrada")
        require(data.size == StreamProtocol.PING_SIZE && data[0] == 'P'.code.toByte()) { "no es un ping" }
        val b = ByteBuffer.wrap(data, 1, 8).order(ByteOrder.LITTLE_ENDIAN)
        val id = b.int.toLong() and 0xFFFFFFFFL
        val t = b.int.toLong() and 0xFFFFFFFFL
        pings.add(id to t)
        val delays = pongDelaysMs ?: return
        // El reloj del receptor es estático: devolver "t − retardo" da un RTT exacto sin importar
        // cuándo se lea el pong (no depende de la temporización de los hilos).
        val delay = delays[minOf(pings.size - 1, delays.size - 1)]
        send(TestPackets.pongFrame(id, (t - delay) and 0xFFFFFFFFL, serverTimeMs = 0))
    }

    override fun available(): Int =
        (current.size - pos) + queue.filterIsInstance<ByteArray>().sumOf { it.size }

    override fun close() {
        closed = true
        queue.put(EndOfStream) // desbloquea una lectura en curso
    }
}

/**
 * Conector en memoria. Las conexiones se pueden preparar antes de que el receptor conecte
 * ([prepare]) y los intentos se pueden hacer fallar ([failNext]).
 */
class FakeConnector : PacketConnector {
    val connections = CopyOnWriteArrayList<FakeConnection>()
    private val prepared = LinkedBlockingQueue<FakeConnection>()
    @Volatile var failNext = 0
    @Volatile var connectAttempts = 0
        private set

    fun prepare(readTimeoutMs: Long = 400): FakeConnection =
        FakeConnection(readTimeoutMs).also { prepared.put(it) }

    override fun connect(host: String, port: Int, options: ConnectionOptions): PacketConnection {
        connectAttempts++
        if (failNext > 0) { failNext--; throw ConnectFailedException("rechazado (prueba)") }
        val conn = prepared.poll() ?: FakeConnection(options.readTimeoutMs.toLong())
        connections.add(conn)
        return conn
    }
}

/** Políticas de latencia para pruebas. */
object TestLatency {
    /** Sin colchón y sin descarte: el receptor entrega todo tal cual (la mayoría de las pruebas). */
    val off = com.phonebridge.domain.LatencyPolicy(initialMs = 0, minMs = 0, maxMs = 0, marginMs = 100_000)

    /** Colchón fijo de [ms] sin descarte ni adaptación. */
    fun fixedCushion(ms: Int) = com.phonebridge.domain.LatencyPolicy(initialMs = ms, minMs = ms, maxMs = ms, marginMs = 100_000)
}
