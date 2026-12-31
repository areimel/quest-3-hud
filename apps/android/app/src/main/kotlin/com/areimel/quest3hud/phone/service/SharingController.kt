package com.areimel.quest3hud.phone.service

import android.Manifest
import android.content.Context
import android.content.Intent
import android.content.pm.PackageManager
import com.areimel.quest3hud.link.server.LinkServer
import com.areimel.quest3hud.link.server.LinkStatus
import com.areimel.quest3hud.link.server.PairingOffer
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.phone.NetworkState
import com.areimel.quest3hud.phone.SensorController
import com.areimel.quest3hud.phone.Sharing
import com.areimel.quest3hud.phone.net.NetworkWatcher
import com.areimel.quest3hud.phone.sensors.LocationSharing
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.CoroutineStart
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.launch
import kotlinx.coroutines.sync.Mutex
import kotlinx.coroutines.sync.withLock
import kotlinx.coroutines.withContext

/**
 * The sharing switch. State is confined to `scope`, which runs on the main thread.
 *
 * @param wantsSharing whether the switch was left on
 * @param saveWantsSharing stores the switch without blocking
 */
class SharingController(
    private val context: Context,
    private val scope: CoroutineScope,
    private val server: LinkServer,
    private val sensors: SensorController,
    private val watcher: NetworkWatcher,
    private var wantsSharing: Boolean,
    private val saveWantsSharing: (Boolean) -> Unit,
) : Sharing {
    private val switchedOn = MutableStateFlow(false)
    private val openOffer = MutableStateFlow<PairingOffer?>(null)

    override val on: StateFlow<Boolean> = switchedOn.asStateFlow()
    override val link: StateFlow<LinkStatus> = server.status
    override val offer: StateFlow<PairingOffer?> = openOffer.asStateFlow()
    override val network: StateFlow<NetworkState> = watcher.state

    val notification = SharingNotification(context)

    /** The sensor controller's other face: it says when the location is kept back. */
    private val location = sensors as LocationSharing

    private var service: SharingService? = null
    private var watching: Job? = null

    /** Keeps the server's starts and stops, and new offers, in the order they were asked for. */
    private val lifecycle = Mutex()

    init {
        scope.launch { server.status.collect { dropEndedOffer() } }
    }

    /** Used, expired or cancelled. The current value is read, so that an old report cannot hide a new offer. */
    private fun dropEndedOffer() {
        if (!server.status.value.offerOpen) openOffer.value = null
    }

    override fun start() {
        scope.launch {
            remember(true)
            launchService()
        }
    }

    override fun stop() {
        scope.launch {
            remember(false)
            shutDown()
        }
    }

    /** The app came to the front: start again what was left on, and look at permissions and addresses. */
    fun resume() {
        scope.launch {
            if (wantsSharing) launchService()
            permissionsChanged()
        }
    }

    override fun permissionsChanged() {
        scope.launch {
            watcher.refreshSoon()
            service?.goForeground(this@SharingController)
        }
    }

    /** May follow `start` at once: the offer needs no listening server, only no stop still on its way. */
    override suspend fun startPairing(): Unit = withContext(scope.coroutineContext.minusKey(Job)) {
        start()
        // A stop that is still running would cancel the new offer.
        lifecycle.withLock {
            if (switchedOn.value) {
                val made = server.startPairing()
                if (switchedOn.value) {
                    openOffer.value = made
                    dropEndedOffer()
                } else {
                    server.cancelPairing()
                }
            }
        }
    }

    override fun cancelPairing() {
        server.cancelPairing()
        openOffer.value = null
    }

    override suspend fun forget() = server.forget()

    override suspend fun align(): Boolean = server.align()

    private fun remember(wanted: Boolean) {
        wantsSharing = wanted
        saveWantsSharing(wanted)
    }

    private fun launchService() {
        if (switchedOn.value) return
        switchedOn.value = true
        try {
            context.startForegroundService(Intent(context, SharingService::class.java))
        } catch (e: IllegalStateException) {
            startRefused()
        } catch (e: SecurityException) {
            startRefused()
        }
    }

    /** The switch stays saved, so that the next time the app is in front it tries again. */
    fun startRefused() {
        shutDown()
    }

    /** `running` is in the foreground. */
    fun serviceStarted(running: SharingService) {
        if (!switchedOn.value) {
            running.finish() // switched off before it got here
            return
        }
        if (service === running) return
        val first = service == null
        service = running
        if (!first) return
        sensors.sharingStarted()
        watcher.setPolling(true)
        serialised { server.start() }
        watching = scope.launch {
            launch {
                sensors.enabled.collect { service?.goForeground(this@SharingController) }
            }
            combine(sensors.wanted, sensors.enabled, server.status, location.withheld) { _, _, status, _ -> status }
                .collect { status ->
                    service?.holdAwake(status.connected)
                    notification.update(sharedNow())
                }
        }
    }

    fun serviceDestroyed(gone: SharingService) {
        if (service === gone) shutDown()
    }

    private fun shutDown() {
        switchedOn.value = false
        cancelPairing()
        val running = service ?: return
        service = null
        watching?.cancel()
        watching = null
        watcher.setPolling(false)
        sensors.sharingStopped()
        serialised { server.stop() }
        running.finish()
    }

    private fun serialised(block: suspend () -> Unit) {
        scope.launch(start = CoroutineStart.UNDISPATCHED) { lifecycle.withLock { block() } }
    }

    fun serviceTypesNow(): Int =
        serviceTypes(SensorGroup.LOCATION in sensors.enabled.value, permitted(SensorGroup.LOCATION))

    fun sharedNow(): List<SensorGroup> =
        sharedGroups(server.status.value.connected, sensors.wanted.value, sensors.enabled.value) {
            permitted(it) && (it != SensorGroup.LOCATION || !location.withheld.value)
        }

    private fun permitted(group: SensorGroup): Boolean = when (group) {
        SensorGroup.LOCATION -> granted(Manifest.permission.ACCESS_FINE_LOCATION) ||
            granted(Manifest.permission.ACCESS_COARSE_LOCATION)
        SensorGroup.STEPS -> granted(Manifest.permission.ACTIVITY_RECOGNITION)
        else -> true
    }

    private fun granted(permission: String): Boolean =
        context.checkSelfPermission(permission) == PackageManager.PERMISSION_GRANTED
}
