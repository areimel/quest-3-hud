package com.areimel.quest3hud.phone.ui.status

import androidx.activity.compose.LocalActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.lifecycle.Lifecycle
import androidx.lifecycle.compose.LifecycleEventEffect
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.phone.AppGraph
import com.areimel.quest3hud.phone.R
import com.areimel.quest3hud.phone.sensors.LocationSharing

/** One block a sensor group, with the permission questions its switch leads to. */
@Composable
internal fun SensorSection(graph: AppGraph, model: StatusViewModel) {
    val context = LocalContext.current
    val activity = LocalActivity.current
    val sharing = graph.sensors as LocationSharing
    val enabled by graph.sensors.enabled.collectAsStateWithLifecycle()
    val wanted by graph.sensors.wanted.collectAsStateWithLifecycle()
    val readings by graph.sensors.readings.collectAsStateWithLifecycle()
    val blocked by model.blocked.collectAsStateWithLifecycle()
    val shareOnWifi by sharing.shareOnWifi.collectAsStateWithLifecycle()
    val withheld by sharing.withheld.collectAsStateWithLifecycle()

    var held by remember { mutableStateOf(context.permissions()) }
    /** The group whose sentence is showing, then the one the system is asking about. */
    var explaining by rememberSaveable { mutableStateOf<SensorGroup?>(null) }
    var asking by rememberSaveable { mutableStateOf<SensorGroup?>(null) }

    LifecycleEventEffect(Lifecycle.Event.ON_RESUME) {
        held = context.permissions()
        model.resumed(held)
    }
    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.RequestMultiplePermissions()) {
        held = context.permissions()
        val group = asking ?: return@rememberLauncherForActivityResult
        asking = null
        model.answered(group, held, activity.canAskAgain(request(group)?.first ?: emptyArray()))
    }

    explaining?.let { group ->
        val (permissions, sentence) = request(group) ?: return@let
        WhyDialog(
            sentence,
            onContinue = {
                explaining = null
                asking = group
                launcher.launch(permissions)
            },
            onNotNow = { explaining = null },
        )
    }

    Text(stringResource(R.string.status_sensors_title), style = MaterialTheme.typography.titleMedium)
    sensorRows(enabled, wanted, readings, held, blocked, timeFormatter()).forEach { row ->
        SwitchRow(row.title.text(), row.checked) { on ->
            if (model.toggle(row.group, on, held)) explaining = row.group
        }
        row.reading.forEach { Text(it.text()) }
        Text(row.usage.text(), style = MaterialTheme.typography.bodySmall)
        when (row.permission) {
            PermissionState.OK -> Unit
            PermissionState.APPROXIMATE -> Text(stringResource(R.string.status_location_approximate))
            PermissionState.MISSING -> {
                Text(stringResource(R.string.status_permission_missing), color = MaterialTheme.colorScheme.error)
            }
            PermissionState.BLOCKED -> {
                Text(stringResource(R.string.status_permission_blocked), color = MaterialTheme.colorScheme.error)
            }
        }
        permissionButtons(row.permission).forEach { button ->
            when (button) {
                PermissionButton.ALLOW -> OutlinedButton(onClick = { explaining = row.group }) {
                    Text(stringResource(R.string.status_allow))
                }
                PermissionButton.SETTINGS -> OutlinedButton(onClick = context::openAppSettings) {
                    Text(stringResource(R.string.status_open_settings))
                }
            }
        }
        if (row.group == SensorGroup.LOCATION) {
            SwitchRow(stringResource(R.string.status_wifi_location_title), shareOnWifi, sharing::setShareOnWifi)
            Text(stringResource(R.string.status_wifi_location_sentence), style = MaterialTheme.typography.bodySmall)
            if (withheld) {
                Text(stringResource(R.string.status_location_withheld), color = MaterialTheme.colorScheme.error)
            }
        }
    }
}
