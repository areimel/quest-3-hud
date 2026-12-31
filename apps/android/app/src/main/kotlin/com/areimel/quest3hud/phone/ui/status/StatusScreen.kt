package com.areimel.quest3hud.phone.ui.status

import android.text.format.DateFormat
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.selection.toggleable
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.Button
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.Switch
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import androidx.lifecycle.viewmodel.compose.viewModel
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.phone.AppGraph
import com.areimel.quest3hud.phone.R
import java.util.Date

@Composable
fun StatusScreen(graph: AppGraph) {
    val model = viewModel { StatusViewModel(graph.sharing, graph.sensors) }
    val on by graph.sharing.on.collectAsStateWithLifecycle()
    val link by graph.sharing.link.collectAsStateWithLifecycle()
    val network by graph.sharing.network.collectAsStateWithLifecycle()
    val align by model.align.collectAsStateWithLifecycle()
    val now = everySecond(graph.clock) { it.now() } // `lastSyncMs` is link time
    val ui = linkUi(on, link, network.onWifi, now)
    val gate = rememberShareGate(onAnswered = model::permissionsChanged)

    Column(
        Modifier.fillMaxWidth().verticalScroll(rememberScrollState()).padding(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp),
    ) {
        SwitchRow(stringResource(R.string.status_share_title), on) { wanted ->
            if (wanted) gate { model.setSharing(true) } else model.setSharing(false)
        }
        Text(ui.state.text())
        ui.lastSync?.let { Text(it.text()) }
        ui.problem?.let { Text(it, color = MaterialTheme.colorScheme.error) }
        if (ui.wifiWarning) {
            Text(stringResource(R.string.status_wifi_warning), color = MaterialTheme.colorScheme.error)
        }
        if (ui.refused.isNotEmpty()) {
            Text(stringResource(R.string.status_rejected_title), style = MaterialTheme.typography.titleSmall)
            ui.refused.forEach { Text(it.text()) }
        }
        HorizontalDivider()
        SensorSection(graph, model)
        HorizontalDivider()
        val enabled by graph.sensors.enabled.collectAsStateWithLifecycle()
        AlignSection(ui.alignEnabled, SensorGroup.HEADING in enabled, align, model::align)
    }
}

@Composable
private fun AlignSection(enabled: Boolean, headingOn: Boolean, state: AlignState, onAlign: () -> Unit) {
    Text(stringResource(R.string.status_align_title), style = MaterialTheme.typography.titleMedium)
    Text(stringResource(R.string.status_align_hint))
    if (!headingOn) Text(stringResource(R.string.status_align_needs_heading))
    Button(onClick = onAlign, enabled = enabled && state != AlignState.BUSY) {
        Text(stringResource(if (state == AlignState.BUSY) R.string.status_align_busy else R.string.status_align_button))
    }
    when (state) {
        AlignState.SENT -> Text(stringResource(R.string.status_align_sent))
        AlignState.NOT_SENT -> Text(stringResource(R.string.status_align_not_sent))
        AlignState.IDLE, AlignState.BUSY -> Unit
    }
}

/** The whole row is the switch, so the label is what a screen reader names. */
@Composable
internal fun SwitchRow(label: String, checked: Boolean, onChange: (Boolean) -> Unit) {
    Row(
        Modifier.fillMaxWidth().heightIn(min = 48.dp).toggleable(checked, role = Role.Switch, onValueChange = onChange),
        horizontalArrangement = Arrangement.spacedBy(12.dp),
        verticalAlignment = Alignment.CenterVertically,
    ) {
        Text(label, Modifier.weight(1f), style = MaterialTheme.typography.titleMedium)
        Switch(checked = checked, onCheckedChange = null)
    }
}

@Composable
internal fun timeFormatter(): (Long) -> String {
    val format = DateFormat.getTimeFormat(LocalContext.current)
    return { format.format(Date(it)) }
}
