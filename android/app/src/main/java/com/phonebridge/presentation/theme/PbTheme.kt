package com.phonebridge.presentation.theme

import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.ColorScheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Typography
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.ui.text.ExperimentalTextApi
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.Font
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontVariation
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.sp
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import com.phonebridge.R
import com.phonebridge.domain.ThemeMode

/** Lexend (SIL OFL 1.1, ver docs/licenses): fuente variable cargada con el peso pedido en cada estilo. */
@OptIn(ExperimentalTextApi::class)
val Lexend = FontFamily(
    listOf(300, 400, 500, 600, 700).map { w ->
        Font(R.font.lexend, FontWeight(w), variationSettings = FontVariation.Settings(FontVariation.weight(w)))
    }
)

/** Roles tipográficos de la app (`type-roles`): todo el texto sale de aquí. */
val PbTypography = Typography(
    headlineLarge = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.SemiBold, fontSize = 26.sp, lineHeight = 32.sp, letterSpacing = (-0.26).sp),
    headlineMedium = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.SemiBold, fontSize = 22.sp, lineHeight = 28.sp),
    titleLarge = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.SemiBold, fontSize = 20.sp, lineHeight = 26.sp, letterSpacing = (-0.2).sp),
    titleMedium = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.Medium, fontSize = 17.sp, lineHeight = 22.sp),
    titleSmall = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.SemiBold, fontSize = 16.sp, lineHeight = 22.sp),
    bodyLarge = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.Normal, fontSize = 16.sp, lineHeight = 22.sp),
    bodyMedium = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.Normal, fontSize = 14.sp, lineHeight = 20.sp),
    bodySmall = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.Normal, fontSize = 13.sp, lineHeight = 18.sp),
    labelLarge = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.Medium, fontSize = 15.sp, lineHeight = 20.sp),
    labelMedium = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.Medium, fontSize = 14.sp, lineHeight = 18.sp),
    labelSmall = TextStyle(fontFamily = Lexend, fontWeight = FontWeight.Medium, fontSize = 13.sp, lineHeight = 16.sp),
)

/** Acceso corto a los tokens del tema actual: `Pb.colors.text`. */
object Pb {
    val colors: PbColors
        @Composable get() = LocalPbColors.current
}

private fun scheme(c: PbColors): ColorScheme =
    (if (c.isDark) darkColorScheme() else lightColorScheme()).copy(
        primary = Accent, onPrimary = OnAccent,
        background = c.bg, onBackground = c.text,
        surface = c.surface, onSurface = c.text, surfaceVariant = c.surface2, onSurfaceVariant = c.sub,
        outline = c.border, outlineVariant = c.border,
        surfaceContainerLow = c.sheet, surfaceContainerHigh = c.sheet, surfaceContainerHighest = c.sheet,
    )

/** Decide claro/oscuro según la preferencia del usuario (o el sistema) y publica los tokens. */
@Composable
fun PhoneBridgeTheme(mode: ThemeMode, content: @Composable () -> Unit) {
    val dark = when (mode) {
        ThemeMode.DARK -> true
        ThemeMode.LIGHT -> false
        ThemeMode.SYSTEM -> isSystemInDarkTheme()
    }
    val colors = if (dark) DarkPbColors else LightPbColors
    CompositionLocalProvider(LocalPbColors provides colors) {
        MaterialTheme(colorScheme = scheme(colors), typography = PbTypography, content = content)
    }
}
