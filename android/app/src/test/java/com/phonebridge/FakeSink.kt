package com.phonebridge

import com.phonebridge.application.PcmSink
import com.phonebridge.domain.AudioStreamFormat
import java.io.ByteArrayOutputStream
import java.util.concurrent.CopyOnWriteArrayList

/**
 * Sumidero falso: guarda lo escrito y permite simular bloqueos, underruns y la reproducción.
 * [bufferedFrames] = escrito − consumido. El consumo es manual ([consume]) o, con [realTime], sigue el
 * reloj real a 48 kHz desde `play()` (para pruebas con sockets reales).
 */
class FakeSink(val format: AudioStreamFormat, initialVolume: Float) : PcmSink {
    @Volatile var currentVolume = initialVolume
    val data = ByteArrayOutputStream()
    val writes = CopyOnWriteArrayList<Int>()
    @Volatile var released = false
    @Volatile var played = false
    @Volatile var blockFirstWriteMs = 0L
    @Volatile var realTime = false
    @Volatile override var underrunCount = 0
    /** Tamaños de búfer pedidos por el receptor, en orden. */
    val bufferSizesMs = CopyOnWriteArrayList<Int>()

    @Volatile private var writtenFrames = 0L
    @Volatile private var consumedFrames = 0L
    @Volatile private var playStartNs = 0L
    private var first = true

    /** Frames escritos que aún no han "sonado". Asignarlo fija el valor exacto (consume o añade la diferencia). */
    override var bufferedFrames: Int
        get() {
            val real = if (realTime && played) (System.nanoTime() - playStartNs) * 48 / 1_000_000 else 0L
            return maxOf(0L, writtenFrames - consumedFrames - real).toInt()
        }
        set(value) { consumedFrames = writtenFrames - value - realConsumed() }

    private fun realConsumed() = if (realTime && played) (System.nanoTime() - playStartNs) * 48 / 1_000_000 else 0L

    override fun play() { playStartNs = System.nanoTime(); played = true }
    override fun write(data: ByteArray, offset: Int, length: Int) {
        if (first && blockFirstWriteMs > 0) { first = false; Thread.sleep(blockFirstWriteMs) }
        synchronized(this.data) { this.data.write(data, offset, length) }
        writtenFrames += length / 4 // PCM16 estéreo
        writes.add(length)
    }
    override fun setVolume(volume: Float) { currentVolume = volume }
    override fun setBufferSizeMs(ms: Int) { bufferSizesMs.add(ms) }
    override fun release() { released = true }

    /** El reproductor consume [frames] (o todo lo que haya si es más). */
    fun consume(frames: Int) { consumedFrames += minOf(frames.toLong(), bufferedFrames.toLong()) }
    fun bytes(): ByteArray = synchronized(data) { data.toByteArray() }
}
