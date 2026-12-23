package com.phonebridge.infrastructure

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import com.phonebridge.application.PcmSink
import com.phonebridge.domain.AudioStreamFormat
import java.io.IOException

/** Adaptador de [PcmSink] sobre [AudioTrack] en modo streaming y baja latencia. */
class AudioTrackSink(format: AudioStreamFormat, volume: Float) : PcmSink {
    private val track: AudioTrack
    @Volatile private var released = false
    private val bytesPerFrame = format.bytesPerFrame
    private val sampleRate = format.sampleRate
    @Volatile private var framesWritten = 0L

    init {
        val channelMask =
            if (format.channels == 1) AudioFormat.CHANNEL_OUT_MONO else AudioFormat.CHANNEL_OUT_STEREO
        val minBuffer = AudioTrack.getMinBufferSize(
            format.sampleRate, channelMask, AudioFormat.ENCODING_PCM_16BIT
        )
        if (minBuffer <= 0) throw IOException("Formato de audio no soportado por el dispositivo: $format")

        // Capacidad máxima del búfer (≥ 250 ms, por encima del objetivo máximo + margen). El nivel con el que
        // el AudioTrack arranca y su latencia real los fija el receptor con setBufferSizeMs (LatencyTarget).
        val bufferBytes = maxOf(minBuffer * 2, format.sampleRate * format.bytesPerFrame / 4)

        track = AudioTrack.Builder()
            .setAudioAttributes(
                AudioAttributes.Builder()
                    .setUsage(AudioAttributes.USAGE_MEDIA)
                    .setContentType(AudioAttributes.CONTENT_TYPE_MUSIC)
                    .build()
            )
            .setAudioFormat(
                AudioFormat.Builder()
                    .setEncoding(AudioFormat.ENCODING_PCM_16BIT)
                    .setSampleRate(format.sampleRate)
                    .setChannelMask(channelMask)
                    .build()
            )
            .setBufferSizeInBytes(bufferBytes)
            .setTransferMode(AudioTrack.MODE_STREAM)
            .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
            .build()
        if (track.state != AudioTrack.STATE_INITIALIZED) {
            track.release()
            throw IOException("No se pudo inicializar AudioTrack")
        }
        track.setVolume(volume)
    }

    override fun play() = track.play()

    override fun write(data: ByteArray, offset: Int, length: Int) {
        var done = 0
        while (done < length) {
            val n = track.write(data, offset + done, length - done, AudioTrack.WRITE_BLOCKING)
            if (n < 0) throw IOException("AudioTrack.write falló con código $n")
            done += n
            framesWritten += n / bytesPerFrame
        }
    }

    override fun setVolume(volume: Float) {
        if (!released) track.setVolume(volume.coerceIn(0f, 1f))
    }

    override fun setBufferSizeMs(ms: Int) {
        if (released) return
        // El sistema acota el valor (mínimo del dispositivo, máximo = capacidad): es de mejor esfuerzo.
        track.bufferSizeInFrames = maxOf(1, sampleRate * ms / 1000)
    }

    override val bufferedFrames: Int
        get() = if (released) 0 else ((framesWritten - track.playbackHeadPosition.toLong()) and 0xFFFFFFFFL).toInt() // aritmética u32: sobrevive al giro del contador

    override val underrunCount: Int
        get() = if (released) 0 else track.underrunCount

    override fun release() {
        if (released) return
        released = true
        try { track.pause(); track.flush() } catch (_: IllegalStateException) {}
        track.release()
    }
}
