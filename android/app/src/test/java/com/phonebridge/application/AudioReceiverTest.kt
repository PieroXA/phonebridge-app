package com.phonebridge.application

import com.phonebridge.FakeConnection
import com.phonebridge.FakeConnector
import com.phonebridge.FakeSink
import com.phonebridge.ManualClock
import com.phonebridge.TestLatency
import com.phonebridge.TestPackets
import com.phonebridge.pongFrame
import com.phonebridge.TestPackets.hello
import com.phonebridge.TestPackets.packet
import com.phonebridge.TestPackets.payload
import com.phonebridge.domain.ConnectionState
import com.phonebridge.domain.LatencyPolicy
import com.phonebridge.domain.AudioStreamFormat
import com.phonebridge.domain.LinkIssue
import com.phonebridge.domain.StreamFunction
import com.phonebridge.domain.StreamProtocol
import org.junit.After
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.io.ByteArrayOutputStream
import java.util.concurrent.CopyOnWriteArrayList

/** Receptor sin sockets ni AudioTrack: puertos falsos en memoria, rápido y determinista. */
class AudioReceiverTest {
    private val connector = FakeConnector()
    private val sinks = CopyOnWriteArrayList<FakeSink>()
    private var receiver: AudioReceiver? = null
    private var workerInitCalls = 0
    private val clock = ManualClock()

    private val fastConfig = ReceiverConfig(
        connectTimeoutMs = 1000, readTimeoutMs = 150, backoffStartMs = 20, backoffMaxMs = 80,
        latency = TestLatency.off, statsIntervalMs = 20, pingIntervalMs = 20,
    )

    private fun newReceiver(config: ReceiverConfig = fastConfig): AudioReceiver =
        AudioReceiver(
            connector,
            { f, v -> FakeSink(f, v).also { sinks.add(it) } },
            config,
            workerInit = { workerInitCalls++ },
            nowMs = clock::now,
        ).also { receiver = it }

    @After fun tearDown() { receiver?.stop() }

    private fun waitUntil(timeoutMs: Long = 5000, what: String, cond: () -> Boolean) {
        val end = System.currentTimeMillis() + timeoutMs
        while (!cond()) {
            if (System.currentTimeMillis() > end) throw AssertionError("Tiempo agotado esperando: $what")
            Thread.sleep(5)
        }
    }

    /** Los contadores se publican por tiempo; un paquete posterior (como en el stream real) los refresca. */
    private fun FakeConnection.refreshCounters(seq: Long) {
        Thread.sleep(40)
        send(packet(seq, payload(seq.toInt())))
    }

    @Test fun playsPacketsInOrderAndRunsWorkerInit() {
        val conn = connector.prepare()
        val expected = ByteArrayOutputStream()
        conn.send(hello())
        for (seq in 0 until 5) { payload(seq).also { expected.write(it); conn.send(packet(seq.toLong(), it)) } }
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "5 paquetes en el sink") { sinks.firstOrNull()?.bytes()?.size == expected.size() }
        assertArrayEquals(expected.toByteArray(), sinks[0].bytes())
        assertTrue(sinks[0].played)
        assertEquals(ConnectionState.PLAYING, r.stats.value.state)
        assertEquals(48000, r.stats.value.format?.sampleRate)
        assertEquals(1, workerInitCalls)
    }

    @Test fun sequenceGapsAreCountedAsLostPackets() {
        val conn = connector.prepare()
        conn.send(hello())
        for (seq in listOf(10L, 11L, 12L, 20L, 21L, 30L)) conn.send(packet(seq, payload(seq.toInt())))
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "6 paquetes") { sinks.firstOrNull()?.writes?.size == 6 }
        conn.refreshCounters(31)
        waitUntil(what = "7 paquetes contados") { r.stats.value.packetsReceived == 7L }
        assertEquals((20 - 13) + (30 - 22).toLong(), r.stats.value.packetsLost)
    }

    @Test fun reconnectsWhenThePcClosesTheConnection() {
        val first = connector.prepare()
        first.send(hello()); first.send(packet(0, payload(0)))
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "primer audio") { sinks.firstOrNull()?.bytes()?.isNotEmpty() == true }
        first.endOfStream()

        waitUntil(what = "estado reconectando") { r.stats.value.state == ConnectionState.RECONNECTING }
        val second = connector.prepare()
        second.send(hello()); second.send(packet(0, payload(5)))
        waitUntil(what = "audio tras reconexión") { sinks.size == 2 && sinks[1].bytes().isNotEmpty() }
        assertArrayEquals(payload(5), sinks[1].bytes())
        waitUntil(what = "estado reproduciendo") { r.stats.value.state == ConnectionState.PLAYING }
        assertTrue("El sink de la primera conexión debe liberarse", sinks[0].released)
        assertTrue("La primera conexión debe cerrarse", first.closed)
        assertEquals(1, r.stats.value.reconnects)
    }

    @Test fun silentLinkIsDetectedByReadTimeoutAndReconnects() {
        val dead = connector.prepare(readTimeoutMs = 150)
        dead.send(hello()); dead.send(packet(0, payload(0))) // y después, nada: Wi-Fi caído sin RST
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "segunda conexión") { connector.connections.size == 2 }
        assertTrue(sinks[0].released)
        waitUntil(what = "problema de enlace mudo") { r.stats.value.issue == LinkIssue.NO_DATA }
    }

    @Test fun serverThatDoesNotSpeakTheProtocolIsRejectedWithoutCreatingAudio() {
        val conn = connector.prepare()
        conn.send("HTTP/1.1 200 OK\r\n\r\nhello world".toByteArray())
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "problema de protocolo") { r.stats.value.issue == LinkIssue.PROTOCOL }
        assertTrue("No debe crearse AudioTrack para un servidor ajeno", sinks.isEmpty())
    }

    @Test fun serverThatAnswersWithAnotherFunctionIsRejectedWithoutCreatingAudio() {
        val conn = connector.prepare()
        // Saludo v3 válido pero de la función micrófono: la bocina no debe tocarlo ni reproducir nada.
        conn.send(StreamProtocol.encodeHello(AudioStreamFormat(48000, 1, 16), StreamFunction.MICROPHONE))
        conn.send(packet(0, payload(0)))
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "problema de protocolo") { r.stats.value.issue == LinkIssue.PROTOCOL }
        assertTrue("No debe crearse AudioTrack para otra función", sinks.isEmpty())
    }

    @Test fun failedConnectionAttemptsAreRetriedAndNotCountedAsReconnects() {
        connector.failNext = 3
        val conn = connector.prepare()
        conn.send(hello()); conn.send(packet(0, payload(0)))
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "audio tras los fallos") { sinks.firstOrNull()?.bytes()?.isNotEmpty() == true }
        assertEquals(4, connector.connectAttempts)
        waitUntil(what = "PLAYING") { r.stats.value.state == ConnectionState.PLAYING }
        assertEquals(0, r.stats.value.reconnects)
    }

    @Test fun connectionRefusedIsReportedAsConnectFailedAndKeepsRetrying() {
        connector.failNext = 1_000
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "problema de conexión") {
            r.stats.value.state == ConnectionState.RECONNECTING && r.stats.value.issue == LinkIssue.CONNECT_FAILED
        }
        assertTrue(connector.connectAttempts >= 1)
        r.stop()
        assertEquals(LinkIssue.NONE, r.stats.value.issue)
    }

    @Test fun peerClosingTheStreamIsReportedAsPeerClosedAndPlayingClearsTheIssue() {
        val first = connector.prepare()
        first.send(hello()); first.send(packet(0, payload(0)))
        first.endOfStream()
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "el PC cerró") { r.stats.value.issue == LinkIssue.PEER_CLOSED }
        val second = connector.prepare()
        second.send(hello()); second.send(packet(0, payload(0)))
        waitUntil(what = "vuelve a sonar sin problema") {
            r.stats.value.state == ConnectionState.PLAYING && r.stats.value.issue == LinkIssue.NONE
        }
        r.stop()
    }

    @Test fun stopReleasesAudioGoesIdleAndStopsReconnecting() {
        val conn = connector.prepare()
        conn.send(hello()); conn.send(packet(0, payload(0)))
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "playing") { r.stats.value.state == ConnectionState.PLAYING }

        r.stop()
        assertEquals(ConnectionState.IDLE, r.stats.value.state)
        waitUntil(what = "sink liberado") { sinks[0].released }
        val attempts = connector.connectAttempts
        Thread.sleep(300)
        assertEquals("No debe reconectar tras stop()", attempts, connector.connectAttempts)
        assertFalse(r.isActive)
        assertEquals(ConnectionState.IDLE, r.stats.value.state)
    }

    @Test fun restartingRightAfterStopDoesNotLetTheOldSessionCorruptState() {
        val first = connector.prepare()
        first.send(hello())
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "sink 1") { sinks.size == 1 }
        r.stop()
        val second = connector.prepare()
        second.send(hello()); second.send(packet(0, payload(1)))
        r.start("pc", 48123) // inmediatamente
        waitUntil(what = "playing") { sinks.size == 2 && r.stats.value.state == ConnectionState.PLAYING }
        Thread.sleep(300) // la sesión vieja ya terminó de cerrarse; el estado no debe cambiar
        assertEquals(ConnectionState.PLAYING, r.stats.value.state)
    }

    @Test fun volumeIsAppliedToNewSinkAndToTheOneAlreadyPlaying() {
        val conn = connector.prepare()
        conn.send(hello()); conn.send(packet(0, payload(0)))
        val r = newReceiver()
        r.setVolume(0.3f) // antes de conectar
        r.start("pc", 48123)
        waitUntil(what = "sink") { sinks.size == 1 }
        assertEquals(0.3f, sinks[0].currentVolume, 0.0001f)
        r.setVolume(0.8f)
        assertEquals(0.8f, sinks[0].currentVolume, 0.0001f)
        r.setVolume(5f) // fuera de rango
        assertEquals(1f, sinks[0].currentVolume, 0.0001f)
    }

    // ── Fase 2b: búfer adaptativo ────────────────────────────────────────

    @Test fun initialBurstIsTrimmedBackToTheTargetInsteadOfStayingAsLatency() {
        // Al conectar ya hay 1 s de audio esperando (como el atasco observado en el emulador): debe descartarse.
        val conn = connector.prepare()
        conn.send(hello())
        for (seq in 0 until 100) conn.send(packet(seq.toLong(), payload(seq)))
        val r = newReceiver(fastConfig.copy(latency = LatencyPolicy())) // 40 ms inicial, margen 20
        r.start("pc", 48123)
        waitUntil(what = "100 paquetes leídos") { conn.available() == 0 }
        conn.refreshCounters(100)
        waitUntil(what = "101 paquetes contados") { r.stats.value.packetsReceived == 101L }
        val skipped = r.stats.value.packetsSkipped
        assertTrue("Debió descartar audio antiguo; skipped=$skipped", skipped >= 95)
        val cushionBytes = 1920 * 4 // 40 ms de silencio inicial
        val audioBytes = sinks[0].bytes().size - cushionBytes
        assertEquals("Solo paquetes completos", 0, audioBytes % 1920)
        assertEquals(101 - skipped, (audioBytes / 1920).toLong())
        // Lo acumulado tras la ráfaga no supera el objetivo + margen + 1 paquete
        assertTrue("búfer=${r.stats.value.bufferedMs}", r.stats.value.bufferedMs <= 40 + 20 + 10)
    }

    @Test fun smoothFlowIsNeverSkipped_negativeControlForTheTrimming() {
        // Mismo receptor y política, pero un flujo normal (1 paquete esperando): no se descarta nada.
        val conn = connector.prepare()
        conn.send(hello())
        val r = newReceiver(fastConfig.copy(latency = LatencyPolicy()))
        r.start("pc", 48123)
        waitUntil(what = "sink") { sinks.size == 1 }
        for (seq in 0 until 20) {
            conn.send(packet(seq.toLong(), payload(seq)))
            waitUntil(what = "paquete $seq") { sinks[0].writes.size == 2 + seq } // cojín + paquetes
            sinks[0].consume(480) // el reproductor consume 10 ms por paquete
        }
        assertEquals(0L, r.stats.value.packetsSkipped)
    }

    @Test fun anUnderrunRaisesTheTargetAndRebuildsTheCushionWithIt() {
        val conn = connector.prepare()
        conn.send(hello()); conn.send(packet(0, payload(0)))
        val r = newReceiver(fastConfig.copy(latency = LatencyPolicy(marginMs = 100_000)))
        r.start("pc", 48123)
        waitUntil(what = "cojín + paquete") { sinks.firstOrNull()?.writes?.size == 2 }
        waitUntil(what = "PLAYING con objetivo") { r.stats.value.state == ConnectionState.PLAYING }
        assertEquals(40, r.stats.value.targetMs)

        sinks[0].consume(Int.MAX_VALUE) // el reproductor vació el búfer
        sinks[0].underrunCount = 1
        conn.send(packet(1, payload(1)))
        waitUntil(what = "cojín nuevo") { sinks[0].writes.size == 4 }
        // objetivo subido a 60 ms; ya espera el paquete (10 ms): solo se rellenan los 50 ms que faltan
        assertEquals(2400 * 4, sinks[0].writes.last())
        conn.refreshCounters(2)
        waitUntil(what = "objetivo publicado") { r.stats.value.targetMs == 60 }
    }

    @Test fun sinkBufferSizeFollowsTheTargetSoTheTrackCanAlwaysFillAndStart() {
        val conn = connector.prepare()
        conn.send(hello()); conn.send(packet(0, payload(0)))
        val r = newReceiver(fastConfig.copy(latency = LatencyPolicy(marginMs = 100_000)))
        r.start("pc", 48123)
        waitUntil(what = "cojín + paquete") { sinks.firstOrNull()?.writes?.size == 2 }
        assertEquals("al conectar: igual al objetivo inicial, antes del colchón", listOf(40), sinks[0].bufferSizesMs.toList())

        sinks[0].consume(Int.MAX_VALUE)
        sinks[0].underrunCount = 1
        conn.send(packet(1, payload(1)))
        waitUntil(what = "cojín nuevo") { sinks[0].writes.size == 4 }
        assertEquals("tras el corte sube con el objetivo", listOf(40, 60), sinks[0].bufferSizesMs.toList())
    }

    @Test fun calmPacketsLowerTheTargetOverTime() {
        val conn = connector.prepare()
        conn.send(hello())
        val policy = LatencyPolicy(marginMs = 100_000, decayAfterPackets = 10)
        val r = newReceiver(fastConfig.copy(latency = policy))
        r.start("pc", 48123)
        waitUntil(what = "sink") { sinks.size == 1 }
        for (seq in 0 until 25) conn.send(packet(seq.toLong(), payload(seq))) // 2 bajadas de 5 ms
        waitUntil(what = "25 paquetes") { sinks[0].writes.size == 26 }
        conn.refreshCounters(25)
        waitUntil(what = "objetivo bajó a 30") { r.stats.value.targetMs == 30 }
        assertEquals("el búfer del sink también baja", listOf(40, 35, 30), sinks[0].bufferSizesMs.toList())
    }


    @Test fun afterAnUnderrunTheCushionIsRebuiltWithSilence() {
        val conn = connector.prepare()
        conn.send(hello()); conn.send(packet(0, payload(0)))
        val r = newReceiver(fastConfig.copy(latency = TestLatency.fixedCushion(30))) // 1440 frames = 5760 bytes
        r.start("pc", 48123)
        waitUntil(what = "prefill + primer paquete") { sinks.firstOrNull()?.writes?.size == 2 }
        assertEquals(listOf(5760, 1920), sinks[0].writes.toList())

        sinks[0].consume(Int.MAX_VALUE) // el búfer se vació...
        sinks[0].underrunCount = 1 // ...y AudioTrack informa del corte
        conn.send(packet(1, payload(1)))
        waitUntil(what = "colchón regenerado") { sinks[0].writes.size == 4 }
        assertEquals("Falta 20 ms hasta el objetivo de 30: el paquete ya espera 10 ms", 960 * 4, sinks[0].writes.last())
        conn.refreshCounters(2)
        waitUntil(what = "underrun contado") { r.stats.value.underruns == 1 }
    }

    @Test fun cushionAfterAnUnderrunDoesNotDoublePenalizeAudioThatIsAlreadyWaiting() {
        // Tras un bache el socket guarda audio real: el colchón solo cubre lo que falta, no se suma encima.
        val conn = connector.prepare()
        conn.send(hello()); conn.send(packet(0, payload(0)))
        val r = newReceiver(fastConfig.copy(latency = LatencyPolicy(initialMs = 40, minMs = 40, maxMs = 40, marginMs = 100_000)))
        r.start("pc", 48123)
        waitUntil(what = "cojín + paquete") { sinks.firstOrNull()?.writes?.size == 2 }
        sinks[0].consume(Int.MAX_VALUE)
        sinks[0].underrunCount = 1
        sinks[0].bufferedFrames = 2880 // 60 ms de audio real ya esperando (≥ objetivo 40), fijado sin carreras
        conn.send(packet(1, payload(1)))
        waitUntil(what = "paquete tras el corte") { sinks[0].writes.size >= 3 }
        conn.refreshCounters(2)
        waitUntil(what = "otro paquete") { sinks[0].writes.size >= 4 }
        // Con 60 ms reales esperando no se añade silencio: solo paquetes de audio
        assertTrue("no debe haber silencio extra: ${sinks[0].writes}", sinks[0].writes.drop(2).all { it == 1920 })
    }

    // ── Fase 2a: medición de latencia (ping/pong, protocolo v2) ─────────

    /** Envía un paquete de audio cada 5 ms (como el flujo real) hasta que se cumpla [cond]; devuelve la siguiente secuencia. */
    private fun feedUntil(conn: FakeConnection, what: String, cond: () -> Boolean): Long {
        var seq = 0L
        waitUntil(what = what) {
            conn.send(packet(seq, payload(seq.toInt())))
            seq++
            Thread.sleep(5)
            cond()
        }
        return seq
    }

    @Test fun rttIsMeasuredFromPingPongAndExposedInStats() {
        val conn = connector.prepare()
        conn.pongDelaysMs = listOf(80)
        conn.send(hello())
        val r = newReceiver()
        r.start("pc", 48123)
        feedUntil(conn, "RTT medido") { r.stats.value.rttMedianMs != null }
        assertEquals(80, r.stats.value.rttMedianMs)
        assertEquals(80, r.stats.value.rttP95Ms)
        // latencia estimada = RTT/2 + audio aún sin sonar
        val snap = r.stats.value // una sola instantánea: el flujo se republica cada 20 ms
        assertEquals(40 + snap.bufferedMs, snap.estimatedLatencyMs)
    }

    @Test fun rttInstrumentTellsDifferentNetworksApart_negativeControl() {
        // Si la métrica fuera una constante, estas dos redes darían lo mismo.
        fun measure(delay: Long): Int {
            val c = FakeConnector()
            val conn = c.prepare()
            val clk = ManualClock()
            conn.pongDelaysMs = listOf(delay)
            conn.send(hello())
            val r = AudioReceiver(c, { f, v -> FakeSink(f, v) }, fastConfig, nowMs = clk::now)
            try {
                r.start("pc", 48123)
                feedUntil(conn, "RTT con retardo $delay") { r.stats.value.rttMedianMs != null }
                return r.stats.value.rttMedianMs!!
            } finally { r.stop() }
        }
        assertEquals(0, measure(0))
        assertEquals(150, measure(150))
    }

    @Test fun p95SeesRareSlowPongsThatTheMedianHides() {
        val conn = connector.prepare()
        conn.pongDelaysMs = List(19) { 10L } + 300L // 1 de cada 20 es lento
        conn.send(hello())
        val r = newReceiver()
        r.start("pc", 48123)
        val next = feedUntil(conn, "21 pings contestados") { conn.pings.size >= 21 }
        conn.refreshCounters(next) // un paquete posterior publica las cifras tras el último pong
        waitUntil(what = "p95 lento") { (r.stats.value.rttP95Ms ?: 0) >= 300 }
        assertEquals(10, r.stats.value.rttMedianMs)
    }

    @Test fun pongsDoNotDisturbTheAudioOrTheCounters() {
        val conn = connector.prepare()
        conn.pongDelaysMs = listOf(5)
        conn.send(hello())
        val r = newReceiver()
        r.start("pc", 48123)
        val next = feedUntil(conn, "varios pings") { conn.pings.size >= 5 }
        waitUntil(what = "audio entregado") { sinks.firstOrNull()?.writes?.isNotEmpty() == true }
        conn.refreshCounters(next)
        val sent = conn.pings.size
        assertTrue("Debió haber pings: $sent", sent >= 5)
        waitUntil(what = "contadores") { r.stats.value.packetsReceived == sinks[0].writes.size.toLong() }
        assertEquals("Los pong no son paquetes de audio", 0L, r.stats.value.packetsLost)
        assertEquals(0, sinks[0].bytes().size % 1920)
    }

    @Test fun v1ServerGetsNoPingsAndNoRtt() {
        val conn = connector.prepare()
        conn.send(hello(version = 1)); conn.send(packet(0, payload(0)))
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "audio") { sinks.firstOrNull()?.bytes()?.isNotEmpty() == true }
        Thread.sleep(100) // varios intervalos de ping (20 ms)
        conn.send(packet(1, payload(1)))
        waitUntil(what = "paquete 2") { sinks[0].writes.size == 2 }
        assertTrue("Un servidor v1 no entiende pings", conn.pings.isEmpty())
        assertNull(r.stats.value.rttMedianMs)
        assertNull(r.stats.value.estimatedLatencyMs)
    }

    @Test fun controlFrameFromAV1ServerIsAProtocolViolation() {
        val conn = connector.prepare()
        conn.send(hello(version = 1))
        conn.send(TestPackets.pongFrame(1, 0, 0)) // un servidor v1 no puede mandar tramas de control
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "error de protocolo") {
            r.stats.value.issue == LinkIssue.PROTOCOL && r.stats.value.detail?.contains("Cabecera de paquete inválida") == true
        }
    }

    @Test fun bufferedMsAddsTheSinkBufferToWhatWaitsInTheConnection() {
        val conn = connector.prepare()
        conn.send(hello()); conn.send(packet(0, payload(0)))
        val r = newReceiver()
        r.start("pc", 48123)
        waitUntil(what = "sink") { sinks.firstOrNull()?.writes?.size == 1 }
        sinks[0].bufferedFrames = 4800 // 100 ms a 48 kHz
        conn.refreshCounters(1)
        waitUntil(what = "búfer visible") { r.stats.value.bufferedMs in 100..110 }
    }

    @Test fun rttIsClearedWhileReconnecting() {
        val conn = connector.prepare()
        conn.pongDelaysMs = listOf(30)
        conn.send(hello())
        val r = newReceiver()
        r.start("pc", 48123)
        feedUntil(conn, "RTT") { r.stats.value.rttMedianMs != null }
        conn.endOfStream()
        waitUntil(what = "reconectando") { r.stats.value.state == ConnectionState.RECONNECTING }
        assertNull(r.stats.value.rttMedianMs)
    }
}
