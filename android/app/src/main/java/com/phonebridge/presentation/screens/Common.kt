package com.phonebridge.presentation.screens

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ExperimentalLayoutApi
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.CornerRadius
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.geometry.Size
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.Path
import androidx.compose.ui.graphics.StrokeCap
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.graphics.drawscope.withTransform
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.clearAndSetSemantics
import androidx.compose.ui.unit.Dp
import androidx.compose.ui.unit.dp
import com.phonebridge.R
import com.phonebridge.presentation.SpeakerUi
import com.phonebridge.presentation.components.FitText
import com.phonebridge.presentation.components.IconPaths
import com.phonebridge.presentation.components.PathIcon
import com.phonebridge.presentation.components.StatusPill
import com.phonebridge.presentation.components.ToolTile
import com.phonebridge.presentation.shell.ToolEntry
import com.phonebridge.presentation.theme.Accent
import com.phonebridge.presentation.theme.OnAccent
import com.phonebridge.presentation.theme.Pb

/** Logo de la marca: baldosa de acento con el arco del puente. Decorativo (el nombre ya está en el texto). */
@Composable
fun Logo(size: Dp, modifier: Modifier = Modifier) {
    Canvas(modifier.size(size).clearAndSetSemantics { }) {
        val s = this.size.minDimension / 48f
        withTransform({ scale(s, s, pivot = Offset.Zero) }) {
            drawRoundRect(Accent, size = Size(48f, 48f), cornerRadius = CornerRadius(14f, 14f))
            val arc = Path().apply { moveTo(11f, 31f); relativeCubicTo(0f, -12f, 26f, -12f, 26f, 0f) }
            drawPath(arc, OnAccent, style = Stroke(width = 3.4f, cap = StrokeCap.Round))
            drawCircle(OnAccent, radius = 3.8f, center = Offset(11f, 31f))
            drawCircle(OnAccent, radius = 3.8f, center = Offset(37f, 31f))
        }
    }
}

/** Cabecera común: marca y estado de la conexión. */
@OptIn(ExperimentalLayoutApi::class)
@Composable
fun AppHeader(ui: SpeakerUi, modifier: Modifier = Modifier) {
    val c = Pb.colors
    // FlowRow: con texto grande la píldora pasa a la línea siguiente en vez de apretar (y cortar) el nombre.
    FlowRow(
        modifier.fillMaxWidth().padding(start = 18.dp, end = 18.dp, top = 14.dp),
        horizontalArrangement = Arrangement.SpaceBetween,
        verticalArrangement = Arrangement.spacedBy(10.dp),
    ) {
        Row(Modifier.align(Alignment.CenterVertically), verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
            Logo(38.dp)
            FitText(stringResource(R.string.app_name), c.text, MaterialTheme.typography.titleLarge)
        }
        StatusPill(ui.pill, stringResource(ui.pillText), Modifier.align(Alignment.CenterVertically))
    }
}

/** Fila de una herramienta (baldosa de color + nombre + subtítulo). Solo es pulsable si ya existe su pantalla. */
@Composable
fun ToolRow(tool: ToolEntry, subtitle: String, onOpen: () -> Unit, modifier: Modifier = Modifier) {
    val c = Pb.colors
    val click = if (tool.available) Modifier.clickable(role = Role.Button, onClick = onOpen) else Modifier
    Row(
        modifier.fillMaxWidth().heightIn(min = 72.dp).then(click).padding(vertical = 10.dp),
        verticalAlignment = Alignment.CenterVertically,
        horizontalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        ToolTile(tool, tile = 52.dp, art = 36.dp, radius = 14.dp)
        Column(Modifier.weight(1f)) {
            Text(stringResource(tool.name), color = c.text, style = MaterialTheme.typography.titleMedium)
            Text(subtitle, color = c.sub, style = MaterialTheme.typography.bodyMedium)
        }
        if (tool.available) PathIcon(IconPaths.CHEVRON, c.sub, size = 20.dp, strokeWidth = 2f)
    }
}

/** Botón principal del producto: acento, texto oscuro, ≥ 48 dp. */
@Composable
fun PrimaryButton(text: String, onClick: () -> Unit, modifier: Modifier = Modifier) {
    Box(
        modifier.heightIn(min = 52.dp).clip(RoundedCornerShape(26.dp)).background(Accent)
            .clickable(role = Role.Button, onClick = onClick).padding(horizontal = 28.dp),
        contentAlignment = Alignment.Center,
    ) { Text(text, color = OnAccent, style = MaterialTheme.typography.titleSmall) }
}

/** Botón secundario con borde (acciones que no son la principal de la pantalla). */
@Composable
fun OutlinedPill(text: String, modifier: Modifier = Modifier, color: Color = Pb.colors.sub) {
    Box(
        modifier.heightIn(min = 48.dp).clip(RoundedCornerShape(24.dp)).border(1.5.dp, Pb.colors.border, RoundedCornerShape(24.dp))
            .padding(horizontal = 22.dp),
        contentAlignment = Alignment.Center,
    ) { Text(text, color = color, style = MaterialTheme.typography.labelLarge) }
}
