package com.areimel.quest3hud.phone.sensors

import android.Manifest
import android.content.Context
import android.content.SharedPreferences
import android.content.pm.PackageManager
import android.os.Handler
import android.os.HandlerThread
import com.areimel.quest3hud.link.wire.BatteryReading
import com.areimel.quest3hud.link.wire.HeadingReading
import com.areimel.quest3hud.link.wire.LocationReading
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.link.wire.SensorSnapshot
import com.areimel.quest3hud.link.wire.SignalReading
import com.areimel.quest3hud.phone.NetworkKind
import com.areimel.quest3hud.phone.SensorController
import java.time.ZoneId
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow

private const val KEY_ENABLED = "enabled"
private const val KEY_SHARE_ON_WIFI = "shareLocationOnWifi"

/** All state is guarded by `lock`; platform listeners report on one `HandlerThread`. */
internal class AndroidSensorController(private val context: Context) : SensorController, LocationSharing {
    private class Running(val mode: LocationMode?) { var source: SensorSource? = null }

    private val lock = Any()
    private val prefs: SharedPreferences = context.getSharedPreferences("sensors", Context.MODE_PRIVATE)
    private val handler by lazy { Handler(HandlerThread("sensors").apply { start() }.looper) }
    private val stepDay = StepDay(PrefsStepStore(prefs), System::currentTimeMillis, ZoneId::systemDefault)

    private val running = mutableMapOf<SensorGroup, Running>()
    private var live = false
    private var sharing = false
    private var network = NetworkKind.NONE
    private var location: LocationReading? = null
    private var heading: HeadingReading? = null
    private var battery: BatteryReading? = null
    private var signal: SignalReading? = null
    /** Degrees, from the last fix of this session; the place itself is not kept for it. */
    private var declination: Double? = null

    private val enabledState = MutableStateFlow(loadEnabled())
    private val wantedState = MutableStateFlow(emptySet<SensorGroup>())
    private val readingsState = MutableStateFlow(SensorSnapshot())
    private val shareOnWifiState = MutableStateFlow(prefs.getBoolean(KEY_SHARE_ON_WIFI, false))
    private val withheldState = MutableStateFlow(false)

    override val enabled: StateFlow<Set<SensorGroup>> = enabledState
    override val wanted: StateFlow<Set<SensorGroup>> = wantedState
    override val readings: StateFlow<SensorSnapshot> = readingsState
    override val shareOnWifi: StateFlow<Boolean> = shareOnWifiState
    override val withheld: StateFlow<Boolean> = withheldState

    override fun want(groups: Set<SensorGroup>, live: Boolean) = synchronized(lock) {
        wantedState.value = groups.toSet()
        this.live = live
        reconcile()
    }

    override fun snapshot(): SensorSnapshot = synchronized(lock) { current() }

    override fun setEnabled(group: SensorGroup, on: Boolean) = synchronized(lock) {
        val next = if (on) enabledState.value + group else enabledState.value - group
        enabledState.value = next
        prefs.edit().putStringSet(KEY_ENABLED, next.mapTo(mutableSetOf()) { it.wire }).apply()
        reconcile()
    }

    override fun setShareOnWifi(on: Boolean) = synchronized(lock) {
        shareOnWifiState.value = on
        prefs.edit().putBoolean(KEY_SHARE_ON_WIFI, on).apply()
        reconcile()
    }

    override fun setNetwork(kind: NetworkKind) = synchronized(lock) {
        network = kind
        reconcile()
    }

    override fun sharingStarted() = synchronized(lock) {
        sharing = true
        reconcile()
    }

    override fun sharingStopped() = synchronized(lock) {
        sharing = false
        wantedState.value = emptySet()
        reconcile()
    }

    override fun permissionsChanged() = synchronized(lock) { reconcile() }

    /** Starts and stops sources to match the plan, then publishes. Only called with `lock` held. */
    private fun reconcile() {
        val allowed = locationSharingAllowed(network, shareOnWifiState.value)
        withheldState.value =
            !allowed && network == NetworkKind.WIFI && SensorGroup.LOCATION in enabledState.value
        val permitted = permitted()
        declination = keptDeclination(
            declination, allowed, SensorGroup.LOCATION in enabledState.value, SensorGroup.LOCATION in permitted, sharing,
        )
        // The last heading too, so that none with true north is left to be read.
        heading = heading?.let { headingReading(it.magneticDeg, declination, it.accuracy) }
        val plan = planSensors(wantedState.value, live, enabledState.value, permitted, sharing, allowed)
        for (group in SensorGroup.entries) {
            val held = running[group]
            val mode = plan.location.takeIf { group == SensorGroup.LOCATION }
            if (group !in plan.groups) {
                if (held != null) stop(group, held)
            } else if (held == null) {
                start(group, mode)
            } else if (held.mode != mode) {
                // A change of rate keeps the last fix.
                held.source?.stop()
                start(group, mode)
            }
        }
        publish()
    }

    private fun start(group: SensorGroup, mode: LocationMode?) {
        val entry = Running(mode)
        running[group] = entry
        // A report that was already queued when the source stopped is dropped.
        fun report(update: () -> Unit) = synchronized(lock) {
            if (running[group] === entry) {
                update()
                publish()
            }
        }
        val source = when (group) {
            SensorGroup.LOCATION -> LocationSource(context, handler, checkNotNull(mode)) { fix, degrees ->
                report {
                    location = fix
                    declination = degrees
                }
            }
            SensorGroup.HEADING -> headingSource(context, handler) { magnetic, accuracy ->
                report { heading = headingReading(magnetic, declination, accuracy) }
            }
            SensorGroup.STEPS -> stepSource(context, handler) { total -> report { stepDay.add(total) } }
            SensorGroup.BATTERY -> BatterySource(context, handler) { report { battery = it } }
            SensorGroup.SIGNAL -> SignalSource(context, handler) { report { signal = it } }
        }
        entry.source = source
        val registered = source.start()
        // Reports wait for `lock`, so none arrives before this.
        if (group == SensorGroup.STEPS) stepDay.start(registered)
    }

    private fun stop(group: SensorGroup, entry: Running) {
        running.remove(group)
        entry.source?.stop()
        when (group) {
            SensorGroup.LOCATION -> location = null
            SensorGroup.HEADING -> heading = null
            SensorGroup.STEPS -> stepDay.stop()
            SensorGroup.BATTERY -> battery = null
            SensorGroup.SIGNAL -> signal = null
        }
    }

    private fun current() = SensorSnapshot(
        location, heading,
        if (SensorGroup.STEPS in running) stepDay.reading() else null,
        battery, signal,
    )

    private fun publish() {
        readingsState.value = current()
    }

    private fun permitted(): Set<SensorGroup> = SensorGroup.entries.filterTo(mutableSetOf()) {
        when (it) {
            SensorGroup.LOCATION -> granted(Manifest.permission.ACCESS_FINE_LOCATION) ||
                granted(Manifest.permission.ACCESS_COARSE_LOCATION)
            SensorGroup.STEPS -> granted(Manifest.permission.ACTIVITY_RECOGNITION)
            else -> true
        }
    }

    private fun granted(permission: String) =
        context.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED

    private fun loadEnabled(): Set<SensorGroup> {
        val saved = prefs.getStringSet(KEY_ENABLED, null) ?: return DEFAULT_SENSORS
        return SensorGroup.entries.filterTo(mutableSetOf()) { it.wire in saved }
    }
}
