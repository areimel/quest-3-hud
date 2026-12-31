package com.areimel.quest3hud.phone.ui.status

import android.Manifest
import android.app.Activity
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import android.net.Uri
import android.os.Build
import android.provider.Settings
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.phone.R

private fun Context.holds(permission: String) = checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED

internal fun Context.permissions() = Permissions(
    fineLocation = holds(Manifest.permission.ACCESS_FINE_LOCATION),
    coarseLocation = holds(Manifest.permission.ACCESS_COARSE_LOCATION),
    steps = holds(Manifest.permission.ACTIVITY_RECOGNITION),
    notifications = Build.VERSION.SDK_INT < Build.VERSION_CODES.TIRAMISU ||
        holds(Manifest.permission.POST_NOTIFICATIONS),
)

/** What to ask for, and the sentence that says why. Null for a group that needs no permission. */
internal fun request(group: SensorGroup): Pair<Array<String>, Int>? = when (group) {
    SensorGroup.LOCATION -> arrayOf(
        Manifest.permission.ACCESS_FINE_LOCATION,
        Manifest.permission.ACCESS_COARSE_LOCATION,
    ) to R.string.status_why_location
    SensorGroup.STEPS -> arrayOf(Manifest.permission.ACTIVITY_RECOGNITION) to R.string.status_why_steps
    SensorGroup.HEADING, SensorGroup.BATTERY, SensorGroup.SIGNAL -> null
}

internal fun Activity?.canAskAgain(permissions: Array<String>): Boolean =
    this == null || permissions.any { shouldShowRequestPermissionRationale(it) }

internal fun Context.openAppSettings() {
    startActivity(
        Intent(Settings.ACTION_APPLICATION_DETAILS_SETTINGS, Uri.fromParts("package", packageName, null)),
    )
}

/** One sentence before the system's own question. */
@Composable
internal fun WhyDialog(sentence: Int, onContinue: () -> Unit, onNotNow: () -> Unit) {
    AlertDialog(
        onDismissRequest = onNotNow,
        text = { Text(stringResource(sentence)) },
        confirmButton = { TextButton(onClick = onContinue) { Text(stringResource(R.string.status_continue)) } },
        dismissButton = { TextButton(onClick = onNotNow) { Text(stringResource(R.string.status_not_now)) } },
    )
}

private const val PREFS = "ui_permissions"
private const val ASKED_NOTIFICATIONS = "asked_notifications"

/**
 * Returns "share, then do this": the first time, it says why and asks for notifications before running the
 * action. The action runs whatever the answer.
 */
@Composable
fun rememberShareGate(onAnswered: () -> Unit): (action: () -> Unit) -> Unit {
    val context = LocalContext.current
    var pending by rememberSaveable { mutableStateOf(false) }
    var waiting by remember { mutableStateOf<(() -> Unit)?>(null) }
    fun finish() {
        pending = false
        waiting?.invoke()
        waiting = null
    }
    val launcher = rememberLauncherForActivityResult(ActivityResultContracts.RequestPermission()) {
        finish()
        onAnswered()
    }
    if (pending) {
        WhyDialog(
            R.string.status_why_notifications,
            onContinue = {
                pending = false
                // Only the version that has the permission gets this far.
                if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.TIRAMISU) {
                    launcher.launch(Manifest.permission.POST_NOTIFICATIONS)
                }
            },
            onNotNow = ::finish,
        )
    }
    return { action ->
        val prefs = context.getSharedPreferences(PREFS, Context.MODE_PRIVATE)
        if (context.permissions().notifications || prefs.getBoolean(ASKED_NOTIFICATIONS, false)) {
            action()
        } else {
            prefs.edit().putBoolean(ASKED_NOTIFICATIONS, true).apply()
            waiting = action
            pending = true
        }
    }
}
