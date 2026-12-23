package com.phonebridge.presentation.shell

import androidx.annotation.StringRes
import com.phonebridge.R
import com.phonebridge.presentation.components.ArtPart
import com.phonebridge.presentation.components.ToolShapes
import com.phonebridge.presentation.theme.ToolColors
import com.phonebridge.presentation.theme.ToolPalette

enum class ToolCategory(@StringRes val label: Int) {
    AUDIO(R.string.cat_audio), IMAGE(R.string.cat_image), CONTROL(R.string.cat_control)
}

/**
 * Una herramienta del producto. El inicio y la lista solo recorren [ToolCatalog]: añadir una herramienta
 * es añadir una entrada aquí (con [route] cuando ya existe su pantalla), sin tocar el inicio (`shell-add-feature`).
 */
class ToolEntry(
    val id: String,
    @StringRes val name: Int,
    val category: ToolCategory,
    val colors: ToolColors,
    val art: List<ArtPart>,
    /** Pantalla de detalle; null mientras la herramienta es «Próximamente». */
    val route: String? = null,
) {
    val available: Boolean get() = route != null
}

object Routes {
    const val HOME = "home"
    const val TOOLS = "tools"
    const val DEVICES = "devices"
    const val SPEAKER = "speaker"
}

object ToolCatalog {
    const val SPEAKER_ID = "speaker"

    val all: List<ToolEntry> = listOf(
        ToolEntry(SPEAKER_ID, R.string.tool_speaker, ToolCategory.AUDIO, ToolPalette.speaker, ToolShapes.speaker, Routes.SPEAKER),
        ToolEntry("mic", R.string.tool_mic, ToolCategory.AUDIO, ToolPalette.mic, ToolShapes.mic),
        ToolEntry("camera", R.string.tool_camera, ToolCategory.IMAGE, ToolPalette.camera, ToolShapes.camera),
        ToolEntry("screen", R.string.tool_screen, ToolCategory.IMAGE, ToolPalette.screen, ToolShapes.screen),
        ToolEntry("keyboard", R.string.tool_keyboard, ToolCategory.CONTROL, ToolPalette.keyboard, ToolShapes.keyboard),
        ToolEntry("morse", R.string.tool_morse, ToolCategory.CONTROL, ToolPalette.morse, ToolShapes.morse),
        ToolEntry("remote", R.string.tool_remote, ToolCategory.CONTROL, ToolPalette.remote, ToolShapes.remote),
    )

    /** `null` = todas las categorías. */
    fun filtered(category: ToolCategory?): List<ToolEntry> =
        if (category == null) all else all.filter { it.category == category }
}
