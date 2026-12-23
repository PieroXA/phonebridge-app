package com.phonebridge.presentation.components

import android.provider.Settings
import androidx.compose.animation.core.RepeatMode
import androidx.compose.animation.core.animateFloat
import androidx.compose.animation.core.infiniteRepeatable
import androidx.compose.animation.core.rememberInfiniteTransition
import androidx.compose.animation.core.tween
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxHeight
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.selection.selectable
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableFloatStateOf
import androidx.compose.runtime.setValue
import androidx.compose.runtime.remember
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.semantics.LiveRegionMode
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.liveRegion
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.phonebridge.presentation.PillKind
import com.phonebridge.presentation.shell.ToolEntry
import com.phonebridge.presentation.theme.Pb

/** Píldora de estado: icono + texto (nunca solo color, `a11y-not-color-only`). */
@Composable
fun StatusPill(kind: PillKind, text: String, modifier: Modifier = Modifier) {
    val c = Pb.colors
    val (bg, icon) = when (kind) {
        PillKind.OFF -> c.pillOff to IconPaths.CLOCK
        PillKind.OK -> c.pillOk to IconPaths.CHECK
        PillKind.ERR -> c.pillErr to IconPaths.ALERT
    }
    Row(
        modifier
            .semantics { liveRegion = LiveRegionMode.Polite }
            .heightIn(min = 40.dp)
            .clip(RoundedCornerShape(12.dp))
            .background(bg)
            .padding(start = 10.dp, end = 14.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(6.dp),
    ) {
        PathIcon(icon, Color.White, size = 18.dp, strokeWidth = 2.2f)
        Text(text, color = Color.White, style = MaterialTheme.typography.labelMedium)
    }
}

/** Filtro de categoría (selección única). */
@Composable
fun PbChip(label: String, selected: Boolean, onClick: () -> Unit, modifier: Modifier = Modifier) {
    val c = Pb.colors
    Box(
        modifier
            .heightIn(min = 48.dp)
            .clip(RoundedCornerShape(14.dp))
            .background(if (selected) c.chipOnBg else c.chipBg)
            .selectable(selected = selected, role = Role.RadioButton, onClick = onClick)
            .padding(horizontal = 18.dp),
        contentAlignment = Alignment.Center,
    ) {
        Text(label, color = if (selected) c.chipOnFg else c.chipFg, style = MaterialTheme.typography.labelLarge)
    }
}

class SegmentOption(val label: String, val description: String = label)

/** Control segmentado (tema, idioma): un solo valor activo, cada opción con ≥ 48 dp de alto. */
@Composable
fun SegmentedControl(options: List<SegmentOption>, selectedIndex: Int, onSelect: (Int) -> Unit, modifier: Modifier = Modifier) {
    val c = Pb.colors
    Row(
        modifier
            .fillMaxWidth()
            .clip(RoundedCornerShape(14.dp))
            .background(c.chipBg)
            .padding(4.dp),
        horizontalArrangement = Arrangement.spacedBy(4.dp),
    ) {
        options.forEachIndexed { i, o ->
            val on = i == selectedIndex
            Box(
                Modifier
                    .weight(1f)
                    .heightIn(min = 48.dp)
                    .clip(RoundedCornerShape(10.dp))
                    .background(if (on) c.chipOnBg else Color.Transparent)
                    .selectable(selected = on, role = Role.RadioButton, onClick = { onSelect(i) })
                    .semantics { contentDescription = o.description }
                    .padding(horizontal = 4.dp),
                contentAlignment = Alignment.Center,
            ) {
                Text(
                    o.label, color = if (on) c.chipOnFg else c.chipFg, style = MaterialTheme.typography.labelMedium,
                    textAlign = TextAlign.Center,
                )
            }
        }
    }
}

/** Barras del ecualizador mientras suena; quietas si el usuario quitó las animaciones del sistema. */
@Composable
fun EqBars(active: Boolean, color: Color, modifier: Modifier = Modifier) {
    val context = LocalContext.current
    val animationsOn = remember {
        Settings.Global.getFloat(context.contentResolver, Settings.Global.ANIMATOR_DURATION_SCALE, 1f) != 0f
    }
    val transition = rememberInfiniteTransition(label = "eq")
    Row(modifier.height(18.dp), horizontalArrangement = Arrangement.spacedBy(3.dp), verticalAlignment = Alignment.Bottom) {
        repeat(4) { i ->
            val s = if (active && animationsOn) {
                transition.animateFloat(
                    initialValue = 0.25f, targetValue = 1f, label = "bar$i",
                    animationSpec = infiniteRepeatable(tween(450 + i * 70), RepeatMode.Reverse),
                ).value
            } else if (active) 0.7f else 0.25f
            Box(
                Modifier
                    .width(4.dp)
                    .fillMaxHeight(s)
                    .clip(RoundedCornerShape(2.dp))
                    .background(color)
            )
        }
    }
}

/** Baldosa cuadrada con el dibujo de una herramienta. */
@Composable
fun ToolTile(tool: ToolEntry, tile: Dp, art: Dp, radius: Dp, modifier: Modifier = Modifier) {
    Box(
        modifier
            .size(tile)
            .clip(RoundedCornerShape(radius))
            .background(tool.colors.vivid),
        contentAlignment = Alignment.Center,
    ) {
        ToolArt(tool.art, tool.colors.vivid, size = art)
    }
}

@Composable
fun SectionTitle(text: String, modifier: Modifier = Modifier) {
    Text(text, color = Pb.colors.text, style = MaterialTheme.typography.headlineMedium, modifier = modifier)
}

/** Reborde de las tarjetas con el color de borde del tema. */
fun Modifier.pbBorder(color: Color, radius: Dp = 20.dp): Modifier =
    this.border(1.dp, color, RoundedCornerShape(radius))

/**
 * Texto de una sola línea que se encoge solo lo necesario para caber en el ancho disponible (menú inferior, marca).
 * Parte del tamaño que pide el usuario (sin tope), así que sigue escalando con la fuente del sistema; si no cabe,
 * baja un 10 % por paso hasta [minScale] y solo entonces se acorta con «…».
 */
@Composable
fun FitText(
    text: String,
    color: Color,
    style: TextStyle,
    modifier: Modifier = Modifier,
    minScale: Float = 0.6f,
) {
    val fontScale = LocalDensity.current.fontScale
    var shrink by remember(text, fontScale) { mutableFloatStateOf(1f) }
    Text(
        text, modifier, color = color, style = style.copy(fontSize = style.fontSize * shrink),
        // Con «…» el texto no informa de que desborda; por eso se recorta mientras encoge y solo al final se acorta.
        maxLines = 1, softWrap = false, overflow = if (shrink > minScale) TextOverflow.Clip else TextOverflow.Ellipsis,
        onTextLayout = { if (it.didOverflowWidth && shrink > minScale) shrink = maxOf(minScale, shrink * 0.9f) },
    )
}
