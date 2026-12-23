package com.phonebridge.presentation.screens

import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import com.phonebridge.R
import com.phonebridge.presentation.ConnectError
import com.phonebridge.presentation.SpeakerUi
import com.phonebridge.presentation.components.SectionTitle
import com.phonebridge.presentation.shell.ToolCatalog
import com.phonebridge.presentation.shell.ToolCategory
import com.phonebridge.presentation.shell.ToolEntry
import com.phonebridge.presentation.theme.Pb

/** Todas las herramientas, agrupadas por categoría. */
@Composable
fun ToolsScreen(ui: SpeakerUi, error: ConnectError?, onOpenTool: (ToolEntry) -> Unit, modifier: Modifier = Modifier) {
    val c = Pb.colors
    Column(modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = 18.dp, vertical = 16.dp)) {
        SectionTitle(stringResource(R.string.nav_tools), Modifier.semantics { heading() })
        ToolCategory.entries.forEach { category ->
            Text(
                stringResource(category.label), color = c.accentText, style = MaterialTheme.typography.titleSmall,
                modifier = Modifier.padding(top = 18.dp, bottom = 2.dp).semantics { heading() },
            )
            ToolCatalog.filtered(category).forEach { tool ->
                ToolRow(tool, toolStatus(tool, ui, error), onOpen = { onOpenTool(tool) })
            }
        }
    }
}
