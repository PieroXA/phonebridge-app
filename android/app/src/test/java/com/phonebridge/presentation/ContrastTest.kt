package com.phonebridge.presentation

import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import com.phonebridge.presentation.theme.Accent
import com.phonebridge.presentation.theme.DarkPbColors
import com.phonebridge.presentation.theme.LightPbColors
import com.phonebridge.presentation.theme.OnAccent
import com.phonebridge.presentation.theme.PbColors
import com.phonebridge.presentation.theme.ToolPalette
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.math.pow

/** Contraste WCAG 2.x de los pares texto/fondo reales de los tokens (criterio 3 de INI-02: ≥ 4,5:1). */
class ContrastTest {

    private fun channel(v: Int): Double {
        val s = v / 255.0
        return if (s <= 0.03928) s / 12.92 else ((s + 0.055) / 1.055).pow(2.4)
    }

    private fun luminance(color: Color): Double {
        val argb = color.toArgb()
        return 0.2126 * channel((argb shr 16) and 0xFF) + 0.7152 * channel((argb shr 8) and 0xFF) +
            0.0722 * channel(argb and 0xFF)
    }

    private fun ratio(a: Color, b: Color): Double {
        val (hi, lo) = luminance(a).let { la -> luminance(b).let { lb -> maxOf(la, lb) to minOf(la, lb) } }
        return (hi + 0.05) / (lo + 0.05)
    }

    private val tools = mapOf(
        "bocina" to ToolPalette.speaker, "mic" to ToolPalette.mic, "camara" to ToolPalette.camera,
        "pantalla" to ToolPalette.screen, "teclado" to ToolPalette.keyboard, "morse" to ToolPalette.morse,
        "remoto" to ToolPalette.remote,
    )

    /** Pares (nombre, texto, fondo) que la UI dibuja de verdad en un tema. */
    private fun pairs(c: PbColors): List<Triple<String, Color, Color>> = tools.flatMap { (name, tool) ->
        listOf(
            Triple("text/tinte $name", c.text, c.tint(tool)),
            Triple("sub/tinte $name", c.sub, c.tint(tool)),
            Triple("accentText/tinte $name", c.accentText, c.tint(tool)),
        )
    } + listOf(
        Triple("text/bg", c.text, c.bg),
        Triple("text/surface", c.text, c.surface),
        Triple("sub/bg", c.sub, c.bg),
        Triple("sub/surface", c.sub, c.surface),
        Triple("accentText/bg", c.accentText, c.bg),
        Triple("chipFg/chipBg", c.chipFg, c.chipBg),
        Triple("chipOnFg/chipOnBg", c.chipOnFg, c.chipOnBg),
        Triple("onStrongButton/strongButton", c.onStrongButton, c.strongButton),
        Triple("errorText/bg", c.errorText, c.bg),
        Triple("blanco/pillOff", Color.White, c.pillOff),
        Triple("blanco/pillOk", Color.White, c.pillOk),
        Triple("blanco/pillErr", Color.White, c.pillErr),
        Triple("OnAccent/Accent", OnAccent, Accent),
    )

    @Test fun everyTextPairMeetsWcagAaInBothThemes() {
        val failures = listOf("oscuro" to DarkPbColors, "claro" to LightPbColors).flatMap { (theme, colors) ->
            pairs(colors).filter { (_, fg, bg) -> ratio(fg, bg) < 4.5 }
                .map { (name, fg, bg) -> "$theme $name = ${"%.2f".format(ratio(fg, bg))}" }
        }
        assertTrue("Pares bajo 4,5:1: $failures", failures.isEmpty())
    }

    // Control negativo: la métrica distingue lo bueno de lo malo (negro/blanco = 21; gris #777 sobre blanco < 4,5).
    @Test fun theMetricMatchesKnownValuesAndDetectsAWeakPair() {
        assertEquals(21.0, ratio(Color.Black, Color.White), 0.01)
        assertTrue(ratio(Color(0xFF777777), Color.White) < 4.5)
        assertTrue(ratio(Color(0xFF595959), Color.White) >= 4.5)
    }
}
