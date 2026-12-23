package com.phonebridge.infrastructure

import android.content.Context
import com.phonebridge.application.SettingsStore
import com.phonebridge.domain.ThemeMode

/** Adaptador de [SettingsStore] sobre SharedPreferences. */
class SharedPrefsSettingsStore(context: Context) : SettingsStore {
    private val prefs = context.getSharedPreferences("phonebridge", Context.MODE_PRIVATE)

    override var host: String
        get() = prefs.getString(KEY_HOST, "") ?: ""
        set(value) = prefs.edit().putString(KEY_HOST, value).apply()

    override var port: String
        get() = prefs.getString(KEY_PORT, DEFAULT_PORT) ?: DEFAULT_PORT
        set(value) = prefs.edit().putString(KEY_PORT, value).apply()

    override var volume: Float
        get() = prefs.getFloat(KEY_VOLUME, 1f)
        set(value) = prefs.edit().putFloat(KEY_VOLUME, value).apply()

    override var themeMode: ThemeMode
        get() = ThemeMode.entries.firstOrNull { it.name == prefs.getString(KEY_THEME, null) } ?: ThemeMode.SYSTEM
        set(value) = prefs.edit().putString(KEY_THEME, value.name).apply()

    private companion object {
        const val KEY_HOST = "host"
        const val KEY_PORT = "port"
        const val KEY_VOLUME = "volume"
        const val KEY_THEME = "theme"
        const val DEFAULT_PORT = "48123"
    }
}
