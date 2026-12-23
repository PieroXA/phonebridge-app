package com.phonebridge.application

import com.phonebridge.domain.AudioStreamFormat
import com.phonebridge.domain.ConnectionState
import com.phonebridge.domain.LatencyTarget
import com.phonebridge.domain.LinkIssue
import com.phonebridge.domain.PacketHeader
import com.phonebridge.domain.ReceiverStats
import com.phonebridge.domain.RttWindow
import com.phonebridge.domain.StreamFunction
import com.phonebridge.domain.StreamHello
import com.phonebridge.domain.StreamProtocol
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/**
 * Caso de uso: conectar con el PC, reproducir el audio y, si el enlace se cae o se queda mudo,
 * reconectar con espera creciente hasta que se llame a [stop]. No conoce sockets ni AudioTrack:
 * recibe un [PacketConnector] y una fábrica de [PcmSink] (puertos).
 *
 * Decisiones de latencia:
 *  - Búfer adaptativo ([LatencyTarget]): se descarta audio entrante si lo acumulado supera el objetivo.
 *  - Tras un underrun sube el objetivo y se rehace el colchón con él.
 *
 * Cada [start] crea una sesión independiente: una sesión antigua que aún termina de cerrarse
 * jamás toca el estado de la nueva.
 *
 * @param workerInit se ejecuta al inicio del hilo de trabajo (p. ej. prioridad de audio en Android).
 * @param nowMs reloj monótono en ms; solo se usa para medir el RTT.
 */
class AudioReceiver(
    private val connector: PacketConnector,
    private val sinkFactory: (AudioStreamFormat, Float) -> PcmSink,
    private val config: ReceiverConfig = ReceiverConfig(),
    private val log: (String) -> Unit = {},
    private val workerInit: () -> Unit = {},
    private val nowMs: () -> Long = { System.nanoTime() / 1_000_000 },
) {
    private val _stats = MutableStateFlow(ReceiverStats())
    val stats: StateFlow<ReceiverStats> = _stats.asStateFlow()

    @Volatile private var volume = 1f
    @Volatile private var current: Session? = null
    private val lock = Any()

    val isActive: Boolean get() = current != null

    fun start(host: String, port: Int) {
        synchronized(lock) {
            if (current != null) return
            val session = Session(host, port)
            current = session
            _stats.value = ReceiverStats(ConnectionState.CONNECTING)
            Thread(session, "PhoneBridgeReceiver").apply { isDaemon = true }.start()
        }
    }

    fun stop() {
        val session: Session?
        synchronized(lock) {
            session = current
            current = null
        }
        if (session == null) return
        session.cancel()
        _stats.value = ReceiverStats(ConnectionState.IDLE)
    }

    /** Volumen propio de la app (0..1), independiente del volumen multimedia del teléfono. */
    fun setVolume(value: Float) {
        volume = value.coerceIn(0f, 1f)
        current?.applyVolume(volume)
    }

    private fun publish(session: Session, transform: (ReceiverStats) -> ReceiverStats) {
        synchronized(lock) {
            if (current === session) _stats.value = transform(_stats.value)
        }
    }

    private inner class Session(private val host: String, private val port: Int) : Runnable {
        @Volatile private var cancelled = false
        @Volatile private var connection: PacketConnection? = null
        @Volatile private var sink: PcmSink? = null
        @Volatile private var playing = false
        private val sleeper = Object()

        // Contadores acumulados de la sesión completa (sobreviven a las reconexiones).
        private var received = 0L
        private var lost = 0L
        private var skipped = 0L
        private var underruns = 0
        private var reconnects = 0
        private var sessionsPlayed = 0

        /** Lo aprendido (objetivo) sobrevive a las reconexiones: justo tras un corte hace falta el colchón alto. */
        private val latency = LatencyTarget(config.latency)

        fun cancel() {
            cancelled = true
            runCatching { connection?.close() }
            synchronized(sleeper) { sleeper.notifyAll() }
        }

        fun applyVolume(v: Float) {
            runCatching { sink?.setVolume(v) }
        }

        override fun run() {
            runCatching(workerInit)
            var backoff = config.backoffStartMs
            var everPlayed = false
            while (!cancelled) {
                playing = false
                try {
                    runConnection()
                } catch (e: Exception) {
                    if (!cancelled) log("Conexión terminada: ${e.javaClass.simpleName}: ${e.message}")
                    publishLoss(e)
                }
                if (cancelled) break
                if (playing) { // llegó a reproducir: el próximo intento es inmediato, no con backoff largo
                    everPlayed = true
                    backoff = config.backoffStartMs
                }
                publish(this) {
                    it.copy(
                        state = ConnectionState.RECONNECTING,
                        format = null,
                        rttMedianMs = null, rttP95Ms = null, bufferedMs = 0, targetMs = 0,
                    )
                }
                sleepInterruptibly(backoff)
                backoff = minOf(backoff * 2, config.backoffMaxMs)
            }
            if (everPlayed) log("Sesión finalizada")
        }

        private fun publishLoss(e: Exception) {
            val issue = when (e) {
                is LinkSilentException -> LinkIssue.NO_DATA
                is ConnectFailedException -> LinkIssue.CONNECT_FAILED
                is StreamClosedException -> LinkIssue.PEER_CLOSED
                is ProtocolViolationException -> LinkIssue.PROTOCOL
                else -> LinkIssue.OTHER
            }
            publish(this) { it.copy(issue = issue, detail = e.message ?: e.javaClass.simpleName) }
        }

        private fun sleepInterruptibly(ms: Long) {
            val end = System.nanoTime() + ms * 1_000_000
            synchronized(sleeper) {
                while (!cancelled) {
                    val left = (end - System.nanoTime()) / 1_000_000
                    if (left <= 0) return
                    sleeper.wait(left)
                }
            }
        }

        /** Una conexión completa; termina siempre con excepción salvo cancelación. */
        private fun runConnection() {
            if (cancelled) return
            val conn = connector.connect(host, port, config.connection)
            connection = conn
            var track: PcmSink? = null
            try {
                if (cancelled) return

                val hello = ByteArray(StreamProtocol.HELLO_SIZE)
                conn.readFully(hello, 0, hello.size)
                val streamHello = StreamProtocol.parseHello(hello)
                    ?: throw ProtocolViolationException("El servidor no habla el protocolo de PhoneBridge")
                if (streamHello.function != StreamFunction.SPEAKER) {
                    throw ProtocolViolationException("El servidor respondió con una función que no es la bocina")
                }
                val format = streamHello.format

                track = sinkFactory(format, volume)
                sink = track
                latency.onNewConnection()
                track.setBufferSizeMs(latency.targetMs) // el colchón inicial llena justo el búfer: arranca ya
                val silence = silenceFor(format, latency.targetMs)
                if (silence.isNotEmpty()) track.write(silence, 0, silence.size) // colchón inicial
                track.play()
                playing = true
                // "Reconexión" = volver a reproducir tras haber reproducido antes (no cuenta intentos fallidos).
                if (sessionsPlayed++ > 0) reconnects++

                publish(this) {
                    it.copy(state = ConnectionState.PLAYING, issue = LinkIssue.NONE, detail = null,
                        format = format, reconnects = reconnects, targetMs = latency.targetMs)
                }
                log("Reproduciendo: $format")

                playLoop(conn, track, streamHello)
            } finally {
                sink = null
                runCatching { conn.close() }
                runCatching { track?.release() }
                if (connection === conn) connection = null
            }
        }

        /** Silencio de [ms]: el colchón que absorbe los baches de red. */
        private fun silenceFor(format: AudioStreamFormat, ms: Int) =
            ByteArray(maxOf(0, format.sampleRate * ms / 1000) * format.bytesPerFrame)

        private fun playLoop(conn: PacketConnection, track: PcmSink, hello: StreamHello) {
            val format = hello.format
            val header = ByteArray(StreamProtocol.PACKET_HEADER_SIZE)
            val pongBody = ByteArray(StreamProtocol.PONG_BODY_SIZE)
            var payload = ByteArray(4096)
            var expectedSeq = -1L
            var knownUnderruns = track.underrunCount
            var cushionPending = false
            var lastPublish = System.nanoTime()
            val rtt = RttWindow()
            var pingId = 0L
            var lastPing = System.nanoTime()

            // DESVIACIÓN rt-hot-path: el ping (9 bytes, 1 por segundo) se escribe en el hilo de reproducción.
            // Motivo: no puede llenar el búfer de envío del socket y un enlace muerto lo detecta antes el
            // timeout de lectura (2 s); un hilo de envío propio añadiría complejidad sin beneficio medible.
            fun sendPing() {
                lastPing = System.nanoTime()
                conn.write(StreamProtocol.encodePing(pingId++, nowMs()))
            }

            /** Audio recibido que aún no ha sonado: lo del AudioTrack + lo que espera en la conexión. */
            fun bufferedMs(): Int {
                val frames = track.bufferedFrames + conn.available() / format.bytesPerFrame
                return (frames * 1000L / format.sampleRate).toInt()
            }

            // El AudioTrack no suena hasta llenar su búfer: su tamaño sigue al objetivo (≤ umbral de descarte,
            // objetivo + margen), así siempre se puede llenar sin que el descarte se lo impida.
            var bufferMs = latency.targetMs
            fun syncSinkBuffer() {
                if (latency.targetMs != bufferMs) {
                    bufferMs = latency.targetMs
                    track.setBufferSizeMs(bufferMs)
                }
            }

            fun publishStats() = publishCounters(bufferedMs(), latency.targetMs, rtt.median(), rtt.p95())

            try {
                if (hello.supportsPing) sendPing() // primera medida sin esperar al intervalo
                while (!cancelled) {
                    conn.readFully(header, 0, header.size)
                    val h: PacketHeader = StreamProtocol.parseHeader(header, allowControl = hello.supportsPing)
                        ?: throw ProtocolViolationException("Cabecera de paquete inválida (protocolo)")
                    if (h.isControl) { // respuesta a un ping: no es audio ni cuenta como paquete
                        conn.readFully(pongBody, 0, pongBody.size)
                        val pong = StreamProtocol.parsePongBody(pongBody)
                            ?: throw ProtocolViolationException("Respuesta de control inválida (protocolo)")
                        val ms = StreamProtocol.elapsedMs(nowMs(), pong.clientTimeMs)
                        if (ms < MAX_PLAUSIBLE_RTT_MS) rtt.add(ms.toInt())
                        continue
                    }
                    if (h.payloadLength % format.bytesPerFrame != 0)
                        throw ProtocolViolationException("Paquete desalineado (${h.payloadLength} bytes)")
                    if (h.payloadLength > payload.size) payload = ByteArray(h.payloadLength)
                    conn.readFully(payload, 0, h.payloadLength)
                    received++

                    if (expectedSeq >= 0 && h.sequence != expectedSeq) {
                        val gap = (h.sequence - expectedSeq) and 0xFFFFFFFFL
                        if (gap in 1..1_000_000) lost += gap
                    }
                    expectedSeq = (h.sequence + 1) and 0xFFFFFFFFL

                    // Búfer adaptativo: lo acumulado (AudioTrack + conexión) no puede crecer sin límite. Tras
                    // un atasco o al conectar llega audio viejo; se descarta lo entrante hasta volver al
                    // objetivo (lo ya escrito en el AudioTrack no se puede sacar, pero así baja 10 ms por paquete).
                    val u = track.underrunCount // se mira antes de decidir: un corte durante un descarte cuenta igual
                    if (u != knownUnderruns) {
                        underruns += u - knownUnderruns
                        knownUnderruns = u
                        latency.onUnderrun() // el búfer se vació: hace falta más colchón
                        cushionPending = true
                        syncSinkBuffer()
                    }
                    if (latency.shouldSkip(bufferedMs())) {
                        skipped++ // descartar no es "calma": no cuenta para bajar el objetivo
                    } else {
                        track.write(payload, 0, h.payloadLength)
                        latency.onPacket()
                        syncSinkBuffer() // la calma puede haber bajado el objetivo
                        if (cushionPending) {
                            cushionPending = false
                            // Solo lo que falta hasta el objetivo: el audio real que ya espera cuenta como colchón.
                            val missingMs = latency.targetMs - bufferedMs()
                            val silence = silenceFor(format, missingMs)
                            if (silence.isNotEmpty()) track.write(silence, 0, silence.size)
                        }
                    }

                    val now = System.nanoTime()
                    if (hello.supportsPing && now - lastPing >= config.pingIntervalMs * 1_000_000) sendPing()
                    if (now - lastPublish >= config.statsIntervalMs * 1_000_000) {
                        lastPublish = now
                        publishStats()
                    }
                }
            } finally {
                publishStats() // cifras finales, aunque el enlace se corte justo tras una ráfaga
            }
        }

        private fun publishCounters(bufferedMs: Int, targetMs: Int, rttMedianMs: Int?, rttP95Ms: Int?) = publish(this) {
            it.copy(packetsReceived = received, packetsLost = lost,
                packetsSkipped = skipped, underruns = underruns,
                bufferedMs = bufferedMs, targetMs = targetMs, rttMedianMs = rttMedianMs, rttP95Ms = rttP95Ms)
        }
    }

    private companion object {
        /** Un "RTT" mayor que esto es basura (reloj envuelto o eco de otra sesión), no una medida. */
        const val MAX_PLAUSIBLE_RTT_MS = 60_000L
    }
}
