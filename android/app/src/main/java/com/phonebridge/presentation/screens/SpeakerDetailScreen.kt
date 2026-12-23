package com.phonebridge.presentation.screens

import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.draw.rotate
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.heading
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.semantics.stateDescription
import androidx.compose.ui.text.style.TextAlign
import androidx.compose.ui.unit.dp
import com.phonebridge.R
import com.phonebridge.domain.ConnectionState
import com.phonebridge.domain.ReceiverStats
import com.phonebridge.presentation.ConnectError
import com.phonebridge.presentation.SpeakerUi
import com.phonebridge.presentation.components.EqBars
import com.phonebridge.presentation.components.IconPaths
import com.phonebridge.presentation.components.PathIcon
import com.phonebridge.presentation.components.StatusPill
import com.phonebridge.presentation.components.ToolTile
import com.phonebridge.presentation.shell.ToolCatalog
import com.phonebridge.presentation.theme.Accent
import com.phonebridge.presentation.theme.Pb

@Composable
fun SpeakerDetailScreen(
    ui: SpeakerUi,
    stats: ReceiverStats,
    error: ConnectError?,
    volume: Float,
    onVolume: (Float) -> Unit,
    onPrimary: () -> Unit,
    onBack: () -> Unit,
    modifier: Modifier = Modifier,
) {
    val c = Pb.colors
    val tool = ToolCatalog.all.first { it.id == ToolCatalog.SPEAKER_ID }
    var techOpen by rememberSaveable { mutableStateOf(false) }
    val playing = stats.state == ConnectionState.PLAYING

    Column(modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(bottom = 20.dp)) {
        Row(
            Modifier.fillMaxWidth().padding(start = 6.dp, end = 18.dp, top = 8.dp),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.SpaceBetween,
        ) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                val back = stringResource(R.string.action_back)
                Box(
                    Modifier.size(48.dp).clip(CircleShape).clickable(role = Role.Button, onClick = onBack)
                        .semantics { contentDescription = back },
                    contentAlignment = Alignment.Center,
                ) { PathIcon(IconPaths.BACK, c.text, size = 26.dp, strokeWidth = 2f) }
                Text(
                    stringResource(tool.name), color = c.text, style = MaterialTheme.typography.headlineMedium,
                    modifier = Modifier.semantics { heading() },
                )
            }
            StatusPill(ui.pill, stringResource(ui.pillText))
        }

        Column(
            Modifier.padding(start = 18.dp, end = 18.dp, top = 14.dp).fillMaxWidth()
                .clip(RoundedCornerShape(26.dp)).background(c.tint(tool.colors)).padding(horizontal = 18.dp, vertical = 20.dp),
            horizontalAlignment = Alignment.CenterHorizontally,
            verticalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            ToolTile(tool, tile = 108.dp, art = 76.dp, radius = 20.dp)
            EqBars(active = playing, color = c.accentText, modifier = Modifier.padding(top = 4.dp))
            Text(
                if (error != null) stringResource(R.string.error_invalid_address)
                else if (playing) stringResource(R.string.speaker_detail_body) else stringResource(ui.statusText),
                color = c.text, style = MaterialTheme.typography.bodyLarge, textAlign = TextAlign.Center,
            )
            val latency = stats.estimatedLatencyMs
            if (playing) {
                Text(
                    if (latency != null) stringResource(R.string.delay_approx, latency) else stringResource(R.string.delay_unknown),
                    color = c.sub, style = MaterialTheme.typography.bodySmall, textAlign = TextAlign.Center,
                )
            }
        }

        Column(
            Modifier.padding(start = 18.dp, end = 18.dp, top = 14.dp).fillMaxWidth()
                .border(1.dp, c.border, RoundedCornerShape(20.dp)).padding(horizontal = 16.dp, vertical = 12.dp),
        ) {
            val percent = (volume * 100).toInt()
            Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceBetween) {
                Text(stringResource(R.string.volume), color = c.text, style = MaterialTheme.typography.titleSmall)
                Text(stringResource(R.string.volume_value, percent), color = c.text, style = MaterialTheme.typography.titleSmall)
            }
            val volumeLabel = stringResource(R.string.volume)
            val valueText = stringResource(R.string.volume_value, percent)
            Slider(
                value = volume, onValueChange = onVolume, valueRange = 0f..1f,
                colors = SliderDefaults.colors(thumbColor = Accent, activeTrackColor = Accent, inactiveTrackColor = c.chipBg),
                modifier = Modifier.heightIn(min = 48.dp).semantics {
                    contentDescription = volumeLabel
                    stateDescription = valueText
                },
            )
            Text(stringResource(R.string.volume_hint), color = c.sub, style = MaterialTheme.typography.bodySmall)
        }

        PrimaryButton(
            stringResource(ui.buttonText), onClick = onPrimary,
            modifier = Modifier.padding(start = 18.dp, end = 18.dp, top = 14.dp).fillMaxWidth(),
        )

        Column(
            Modifier.padding(start = 18.dp, end = 18.dp, top = 14.dp).fillMaxWidth()
                .clip(RoundedCornerShape(20.dp)).border(1.dp, c.border, RoundedCornerShape(20.dp)),
        ) {
            Row(
                Modifier.fillMaxWidth().heightIn(min = 54.dp)
                    .clickable(role = Role.Button) { techOpen = !techOpen }
                    .padding(horizontal = 16.dp),
                verticalAlignment = Alignment.CenterVertically,
                horizontalArrangement = Arrangement.SpaceBetween,
            ) {
                Text(stringResource(R.string.tech_details), color = c.text, style = MaterialTheme.typography.titleMedium)
                PathIcon(IconPaths.DOWN, c.text, modifier = Modifier.rotate(if (techOpen) 180f else 0f), size = 22.dp, strokeWidth = 2f)
            }
            if (techOpen) TechRows(stats, playing)
        }
    }
}

@Composable
private fun TechRows(stats: ReceiverStats, playing: Boolean) {
    val c = Pb.colors
    val none = stringResource(R.string.tech_none)
    val rtt = stats.rttMedianMs
    val rows = listOf(
        R.string.tech_delay to (stats.estimatedLatencyMs?.takeIf { playing }?.let { stringResource(R.string.value_ms, it) } ?: none),
        R.string.tech_rtt to (if (playing && rtt != null) stringResource(R.string.value_rtt, rtt, stats.rttP95Ms ?: rtt) else none),
        R.string.tech_buffer to (if (playing) stringResource(R.string.value_ms, stats.bufferedMs) else none),
        R.string.tech_lost to stats.packetsLost.toString(),
        R.string.tech_skipped to stats.packetsSkipped.toString(),
        R.string.tech_cuts to stats.underruns.toString(),
        R.string.tech_reconnects to stats.reconnects.toString(),
    )
    Column(Modifier.fillMaxWidth().padding(start = 16.dp, end = 16.dp, bottom = 12.dp)) {
        rows.forEach { (label, value) ->
            Row(Modifier.fillMaxWidth().padding(top = 9.dp), horizontalArrangement = Arrangement.SpaceBetween) {
                Text(stringResource(label), color = c.sub, style = MaterialTheme.typography.bodyMedium, modifier = Modifier.weight(1f))
                Text(value, color = c.text, style = MaterialTheme.typography.labelLarge, textAlign = TextAlign.End)
            }
        }
    }
}
