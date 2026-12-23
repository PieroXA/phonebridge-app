package com.phonebridge.infrastructure

import com.phonebridge.FakeSink
import com.phonebridge.pongFrame
import com.phonebridge.application.AudioReceiver
import com.phonebridge.domain.ConnectionState
import com.phonebridge.domain.LinkIssue
import com.phonebridge.application.ReceiverConfig
import org.junit.After
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Before
import org.junit.Test
import java.io.ByteArrayOutputStream
import java.io.OutputStream
import java.net.ServerSocket
import java.net.Socket
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.CopyOnWriteArrayList

/** Receptor + adaptador TCP real contra un servidor local: fragmentación, timeouts, cortes. */
class TcpAudioReceiverIntegrationTest {
    private val sinks = CopyOnWriteArrayList<FakeSink>()
    private lateinit var server: ServerSocket
    private var receiver: AudioReceiver? = null
    private var sinkSetup: (FakeSink) -> Unit = {}

    @Before fun setUp() { server = ServerSocket(0) }

    @After fun tearDown() {
        receiver?.stop()
        server.close()
    }

    private val fastConfig = ReceiverConfig(
        connectTimeoutMs = 1000, readTimeoutMs = 400, backoffStartMs = 50, backoffMaxMs = 200,
        latency = com.phonebridge.TestLatency.off, statsIntervalMs = 20,
    )

    private fun newReceiver(config: ReceiverConfig = fastConfig): AudioReceiver =
        AudioReceiver(TcpPacketConnector(), { f, v -> FakeSink(f, v).also { sinkSetup(it); sinks.add(it) } }, config)
            .also { receiver = it }

    // ── helpers de servidor ────────────────────────────────────────────

    private fun helloBytes(): ByteArray =
        ByteBuffer.allocate(12).order(ByteOrder.LITTLE_ENDIAN)
            .put("PCSP".toByteArray()).put(1).put(2).put(16).put(0).putInt(48000).array()

    /** Paquete de 10 ms cuyas muestras son un contador distinguible (detecta desalineaciones). */
    private fun payload(seq: Int, frames: Int = 480): ByteArray {
        val b = ByteBuffer.allocate(frames * 4).order(ByteOrder.LITTLE_ENDIAN)
        for (i in 0 until frames * 2) b.putShort(((seq * 7919 + i * 31) % 30000 - 15000).toShort())
        return b.array()
    }

    private fun packet(seq: Long, payload: ByteArray): ByteArray =
        ByteBuffer.allocate(12 + payload.size).order(ByteOrder.LITTLE_ENDIAN)
            .putInt(payload.size).putInt(seq.toInt()).putInt((seq * 10).toInt()).put(payload).array()

    private fun accept(): Socket = server.accept().also { it.tcpNoDelay = true }

    private fun waitUntil(timeoutMs: Long = 5000, what: String = "condición", cond: () -> Boolean) {
        val end = System.currentTimeMillis() + timeoutMs
        while (!cond()) {
            if (System.currentTimeMillis() > end) throw AssertionError("Tiempo agotado esperando: $what")
            Thread.sleep(10)
        }
    }

    private fun OutputStream.sendFragmented(data: ByteArray, maxChunk: Int, rnd: java.util.Random) {
        var pos = 0
        while (pos < data.size) {
            val n = minOf(1 + rnd.nextInt(maxChunk), data.size - pos)
            write(data, pos, n); flush(); pos += n
            if (rnd.nextInt(8) == 0) Thread.sleep(1)
        }
    }

    // ── pruebas ────────────────────────────────────────────────────────

    @Test fun streamFragmentedIntoTinyTcpSegmentsIsReassembledWithoutMisalignment() {
        // El bug original: read() devolvía trozos de tamaño arbitrario y se escribían tal cual al AudioTrack,
        // desalineando L/R para siempre. Con tramas, la salida debe ser byte a byte la enviada.
        val r = newReceiver()
        r.start("127.0.0.1", server.localPort)
        val s = accept()
        val expected = ByteArrayOutputStream()
        val out = s.getOutputStream()
        val rnd = java.util.Random(42)
        out.write(helloBytes()); out.flush()
        for (seq in 0 until 30) {
            val p = payload(seq)
            expected.write(p)
            out.sendFragmented(packet(seq.toLong(), p), maxChunk = 7, rnd = rnd)
        }
        waitUntil(what = "30 paquetes en el sink") { sinks.firstOrNull()?.bytes()?.size == expected.size() }
        assertArrayEquals(expected.toByteArray(), sinks[0].bytes())
        assertTrue(sinks[0].played)
        assertEquals(ConnectionState.PLAYING, r.stats.value.state)
        s.close()
    }

    @Test fun sequenceGapsAreCountedAsLostPackets() {
        val r = newReceiver()
        r.start("127.0.0.1", server.localPort)
        val s = accept()
        val out = s.getOutputStream()
        out.write(helloBytes())
        for (seq in listOf(10L, 11L, 12L, 20L, 21L, 30L)) out.write(packet(seq, payload(seq.toInt())))
        out.flush()
        // Los contadores se publican por tiempo; un paquete posterior (como en el stream real, 100/s) los refresca.
        Thread.sleep(60)
        out.write(packet(31, payload(31))); out.flush()
        waitUntil(what = "7 paquetes") { r.stats.value.packetsReceived == 7L }
        assertEquals((20 - 13) + (30 - 22).toLong(), r.stats.value.packetsLost)
        s.close()
    }

    @Test fun reconnectsAutomaticallyWhenServerClosesTheConnection() {
        val r = newReceiver()
        r.start("127.0.0.1", server.localPort)

        accept().use { s1 ->
            s1.getOutputStream().apply { write(helloBytes()); write(packet(0, payload(0))); flush() }
            waitUntil(what = "primer audio") { sinks.firstOrNull()?.bytes()?.isNotEmpty() == true }
        } // el servidor cierra

        waitUntil(what = "estado reconectando") { r.stats.value.state == ConnectionState.RECONNECTING }
        accept().use { s2 ->
            s2.getOutputStream().apply { write(helloBytes()); write(packet(0, payload(5))); flush() }
            waitUntil(what = "audio tras reconexión") { sinks.size == 2 && sinks[1].bytes().isNotEmpty() }
            assertArrayEquals(payload(5), sinks[1].bytes())
            waitUntil(what = "estado reproduciendo") { r.stats.value.state == ConnectionState.PLAYING }
        }
        assertTrue("El sink de la primera conexión debe liberarse", sinks[0].released)
        assertEquals("Una reconexión real (la 2.ª conexión que reprodujo)", 1, r.stats.value.reconnects)
    }

    @Test fun silentLinkIsDetectedByReadTimeoutAndReconnects() {
        // Wi-Fi caído sin RST: el socket sigue "abierto" pero no llega nada. El PC emite ≈100 paquetes/s
        // siempre, así que el silencio del socket significa enlace muerto.
        val r = newReceiver()
        r.start("127.0.0.1", server.localPort)
        val s1 = accept()
        s1.getOutputStream().apply { write(helloBytes()); write(packet(0, payload(0))); flush() }
        // no se envía nada más ni se cierra
        val t0 = System.currentTimeMillis()
        val s2 = accept() // esto solo ocurre si el receptor abandonó s1 y reconectó
        val elapsed = System.currentTimeMillis() - t0
        assertTrue("Reconectó en ${elapsed} ms", elapsed in 300..3000)
        s2.getOutputStream().apply { write(helloBytes()); flush() }
        waitUntil(what = "segundo sink") { sinks.size == 2 }
        assertTrue(sinks[0].released)
        s1.close(); s2.close()
    }

    @Test fun serverThatDoesNotSpeakTheProtocolIsRejectedWithoutCreatingAudio() {
        val r = newReceiver()
        r.start("127.0.0.1", server.localPort)
        accept().use { s ->
            s.getOutputStream().apply { write("HTTP/1.1 200 OK\r\n\r\nhello world".toByteArray()); flush() }
            waitUntil(what = "problema de protocolo") { r.stats.value.issue == LinkIssue.PROTOCOL }
        }
        assertTrue("No debe crearse AudioTrack para un servidor ajeno", sinks.isEmpty())
    }

    @Test fun connectionRefusedKeepsRetryingUntilServerAppears() {
        val port = server.localPort
        server.close() // nadie escucha todavía
        val r = newReceiver()
        r.start("127.0.0.1", port)
        waitUntil(what = "reconectando") { r.stats.value.state == ConnectionState.RECONNECTING }
        Thread.sleep(300)
        assertTrue(sinks.isEmpty())

        server = ServerSocket(port) // el PC arranca la transmisión
        val s = accept()
        s.getOutputStream().apply { write(helloBytes()); write(packet(0, payload(0))); flush() }
        waitUntil(what = "audio") { sinks.firstOrNull()?.bytes()?.isNotEmpty() == true }
        assertEquals(ConnectionState.PLAYING, r.stats.value.state)
        s.close()
    }

    @Test fun stopReleasesAudioGoesIdleAndStopsReconnecting() {
        val r = newReceiver()
        r.start("127.0.0.1", server.localPort)
        val s = accept()
        s.getOutputStream().apply { write(helloBytes()); write(packet(0, payload(0))); flush() }
        waitUntil(what = "playing") { r.stats.value.state == ConnectionState.PLAYING }

        r.stop()
        assertEquals(ConnectionState.IDLE, r.stats.value.state)
        waitUntil(what = "sink liberado") { sinks[0].released }

        server.soTimeout = 600
        try { server.accept(); throw AssertionError("No debe reconectar tras stop()") }
        catch (_: java.net.SocketTimeoutException) { /* correcto */ }
        assertFalse(r.isActive)
        s.close()
    }

    @Test fun restartingRightAfterStopDoesNotLetTheOldSessionCorruptState() {
        val r = newReceiver()
        r.start("127.0.0.1", server.localPort)
        accept().use { it.getOutputStream().apply { write(helloBytes()); flush() } }
        waitUntil(what = "sink 1") { sinks.size == 1 }
        r.stop()
        r.start("127.0.0.1", server.localPort) // inmediatamente
        val s = accept()
        s.getOutputStream().apply { write(helloBytes()); write(packet(0, payload(1))); flush() }
        waitUntil(what = "playing") { r.stats.value.state == ConnectionState.PLAYING }
        Thread.sleep(300) // la sesión vieja ya terminó de cerrarse; el estado no debe cambiar
        assertEquals(ConnectionState.PLAYING, r.stats.value.state)
        s.close()
    }

    @Test fun volumeIsAppliedToNewSinkAndToTheOneAlreadyPlaying() {
        val r = newReceiver()
        r.setVolume(0.3f) // antes de conectar: se pierde en el código original
        r.start("127.0.0.1", server.localPort)
        val s = accept()
        s.getOutputStream().apply { write(helloBytes()); write(packet(0, payload(0))); flush() }
        waitUntil(what = "sink") { sinks.size == 1 }
        assertEquals(0.3f, sinks[0].currentVolume, 0.0001f)
        r.setVolume(0.8f)
        assertEquals(0.8f, sinks[0].currentVolume, 0.0001f)
        r.setVolume(5f) // fuera de rango
        assertEquals(1f, sinks[0].currentVolume, 0.0001f)
        s.close()
    }

    /**
     * El PC envía 100 paquetes a ritmo ≈real (10 ms) por un socket real; el sink reproduce en tiempo real.
     * [blockFirstWriteMs] simula un atasco del AudioTrack/CPU al empezar. Devuelve los paquetes descartados.
     */
    private fun runPacedStream(blockFirstWriteMs: Long): Long {
        sinkSetup = { it.blockFirstWriteMs = blockFirstWriteMs; it.realTime = true }
        val r = newReceiver(fastConfig.copy(latency = com.phonebridge.domain.LatencyPolicy(), receiveBufferBytes = 64 * 1024))
        r.start("127.0.0.1", server.localPort)
        val s = accept()
        val out = s.getOutputStream()
        out.write(helloBytes())
        for (seq in 0 until 100) { out.write(packet(seq.toLong(), payload(seq))); out.flush(); Thread.sleep(10) }
        Thread.sleep(100) // el atasco (si lo hubo) ya terminó y el receptor drenó el socket
        out.write(packet(100, payload(100))); out.flush() // paquete posterior que refresca los contadores
        waitUntil(10_000, "101 paquetes") { r.stats.value.packetsReceived == 101L }
        // Lo que sí se reproduce son siempre paquetes completos; el colchón inicial (40 ms) también lo es
        assertEquals(0, sinks[0].bytes().size % 1920)
        val skipped = r.stats.value.packetsSkipped
        s.close()
        return skipped
    }

    @Test fun networkStallBacklogIsTrimmedInsteadOfAccumulatingLatency() {
        val skipped = runPacedStream(blockFirstWriteMs = 400) // el sink se atasca 400 ms mientras el PC sigue enviando
        assertTrue("Debió saltar audio antiguo; skipped=$skipped", skipped > 10)
    }

    @Test fun withoutAStallNothingIsSkipped_negativeControl() {
        assertEquals(0L, runPacedStream(blockFirstWriteMs = 0))
    }


    @Test fun afterAnUnderrunTheCushionIsRebuiltWithSilence() {
        val cfg = fastConfig.copy(latency = com.phonebridge.TestLatency.fixedCushion(30)) // 1440 frames = 5760 bytes
        val r = newReceiver(cfg)
        r.start("127.0.0.1", server.localPort)
        val s = accept()
        val out = s.getOutputStream()
        out.write(helloBytes()); out.write(packet(0, payload(0))); out.flush()
        waitUntil(what = "primer paquete") { sinks.firstOrNull()?.writes?.size == 2 } // prefill + paquete
        assertEquals(listOf(5760, 1920), sinks[0].writes.toList())

        sinks[0].consume(Int.MAX_VALUE)
        sinks[0].underrunCount = 1 // AudioTrack reporta que se quedó sin datos
        out.write(packet(1, payload(1))); out.flush()
        waitUntil(what = "colchón regenerado") { sinks[0].writes.size == 4 }
        Thread.sleep(40); out.write(packet(2, payload(2))); out.flush() // refresca los contadores
        waitUntil(what = "underrun contado") { r.stats.value.underruns == 1 }
        assertEquals(960 * 4, sinks[0].writes[3]) // faltaban 20 ms hasta el objetivo de 30
        s.close()
    }

    @Test fun pingOverARealSocketIsAnsweredAndTheRttAppearsInStats() {
        val r = newReceiver()
        r.start("127.0.0.1", server.localPort)
        val s = accept()
        val out = s.getOutputStream()
        val input = s.getInputStream()
        out.write(com.phonebridge.TestPackets.hello(version = 2)); out.flush()

        // El "PC": lee el ping de 9 bytes por el socket real y contesta con un pong tras ≈30 ms.
        val pingBytes = ByteArray(9)
        java.io.DataInputStream(input).readFully(pingBytes)
        assertEquals('P'.code.toByte(), pingBytes[0])
        val b = ByteBuffer.wrap(pingBytes, 1, 8).order(ByteOrder.LITTLE_ENDIAN)
        val id = b.int.toLong() and 0xFFFFFFFFL
        val t = b.int.toLong() and 0xFFFFFFFFL
        Thread.sleep(30)
        out.write(com.phonebridge.TestPackets.pongFrame(id, t, 0)); out.flush()

        var seq = 0L
        waitUntil(what = "RTT visible") {
            out.write(packet(seq, payload(seq.toInt()))); out.flush(); seq++
            Thread.sleep(5)
            r.stats.value.rttMedianMs != null
        }
        val rtt = r.stats.value.rttMedianMs!!
        assertTrue("RTT esperado ≈30 ms, fue $rtt", rtt in 25..400) // reloj real: cota amplia por la CPU compartida
        assertEquals(0L, r.stats.value.packetsLost)
        s.close()
    }
}
