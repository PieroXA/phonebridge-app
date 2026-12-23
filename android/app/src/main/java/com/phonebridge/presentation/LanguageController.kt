package com.phonebridge.presentation

import android.content.res.Resources
import androidx.appcompat.app.AppCompatDelegate
import androidx.core.os.LocaleListCompat

/** Idiomas que ofrece la app (código BCP-47 corto y nombre en su propio idioma). */
enum class AppLanguage(val tag: String, val short: String, val nativeName: String) {
    ES("es", "ES", "Español"),
    EN("en", "EN", "English"),
    PT("pt", "PT", "Português"),
    FR("fr", "FR", "Français"),
    DE("de", "DE", "Deutsch");

    companion object {
        /** El idioma de [tag] (p. ej. «pt-BR» → PT), o inglés (el idioma por defecto de los recursos) si no se ofrece. */
        fun fromTag(tag: String?): AppLanguage {
            val code = tag?.substringBefore('-')?.substringBefore('_')?.lowercase()
            return entries.firstOrNull { it.tag == code } ?: EN
        }
    }
}

/**
 * Cambia y lee el idioma de la app con la API estándar de idioma por app: AppCompat lo guarda, lo aplica
 * también en Android < 13 y lo muestra en los ajustes del sistema. Sin elección, la app sigue al sistema.
 */
object LanguageController {
    fun current(): AppLanguage {
        val chosen = AppCompatDelegate.getApplicationLocales()
        if (!chosen.isEmpty) return AppLanguage.fromTag(chosen[0]?.toLanguageTag())
        // Sin elección: el primer idioma del sistema que la app ofrece (Android hace la misma búsqueda).
        val system = Resources.getSystem().configuration.locales
        return (0 until system.size()).firstNotNullOfOrNull { i ->
            AppLanguage.entries.firstOrNull { it.tag == system[i].language }
        } ?: AppLanguage.EN
    }

    /** Aplica el idioma; la Activity se recrea sola y el estado vive en los ViewModel. */
    fun set(language: AppLanguage) {
        AppCompatDelegate.setApplicationLocales(LocaleListCompat.forLanguageTags(language.tag))
    }
}
