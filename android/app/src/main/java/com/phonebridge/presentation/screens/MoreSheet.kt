package com.phonebridge.presentation.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.ExperimentalMaterial3Api
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.ModalBottomSheet
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.rememberModalBottomSheetState
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalConfiguration
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.unit.dp
import com.phonebridge.R
import com.phonebridge.domain.ThemeMode
import com.phonebridge.presentation.AppLanguage
import com.phonebridge.presentation.components.IconPaths
import com.phonebridge.presentation.components.PathIcon
import com.phonebridge.presentation.components.SegmentOption
import com.phonebridge.presentation.components.SegmentedControl
import com.phonebridge.presentation.theme.Pb

@OptIn(ExperimentalMaterial3Api::class)
@Composable
fun MoreSheet(
    host: String,
    themeMode: ThemeMode,
    language: AppLanguage,
    onTheme: (ThemeMode) -> Unit,
    onLanguage: (AppLanguage) -> Unit,
    onOpenDevices: () -> Unit,
    onOpenTools: () -> Unit,
    onDismiss: () -> Unit,
) {
    val c = Pb.colors
    var helpOpen by remember { mutableStateOf(false) }
    // La hoja no llega hasta la barra de estado: deja ver la pantalla de debajo, como en el diseño.
    val maxHeight = (LocalConfiguration.current.screenHeightDp * 0.82f).dp
    val viaUsb = host.trim().let { it == "127.0.0.1" || it == "localhost" }

    ModalBottomSheet(
        onDismissRequest = onDismiss,
        sheetState = rememberModalBottomSheetState(skipPartiallyExpanded = true),
        containerColor = c.sheet,
        contentColor = c.text,
        scrimColor = c.dim,
        shape = RoundedCornerShape(topStart = 26.dp, topEnd = 26.dp),
    ) {
        Column(
            Modifier.fillMaxWidth().heightIn(max = maxHeight).verticalScroll(rememberScrollState()).padding(horizontal = 18.dp),
            verticalArrangement = Arrangement.spacedBy(16.dp),
        ) {
            Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                InfoCard(stringResource(R.string.sheet_device), stringResource(R.string.my_pc), Modifier.weight(1f))
                InfoCard(
                    stringResource(R.string.sheet_connection),
                    stringResource(if (viaUsb) R.string.over_usb else R.string.over_wifi), Modifier.weight(1f),
                )
            }

            Section(stringResource(R.string.devices_title)) {
                SheetRow(IconPaths.PC, stringResource(R.string.my_pc) + (host.trim().takeIf { it.isNotEmpty() }?.let { " · $it" } ?: ""), onOpenDevices)
                Divider()
                SheetRow(IconPaths.USB, stringResource(R.string.usb_connect), onOpenDevices)
            }

            Section(stringResource(R.string.prefs)) {
                SheetLabel(IconPaths.SUN, stringResource(R.string.appearance))
                val themes = listOf(
                    ThemeMode.SYSTEM to R.string.theme_system, ThemeMode.LIGHT to R.string.theme_light, ThemeMode.DARK to R.string.theme_dark,
                )
                SegmentedControl(
                    options = themes.map { SegmentOption(stringResource(it.second)) },
                    selectedIndex = themes.indexOfFirst { it.first == themeMode },
                    onSelect = { onTheme(themes[it].first) },
                    modifier = Modifier.padding(horizontal = 10.dp, vertical = 4.dp),
                )
                Divider()
                SheetLabel(IconPaths.GLOBE, stringResource(R.string.language))
                SegmentedControl(
                    options = AppLanguage.entries.map { SegmentOption(it.short, it.nativeName) },
                    selectedIndex = AppLanguage.entries.indexOf(language),
                    onSelect = { onLanguage(AppLanguage.entries[it]) },
                    modifier = Modifier.padding(horizontal = 10.dp, vertical = 4.dp),
                )
            }

            Section(stringResource(R.string.help)) {
                SheetRow(IconPaths.HELP, stringResource(R.string.how_to)) { helpOpen = true }
            }

            Box(
                Modifier.fillMaxWidth().heightIn(min = 56.dp).clip(RoundedCornerShape(20.dp)).background(c.strongButton)
                    .clickable(role = Role.Button, onClick = onOpenTools),
                contentAlignment = Alignment.Center,
            ) { Text(stringResource(R.string.see_all_tools), color = c.onStrongButton, style = MaterialTheme.typography.titleMedium) }
            Box(Modifier.height(8.dp))
        }
    }

    if (helpOpen) {
        AlertDialog(
            onDismissRequest = { helpOpen = false },
            confirmButton = { TextButton(onClick = { helpOpen = false }) { Text(stringResource(R.string.action_close), color = c.accentText) } },
            title = { Text(stringResource(R.string.how_to)) },
            text = { Text(stringResource(R.string.how_to_body)) },
            containerColor = c.sheet, titleContentColor = c.text, textContentColor = c.text,
        )
    }
}

@Composable
private fun InfoCard(label: String, value: String, modifier: Modifier = Modifier) {
    val c = Pb.colors
    Column(modifier.border(1.dp, c.border, RoundedCornerShape(20.dp)).padding(horizontal = 16.dp, vertical = 14.dp)) {
        Text(label, color = c.sub, style = MaterialTheme.typography.bodySmall)
        Text(value, color = c.text, style = MaterialTheme.typography.titleMedium)
    }
}

@Composable
private fun Section(title: String, content: @Composable () -> Unit) {
    val c = Pb.colors
    Column {
        Text(
            title, color = c.text, style = MaterialTheme.typography.titleLarge,
            modifier = Modifier.padding(start = 2.dp, bottom = 10.dp).semantics { heading() },
        )
        Column(Modifier.fillMaxWidth().border(1.dp, c.border, RoundedCornerShape(20.dp)).padding(vertical = 4.dp)) { content() }
    }
}

@Composable
private fun SheetRow(icon: String, text: String, onClick: () -> Unit) {
    val c = Pb.colors
    Row(
        Modifier.fillMaxWidth().heightIn(min = 60.dp).clickable(role = Role.Button, onClick = onClick).padding(horizontal = 18.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        PathIcon(icon, c.text, size = 26.dp, strokeWidth = 1.8f)
        Text(text, color = c.text, style = MaterialTheme.typography.titleMedium, modifier = Modifier.weight(1f))
        PathIcon(IconPaths.CHEVRON, c.sub, size = 20.dp, strokeWidth = 2f)
    }
}

@Composable
private fun SheetLabel(icon: String, text: String) {
    val c = Pb.colors
    Row(
        Modifier.fillMaxWidth().heightIn(min = 56.dp).padding(horizontal = 18.dp),
        verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(16.dp),
    ) {
        PathIcon(icon, c.text, size = 26.dp, strokeWidth = 1.8f)
        Text(text, color = c.text, style = MaterialTheme.typography.titleMedium)
    }
}

@Composable
private fun Divider() {
    Box(Modifier.fillMaxWidth().padding(horizontal = 10.dp).height(1.dp).background(Pb.colors.border))
}
