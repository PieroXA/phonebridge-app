package com.phonebridge.presentation

import androidx.lifecycle.ViewModel
import com.phonebridge.application.AudioReceiver
import com.phonebridge.application.SettingsStore
import com.phonebridge.domain.ConnectionState
import com.phonebridge.domain.ReceiverStats
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/** Por qué no se pudo iniciar la conexión (la interfaz lo traduce al idioma del usuario). */
enum class ConnectError { INVALID_ADDRESS }

/**
 * Sobrevive a rotaciones y cambios de configuración (la Activity se recrea, esto no), de modo
 * que el audio no se corta al girar la pantalla ni al cambiar de idioma.
 * En la Fase 4 el receptor pasará a un servicio foreground; la UI seguirá igual.
 */
class SpeakerViewModel(
    private val receiver: AudioReceiver,
    private val settings: SettingsStore,
) : ViewModel() {
    val stats: StateFlow<ReceiverStats> = receiver.stats

    private val _volume = MutableStateFlow(settings.volume)
    val volume: StateFlow<Float> = _volume.asStateFlow()

    private val _host = MutableStateFlow(settings.host)
    val host: StateFlow<String> = _host.asStateFlow()
    private val _port = MutableStateFlow(settings.port)
    val port: StateFlow<String> = _port.asStateFlow()

    init {
        receiver.setVolume(_volume.value)
    }

    fun setHost(value: String) { _host.value = value }
    fun setPort(value: String) { _port.value = value }

    /** Usa la IP y el puerto actuales. Devuelve el error de validación, o null si se inició la conexión. */
    fun connect(): ConnectError? {
        val h = _host.value.trim()
        val p = _port.value.trim().toIntOrNull()
        if (h.isEmpty() || p == null || p !in 1..65535) return ConnectError.INVALID_ADDRESS
        settings.host = h
        settings.port = p.toString()
        receiver.start(h, p)
        return null
    }

    /**
     * Orden de conexión automática del PC (USB). Solo loopback ([AutoConnect.parse]); no toca la IP guardada para Wi-Fi
     * y no interrumpe una conexión que ya está en marcha. Devuelve si se inició la conexión.
     */
    fun autoConnect(autoconnect: Boolean, host: String?, port: Int): Boolean {
        val target = AutoConnect.parse(autoconnect, host, port) ?: return false
        if (receiver.stats.value.state != ConnectionState.IDLE) return false
        receiver.start(target.host, target.port)
        return true
    }

    fun disconnect() = receiver.stop()

    fun setVolume(value: Float) {
        _volume.value = value
        receiver.setVolume(value)
        settings.volume = value
    }

    override fun onCleared() {
        receiver.stop()
    }
}
