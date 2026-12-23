package com.phonebridge.presentation.screens

import androidx.compose.foundation.border
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import com.phonebridge.R
import com.phonebridge.presentation.ConnectError
import com.phonebridge.presentation.SpeakerUi
import com.phonebridge.presentation.components.IconPaths
import com.phonebridge.presentation.components.PathIcon
import com.phonebridge.presentation.components.SectionTitle
import com.phonebridge.presentation.theme.Pb

/** El PC al que se conecta la bocina: su IP y puerto, y cómo conseguirlos (Wi-Fi o USB). */
@Composable
fun DevicesScreen(
    ui: SpeakerUi,
    error: ConnectError?,
    host: String,
    port: String,
    onHost: (String) -> Unit,
    onPort: (String) -> Unit,
    onPrimary: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val c = Pb.colors
    Column(
        modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(horizontal = 18.dp, vertical = 16.dp),
        verticalArrangement = Arrangement.spacedBy(14.dp),
    ) {
        SectionTitle(stringResource(R.string.devices_title), Modifier.semantics { heading() })

        Column(
            Modifier.fillMaxWidth().border(1.dp, c.border, RoundedCornerShape(20.dp)).padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(12.dp),
        ) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                PathIcon(IconPaths.PC, c.text, size = 26.dp, strokeWidth = 1.8f)
                Text(stringResource(R.string.my_pc), color = c.text, style = MaterialTheme.typography.titleMedium)
            }
            OutlinedTextField(
                value = host, onValueChange = onHost, singleLine = true, enabled = !ui.active,
                label = { Text(stringResource(R.string.host_label)) },
                isError = error != null,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Uri),
                modifier = Modifier.fillMaxWidth(),
            )
            OutlinedTextField(
                value = port, onValueChange = onPort, singleLine = true, enabled = !ui.active,
                label = { Text(stringResource(R.string.port_label)) },
                isError = error != null,
                keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Number),
                modifier = Modifier.fillMaxWidth(),
            )
            Text(stringResource(R.string.devices_hint_wifi), color = c.sub, style = MaterialTheme.typography.bodyMedium)
            if (error != null) {
                Text(stringResource(R.string.error_invalid_address), color = c.errorText, style = MaterialTheme.typography.bodyMedium)
            }
            PrimaryButton(stringResource(ui.buttonText), onClick = onPrimary, modifier = Modifier.fillMaxWidth())
        }

        Column(
            Modifier.fillMaxWidth().border(1.dp, c.border, RoundedCornerShape(20.dp)).padding(16.dp),
            verticalArrangement = Arrangement.spacedBy(10.dp),
        ) {
            Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(12.dp)) {
                PathIcon(IconPaths.USB, c.text, size = 26.dp, strokeWidth = 1.8f)
                Text(stringResource(R.string.usb_connect), color = c.text, style = MaterialTheme.typography.titleMedium)
            }
            Text(stringResource(R.string.devices_hint_usb), color = c.sub, style = MaterialTheme.typography.bodyMedium)
        }
    }
}
