package com.phonebridge.presentation

import androidx.lifecycle.ViewModel
import com.phonebridge.application.SettingsStore
import com.phonebridge.domain.ThemeMode
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/** Preferencia de aspecto (Auto / Claro / Oscuro). El idioma lo guarda y aplica el sistema (ver [LanguageController]). */
class AppearanceViewModel(private val settings: SettingsStore) : ViewModel() {
    private val _themeMode = MutableStateFlow(settings.themeMode)
    val themeMode: StateFlow<ThemeMode> = _themeMode.asStateFlow()

    fun setThemeMode(mode: ThemeMode) {
        _themeMode.value = mode
        settings.themeMode = mode
    }
}
