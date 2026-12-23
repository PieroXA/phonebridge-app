package com.phonebridge.presentation.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.widthIn
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import com.phonebridge.R
import com.phonebridge.presentation.ConnectError
import com.phonebridge.presentation.SpeakerUi
import com.phonebridge.presentation.components.PbChip
import com.phonebridge.presentation.components.SectionTitle
import com.phonebridge.presentation.components.ToolTile
import com.phonebridge.presentation.shell.ToolCatalog
import com.phonebridge.presentation.shell.ToolCategory
import com.phonebridge.presentation.shell.ToolEntry
import com.phonebridge.presentation.theme.Pb

/** Subtítulo de una herramienta: el estado de la bocina, o «Próximamente». */
@Composable
internal fun toolStatus(tool: ToolEntry, ui: SpeakerUi, error: ConnectError?): String = when {
    !tool.available -> stringResource(R.string.tool_soon)
    error != null -> stringResource(R.string.error_invalid_address)
    else -> stringResource(ui.statusText)
}

@Composable
fun HomeScreen(
    ui: SpeakerUi,
    error: ConnectError?,
    onPrimary: () -> Unit,
    onOpenTool: (ToolEntry) -> Unit,
    modifier: Modifier = Modifier,
) {
    val c = Pb.colors
    var filterIndex by rememberSaveable { mutableStateOf(0) } // 0 = todas
    val categories = listOf<ToolCategory?>(null) + ToolCategory.entries
    val tools = ToolCatalog.filtered(categories[filterIndex])

    Column(modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(bottom = 16.dp)) {
        AppHeader(ui)

        Row(
            Modifier.horizontalScroll(rememberScrollState()).padding(start = 18.dp, end = 18.dp, top = 16.dp),
            horizontalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            categories.forEachIndexed { i, cat ->
                PbChip(
                    label = stringResource(cat?.label ?: R.string.cat_all),
                    selected = i == filterIndex, onClick = { filterIndex = i },
                )
            }
        }

        if (tools.isEmpty()) {
            Text(stringResource(R.string.tools_empty), color = c.sub, modifier = Modifier.padding(18.dp))
        } else {
            LazyRow(
                contentPadding = PaddingValues(horizontal = 18.dp),
                horizontalArrangement = Arrangement.spacedBy(12.dp),
                modifier = Modifier.padding(top = 16.dp),
            ) {
                items(tools.take(3), key = { it.id }) { tool ->
                    ToolCard(tool, ui, error, onPrimary, onOpenTool)
                }
            }
        }

        SectionTitle(stringResource(R.string.your_tools), Modifier.padding(start = 18.dp, end = 18.dp, top = 22.dp, bottom = 4.dp))
        Column(Modifier.padding(horizontal = 18.dp)) {
            tools.forEach { tool ->
                ToolRow(tool, toolStatus(tool, ui, error), onOpen = { onOpenTool(tool) })
            }
        }
    }
}

/** Tarjeta grande del carrusel: tinte de la herramienta, baldosa, nombre, categoría y acción. */
@Composable
private fun ToolCard(tool: ToolEntry, ui: SpeakerUi, error: ConnectError?, onPrimary: () -> Unit, onOpenTool: (ToolEntry) -> Unit) {
    val c = Pb.colors
    Column(
        Modifier
            .widthIn(min = 280.dp, max = 318.dp)
            .clip(RoundedCornerShape(26.dp))
            .background(c.tint(tool.colors))
            .padding(horizontal = 18.dp, vertical = 20.dp),
        horizontalAlignment = Alignment.CenterHorizontally,
        verticalArrangement = Arrangement.spacedBy(6.dp),
    ) {
        ToolTile(tool, tile = 132.dp, art = 92.dp, radius = 22.dp)
        Text(
            stringResource(tool.name), color = c.text, style = MaterialTheme.typography.headlineLarge,
            textAlign = TextAlign.Center, modifier = Modifier.padding(top = 8.dp),
        )
        Text(stringResource(tool.category.label), color = c.accentText, style = MaterialTheme.typography.titleSmall)
        Text(
            toolStatus(tool, ui, error), color = c.sub, style = MaterialTheme.typography.bodySmall,
            textAlign = TextAlign.Center, modifier = Modifier.heightIn(min = 18.dp),
        )
        Box(Modifier.padding(top = 6.dp)) {
            if (tool.available) {
                PrimaryButton(stringResource(ui.buttonText), onClick = onPrimary)
            } else {
                OutlinedPill(stringResource(R.string.tool_soon))
            }
        }
    }
}
