package com.phonebridge.domain

import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.ByteBuffer
import java.nio.ByteOrder

class StreamProtocolTest {
    private fun hello(
        version: Int = 2, channels: Int = 2, bits: Int = 16, rate: Int = 48000, function: Int = 0,
    ): ByteArray {
        val b = ByteBuffer.allocate(12).order(ByteOrder.LITTLE_ENDIAN)
        b.put("PCSP".toByteArray(Charsets.US_ASCII))
        b.put(version.toByte()).put(channels.toByte()).put(bits.toByte()).put(function.toByte())
        b.putInt(rate)
        return b.array()
    }

    private fun header(len: Int, seq: Long, ts: Long): ByteArray =
        ByteBuffer.allocate(12).order(ByteOrder.LITTLE_ENDIAN)
            .putInt(len).putInt(seq.toInt()).putInt(ts.toInt()).array()

    private fun bytes(vararg v: Int) = ByteArray(v.size) { v[it].toByte() }

    @Test fun parsesValidHelloV2AndV1() {
        val v2 = StreamProtocol.parseHello(hello(version = 2))
        assertEquals(StreamHello(AudioStreamFormat(48000, 2, 16), 2), v2)
        assertTrue(v2!!.supportsPing)
        val v1 = StreamProtocol.parseHello(hello(version = 1))
        assertEquals(StreamHello(AudioStreamFormat(48000, 2, 16), 1), v1)
        assertFalse(v1!!.supportsPing)
    }

    @Test fun rejectsBadHello() {
        assertNull(StreamProtocol.parseHello(hello(version = 4))) // más nuevo de lo que entendemos
        assertNull(StreamProtocol.parseHello(hello(version = 0)))
        assertNull(StreamProtocol.parseHello(hello(bits = 24)))
        assertNull(StreamProtocol.parseHello(hello(channels = 6)))
        assertNull(StreamProtocol.parseHello(hello(rate = 100)))
        assertNull(StreamProtocol.parseHello(hello().copyOf(11)))
        val badMagic = hello().also { it[0] = 'X'.code.toByte() }
        assertNull(StreamProtocol.parseHello(badMagic))
    }

    // Bytes de referencia idénticos a los de las pruebas de C# (garantía de que ambos lados hablan igual).
    @Test fun microphoneHelloMatchesTheGoldenBytesSharedWithTheWindowsSide() {
        // "PCSP", v3, mono, 16 bits, micrófono, 48000
        val golden = bytes(0x50, 0x43, 0x53, 0x50, 0x03, 0x01, 0x10, 0x01, 0x80, 0xBB, 0x00, 0x00)
        assertArrayEquals(
            golden,
            StreamProtocol.encodeHello(AudioStreamFormat(48000, 1, 16), StreamFunction.MICROPHONE),
        )
        assertEquals(
            StreamHello(AudioStreamFormat(48000, 1, 16), 3, StreamFunction.MICROPHONE),
            StreamProtocol.parseHello(golden),
        )
    }

    @Test fun speakerHelloV2MatchesTheGoldenBytesAndIsASpeaker() {
        // "PCSP", v2, estéreo, 16 bits, 48000: lo que el servidor de Windows envía a la bocina.
        val golden = bytes(0x50, 0x43, 0x53, 0x50, 0x02, 0x02, 0x10, 0x00, 0x80, 0xBB, 0x00, 0x00)
        assertArrayEquals(golden, hello())
        assertEquals(StreamFunction.SPEAKER, StreamProtocol.parseHello(golden)!!.function)
    }

    @Test fun everyFunctionRoundTrips() {
        for (function in StreamFunction.entries) {
            val bytes = StreamProtocol.encodeHello(AudioStreamFormat(48000, 1, 16), function)
            assertEquals(
                StreamHello(AudioStreamFormat(48000, 1, 16), 3, function),
                StreamProtocol.parseHello(bytes),
            )
        }
    }

    @Test fun v1AndV2IgnoreTheReservedByteButV3RejectsUnknownFunctions() {
        // Un servidor v2 viejo podría dejar basura en el byte reservado: se sigue tratando como bocina.
        assertEquals(StreamFunction.SPEAKER, StreamProtocol.parseHello(hello(version = 2, function = 9))!!.function)
        assertEquals(StreamFunction.SPEAKER, StreamProtocol.parseHello(hello(version = 1, function = 9))!!.function)
        assertNull(StreamProtocol.parseHello(hello(version = 3, function = 2)))
        assertNull(StreamProtocol.parseHello(hello(version = 3, function = 255)))
    }

    @Test fun legacyGraceIsShortEnoughForConnecting() {
        assertTrue(StreamProtocol.LEGACY_CLIENT_GRACE_MS in 100..500)
    }

    @Test fun parsesHeaderWithUnsigned32BitFields() {
        val h = StreamProtocol.parseHeader(header(1920, 0xFFFFFFFEL, 0xFFFFFF00L))
        assertNotNull(h)
        assertEquals(1920, h!!.payloadLength)
        assertEquals(0xFFFFFFFEL, h.sequence)
        assertEquals(0xFFFFFF00L, h.timestampMs)
        assertFalse(h.isControl)
    }

    @Test fun rejectsInsaneLengths() {
        assertNull(StreamProtocol.parseHeader(header(0, 1, 1))) // control no permitido (servidor v1)
        assertNull(StreamProtocol.parseHeader(header(StreamProtocol.MAX_PAYLOAD_BYTES + 1, 1, 1)))
        // longitud "negativa" como int con signo = 4 GB sin signo
        assertNull(StreamProtocol.parseHeader(header(-1, 1, 1)))
        assertNull(StreamProtocol.parseHeader(header(-1, 1, 1), allowControl = true))
    }

    @Test fun controlFrameIsAcceptedOnlyWhenAllowed() {
        val h = StreamProtocol.parseHeader(header(0, 0, 0), allowControl = true)
        assertNotNull(h)
        assertTrue(h!!.isControl)
    }

    // Bytes de referencia idénticos a los de las pruebas de C# (garantía de que ambos lados hablan igual).
    @Test fun pingMatchesTheGoldenBytesSharedWithTheWindowsSide() {
        assertArrayEquals(
            bytes(0x50, 0x01, 0, 0, 0, 0x02, 0, 0, 0),
            StreamProtocol.encodePing(1, 2),
        )
        assertEquals(StreamProtocol.PING_SIZE, StreamProtocol.encodePing(0xFFFFFFFFL, 0x1_0000_0005L).size)
    }

    @Test fun pongBodyMatchesTheGoldenBytesSharedWithTheWindowsSide() {
        val body = bytes(7, 0, 0, 0, 0xE8, 0x03, 0, 0, 0xD0, 0x07, 0, 0)
        assertEquals(Pong(7, 1000, 2000), StreamProtocol.parsePongBody(body))
        assertNull(StreamProtocol.parsePongBody(body.copyOf(11)))
        val big = bytes(0xFF, 0xFF, 0xFF, 0xFF, 0, 0, 0, 0, 0, 0, 0, 0)
        assertEquals(0xFFFFFFFFL, StreamProtocol.parsePongBody(big)!!.id) // sin signo
    }

    // Bytes de referencia idénticos a los de las pruebas de C# (cámara, v4).
    private val cameraGolden = bytes(
        0x50, 0x43, 0x53, 0x50, 0x04, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00, 0x00, // "PCSP", v4, sin audio, función 2
        0x01, 0x00, 0x80, 0x07, 0x38, 0x04, 0x1E, 0x00, 0x20, 0x4E, 0x00, 0x00, // H.264, 1920x1080, 30 fps, 20000 kbps
    )
    private val fullHd = VideoStreamFormat(VideoCodec.H264, 1920, 1080, 30, 20_000)

    @Test fun cameraHelloMatchesTheGoldenBytesSharedWithTheWindowsSide() {
        assertArrayEquals(cameraGolden, StreamProtocol.encodeCameraHello(fullHd))
        assertEquals(fullHd, StreamProtocol.parseCameraHello(cameraGolden))
    }

    @Test fun cameraHelloIsNotAnAudioHelloSoTheAudioParserRejectsIt() {
        assertNull(StreamProtocol.parseHello(cameraGolden))
    }

    @Test fun cameraHelloRejectsEveryInvalidField() {
        // (índice del byte, valor) — mismos casos que la prueba de C#
        val cases = listOf(
            5 to 1, 6 to 16, 8 to 1, 12 to 0, 12 to 2, 13 to 1, 14 to 0x81, 16 to 0x39, 18 to 0, 19 to 0x01,
        )
        for ((index, value) in cases) {
            val copy = cameraGolden.copyOf().also { it[index] = value.toByte() }
            assertNull("byte $index = $value", StreamProtocol.parseCameraHello(copy))
        }
    }

    @Test fun cameraHelloRejectsTruncationBadMagicAndOutOfRangeSizes() {
        assertNull(StreamProtocol.parseCameraHello(cameraGolden.copyOf(23)))
        assertNull(StreamProtocol.parseCameraHello(cameraGolden.copyOf().also { it[0] = 'X'.code.toByte() }))
        assertNull(StreamProtocol.parseCameraHello(StreamProtocol.encodeCameraHello(fullHd.copy(width = 8))))
        assertNull(StreamProtocol.parseCameraHello(StreamProtocol.encodeCameraHello(fullHd.copy(width = 7682))))
        assertNull(StreamProtocol.parseCameraHello(StreamProtocol.encodeCameraHello(fullHd.copy(bitrateKbps = 50))))
        assertNull(StreamProtocol.parseCameraHello(StreamProtocol.encodeCameraHello(fullHd.copy(bitrateKbps = 300_000))))
        val uhd = fullHd.copy(width = 3840, height = 2160, fps = 60)
        assertEquals(uhd, StreamProtocol.parseCameraHello(StreamProtocol.encodeCameraHello(uhd)))
    }

    @Test fun videoHeaderAllowsKeyframesBeyondTheAudioLimit() {
        val big = header(200_000, 7, 1234)
        assertEquals(PacketHeader(200_000, 7, 1234), StreamProtocol.parseVideoHeader(big))
        assertNull(StreamProtocol.parseHeader(big)) // el audio sigue limitado a 64 KiB
        assertNotNull(StreamProtocol.parseVideoHeader(header(StreamProtocol.MAX_VIDEO_PAYLOAD_BYTES, 0, 0)))
        assertNull(StreamProtocol.parseVideoHeader(header(StreamProtocol.MAX_VIDEO_PAYLOAD_BYTES + 1, 0, 0)))
        assertNull(StreamProtocol.parseVideoHeader(header(0, 0, 0)))
        assertNull(StreamProtocol.parseVideoHeader(header(-1, 0, 0))) // 4 GB sin signo
        assertArrayEquals(header(200_000, 7, 1234), StreamProtocol.encodeVideoHeader(200_000, 7, 1234))
    }

    @Test fun keyframeRequestIsOneByteKAndRejectsOthers() {
        assertTrue(StreamProtocol.parseKeyframeRequest(bytes(0x4B)))
        assertFalse(StreamProtocol.parseKeyframeRequest(bytes(0x50))) // un ping no es una petición
        assertFalse(StreamProtocol.parseKeyframeRequest(ByteArray(0)))
    }

    @Test fun isH264KeyframeDetectsIdrAndRejectsOtherFrames() {
        val sps = bytes(0, 0, 0, 1, 0x67, 0x42, 0x00, 0x1F)
        val pps = bytes(0, 0, 0, 1, 0x68, 0xCE)
        val idr = bytes(0, 0, 1, 0x65, 0x88, 0x84)
        val delta = bytes(0, 0, 0, 1, 0x41, 0x9A, 0x24)
        val sei = bytes(0, 0, 1, 0x06, 0x05, 0x01)

        assertTrue(StreamProtocol.isH264Keyframe(sps + pps + idr)) // SPS+PPS+IDR
        assertTrue(StreamProtocol.isH264Keyframe(sei + idr))       // SEI delante
        assertFalse(StreamProtocol.isH264Keyframe(delta))          // control negativo: fotograma P
        assertFalse(StreamProtocol.isH264Keyframe(sps + pps))      // solo parámetros
        assertFalse(StreamProtocol.isH264Keyframe(ByteArray(0)))
        assertFalse(StreamProtocol.isH264Keyframe(bytes(0x65, 0x88, 0x84))) // sin código de inicio
        assertFalse(StreamProtocol.isH264Keyframe(delta + bytes(0x65, 0x65))) // 0x65 dentro de los datos
    }

    @Test fun elapsedMsSurvivesThe32BitWrap() {
        assertEquals(20L, StreamProtocol.elapsedMs(10, 0xFFFFFFF6L)) // 10 ms hasta el 0 + 10 ms después
        assertEquals(80L, StreamProtocol.elapsedMs(1080, 1000))
    }
}
