package com.phonebridge.presentation

import android.content.Intent
import android.graphics.Color
import android.os.Bundle
import androidx.activity.SystemBarStyle
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.activity.viewModels
import androidx.appcompat.app.AppCompatActivity
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.collectAsState
import androidx.compose.runtime.getValue
import com.phonebridge.PhoneBridgeApp
import com.phonebridge.domain.ThemeMode
import com.phonebridge.presentation.shell.AppShell
import com.phonebridge.presentation.theme.PhoneBridgeTheme

/** AppCompat (no solo Component) para que el idioma por app funcione también en Android < 13. */
class MainActivity : AppCompatActivity() {
    private val factory get() = (application as PhoneBridgeApp).container.viewModelFactory
    private val speaker: SpeakerViewModel by viewModels { factory }
    private val appearance: AppearanceViewModel by viewModels { factory }

    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        handleAutoConnect(intent)
        setContent {
            val mode by appearance.themeMode.collectAsState()
            val systemDark = (resources.configuration.uiMode and android.content.res.Configuration.UI_MODE_NIGHT_MASK) ==
                android.content.res.Configuration.UI_MODE_NIGHT_YES
            val dark = when (mode) {
                ThemeMode.DARK -> true
                ThemeMode.LIGHT -> false
                ThemeMode.SYSTEM -> systemDark
            }
            // Barras del sistema transparentes con iconos que contrastan con el tema elegido.
            DisposableEffect(dark) {
                val style = if (dark) SystemBarStyle.dark(Color.TRANSPARENT) else SystemBarStyle.light(Color.TRANSPARENT, Color.TRANSPARENT)
                enableEdgeToEdge(statusBarStyle = style, navigationBarStyle = style)
                onDispose { }
            }
            PhoneBridgeTheme(mode) { AppShell(speaker, appearance) }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        setIntent(intent)
        handleAutoConnect(intent)
    }

    /** Orden de conexión automática enviada por el PC por USB (solo se acepta loopback; ver [AutoConnect]). */
    private fun handleAutoConnect(intent: Intent?) {
        intent ?: return
        speaker.autoConnect(
            intent.getBooleanExtra(AutoConnect.EXTRA_AUTOCONNECT, false),
            intent.getStringExtra(AutoConnect.EXTRA_HOST),
            intent.getIntExtra(AutoConnect.EXTRA_PORT, 0),
        )
    }
}
