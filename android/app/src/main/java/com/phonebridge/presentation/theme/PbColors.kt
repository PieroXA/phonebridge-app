package com.phonebridge.presentation.theme

import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.graphics.Color

/** Color de acento de la marca (botones principales, barra de la pestaña activa). */
val Accent = Color(0xFFF26A21)

/** Texto sobre el acento: oscuro, contraste ≥ 4,5:1. */
val OnAccent = Color(0xFF151515)

/** Cada herramienta tiene su color vivo (el de su baldosa) y un tinte de fondo por tema. */
@Immutable
class ToolColors(val vivid: Color, val tintDark: Color, val tintLight: Color)

object ToolPalette {
    val speaker = ToolColors(Color(0xFFF0553A), Color(0xFF3A2019), Color(0xFFFBDCD3))
    val mic = ToolColors(Color(0xFF12A39A), Color(0xFF10332F), Color(0xFFCDEDE8))
    val camera = ToolColors(Color(0xFF3B62F0), Color(0xFF142A52), Color(0xFFD5E1FB))
    val screen = ToolColors(Color(0xFFF2B33D), Color(0xFF3D2E10), Color(0xFFF8E6B8))
    val keyboard = ToolColors(Color(0xFFE8679A), Color(0xFF3D1830), Color(0xFFF8D5E5))
    val morse = ToolColors(Color(0xFF5CAE4E), Color(0xFF173A1E), Color(0xFFD7EFD0))
    val remote = ToolColors(Color(0xFF8E6BE0), Color(0xFF2B2250), Color(0xFFE1DAF8))
}

/** Tokens de color de la app (se eligen por tema; las pantallas nunca usan hex sueltos). */
@Immutable
class PbColors(
    val isDark: Boolean,
    val bg: Color,
    val surface: Color,
    val surface2: Color,
    val sheet: Color,
    val border: Color,
    val text: Color,
    val sub: Color,
    val chipBg: Color,
    val chipFg: Color,
    val chipOnBg: Color,
    val chipOnFg: Color,
    /** Texto de acento (más oscuro en claro, más claro en oscuro) para cumplir el contraste. */
    val accentText: Color,
    val dim: Color,
    val handle: Color,
    val strongButton: Color,
    val onStrongButton: Color,
    val pillOff: Color,
    val pillOk: Color,
    val pillErr: Color,
    /** Texto de error sobre el fondo de la app (contraste ≥ 4,5:1 en ambos temas). */
    val errorText: Color,
) {
    fun tint(tool: ToolColors) = if (isDark) tool.tintDark else tool.tintLight
}

val DarkPbColors = PbColors(
    isDark = true,
    bg = Color(0xFF151515), surface = Color(0xFF1E1E1E), surface2 = Color(0xFF2A2A2A), sheet = Color(0xFF212121),
    border = Color(0x24FFFFFF), text = Color(0xFFF2F2F2), sub = Color(0xFFABABAB),
    chipBg = Color(0xFF262626), chipFg = Color(0xFFD6D6D6), chipOnBg = Color(0xFFEDEDED), chipOnFg = Color(0xFF151515),
    accentText = Color(0xFFFF8A3D), dim = Color(0x94000000), handle = Color(0xFF5A5A5A),
    strongButton = Color(0xFFFFFFFF), onStrongButton = Color(0xFF151515),
    pillOff = Color(0xFF3A3A3A), pillOk = Color(0xFF1F6F50), pillErr = Color(0xFF9B2E24), errorText = Color(0xFFFF8A7D),
)

val LightPbColors = PbColors(
    isDark = false,
    bg = Color(0xFFF7F6F3), surface = Color(0xFFFFFFFF), surface2 = Color(0xFFEFEDE8), sheet = Color(0xFFFFFFFF),
    border = Color(0x24000000), text = Color(0xFF151515), sub = Color(0xFF5A5A5A),
    chipBg = Color(0xFFECEAE5), chipFg = Color(0xFF333333), chipOnBg = Color(0xFF151515), chipOnFg = Color(0xFFFFFFFF),
    accentText = Color(0xFFA83206), dim = Color(0x61000000), handle = Color(0xFFC4C0B8),
    strongButton = Color(0xFF151515), onStrongButton = Color(0xFFFFFFFF),
    pillOff = Color(0xFF3A3A3A), pillOk = Color(0xFF1F6F50), pillErr = Color(0xFF9B2E24), errorText = Color(0xFFB3261E),
)

val LocalPbColors = staticCompositionLocalOf { DarkPbColors }
