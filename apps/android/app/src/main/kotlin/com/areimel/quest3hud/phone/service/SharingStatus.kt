// What the service tells Android and the owner it is doing. Pure functions only.
package com.areimel.quest3hud.phone.service

import android.content.pm.ServiceInfo
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.phone.SensorController

/** `location` may only be claimed while the switch is on and Android has granted it. */
fun serviceTypes(locationOn: Boolean, locationGranted: Boolean): Int =
    if (locationOn && locationGranted) {
        ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE or ServiceInfo.FOREGROUND_SERVICE_TYPE_LOCATION
    } else {
        ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE
    }

/** The groups that leave the phone now. */
fun sharedGroups(
    connected: Boolean,
    wanted: Set<SensorGroup>,
    enabled: Set<SensorGroup>,
    permitted: (SensorGroup) -> Boolean,
): List<SensorGroup> =
    if (!connected) emptyList() else SensorGroup.entries.filter { it in wanted && it in enabled && permitted(it) }

/** Names what is shared; never a place or a reading. */
fun notificationText(
    shared: List<SensorGroup>,
    name: (SensorGroup) -> String,
    ready: String,
    sharing: (String) -> String,
): String = if (shared.isEmpty()) ready else sharing(shared.joinToString(", ", transform = name))

/** Android does not say which permission changed, so all that depends on one looks again. */
fun lookAgain(sensors: SensorController, refreshNetwork: () -> Unit, showForeground: () -> Unit) {
    sensors.permissionsChanged()
    refreshNetwork()
    showForeground()
}
