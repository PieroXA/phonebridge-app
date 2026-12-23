package com.phonebridge

import android.app.Application
import android.os.Process
import android.util.Log
import androidx.lifecycle.ViewModel
import androidx.lifecycle.ViewModelProvider
import com.phonebridge.application.AudioReceiver
import com.phonebridge.application.SettingsStore
import com.phonebridge.infrastructure.AudioTrackSink
import com.phonebridge.infrastructure.SharedPrefsSettingsStore
import com.phonebridge.infrastructure.TcpPacketConnector
import com.phonebridge.presentation.AppearanceViewModel
import com.phonebridge.presentation.SpeakerViewModel

/**
 * Raíz de composición: el único lugar que conoce todas las capas y conecta adaptadores con puertos.
 * (Sin contenedor de inyección: el cableado manual cabe en esta clase.)
 */
class PhoneBridgeApp : Application() {
    lateinit var container: AppContainer
        private set

    override fun onCreate() {
        super.onCreate()
        container = AppContainer(this)
    }
}

class AppContainer(app: Application) {
    private val settings: SettingsStore = SharedPrefsSettingsStore(app)

    /** Una instancia por proceso; el ViewModel la detiene en `onCleared`. */
    private fun newReceiver() = AudioReceiver(
        connector = TcpPacketConnector(),
        sinkFactory = { format, volume -> AudioTrackSink(format, volume) },
        log = { Log.i("PhoneBridge", it) },
        workerInit = { Process.setThreadPriority(Process.THREAD_PRIORITY_URGENT_AUDIO) },
    )

    val viewModelFactory: ViewModelProvider.Factory = object : ViewModelProvider.Factory {
        @Suppress("UNCHECKED_CAST")
        override fun <T : ViewModel> create(modelClass: Class<T>): T {
            return when (modelClass) {
                SpeakerViewModel::class.java -> SpeakerViewModel(newReceiver(), settings)
                AppearanceViewModel::class.java -> AppearanceViewModel(settings)
                else -> throw IllegalArgumentException("ViewModel desconocido: $modelClass")
            } as T
        }
    }
}
