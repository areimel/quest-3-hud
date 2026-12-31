package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.wire.HeadingReading
import com.areimel.quest3hud.link.wire.LinkMessage
import com.areimel.quest3hud.link.wire.PhoneSensors
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.link.wire.SensorSnapshot
import com.areimel.quest3hud.link.wire.SensorsAlign
import com.areimel.quest3hud.link.wire.SensorsData
import com.areimel.quest3hud.link.wire.SensorsSub
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.isActive
import kotlinx.coroutines.launch
import kotlinx.coroutines.withTimeoutOrNull

/** How long Align keeps the compass on, and how long it waits for a reading to go out. */
internal const val ALIGN_WANT_MS = 5000L
internal const val ALIGN_WAIT_MS = 1500L

/** Sends readings while the headset asks for them, for one link. Thread-safe; [stop] is final. */
class SensorFeed(
    private val sensors: PhoneSensors,
    private val clock: LinkClock,
    private val scope: CoroutineScope,
    private val send: (LinkMessage) -> Unit,
) {
    private val lock = Any()
    private var subscribed = emptySet<SensorGroup>()
    private var live = false
    private var ticker: Job? = null
    private var lastSentMs: Long? = null
    /** The groups last sent with a reading, so that a lost one is said once. */
    private var had = emptySet<SensorGroup>()
    private var sentFix = false
    private var lastFixMs: Long? = null
    private var aligning: Job? = null
    private val waiting = mutableListOf<CompletableDeferred<Unit>>()
    private var stops = 0

    private val wanted: Set<SensorGroup>
        get() = if (aligning != null) subscribed + SensorGroup.HEADING else subscribed

    /** Replaces the subscription before it; an empty one stops the feed. */
    fun subscribe(sub: SensorsSub): Unit = synchronized(lock) {
        // A message still being handled when the link ended must not switch sensors back on.
        if (stops > 0) return
        subscribed = sub.groups.toSet()
        live = sub.live
        sentFix = false // a new subscription gets the present fix
        if (subscribed.isEmpty()) halt()
        sensors.want(wanted, live)
        had = had intersect wanted
        if (subscribed.isNotEmpty()) tickWhileSubscribed()
    }

    /** The owner pressed Align. Sends one `sensors.align`, after a heading if one can be had. */
    suspend fun align() {
        val heading = CompletableDeferred<Unit>()
        val press: Int
        synchronized(lock) {
            if (subscribed.isEmpty()) {
                sendAlign()
                return
            }
            press = stops
            waiting.add(heading)
            aligning?.cancel()
            aligning = scope.launch {
                delay(ALIGN_WANT_MS)
                synchronized(lock) {
                    if (!isActive) return@launch
                    aligning = null
                    had = had intersect wanted
                    sensors.want(wanted, live)
                }
            }
            sensors.want(wanted, live)
        }
        withTimeoutOrNull(ALIGN_WAIT_MS) { heading.await() }
        synchronized(lock) {
            waiting.remove(heading)
            if (press == stops) sendAlign() // never on a later link
        }
    }

    fun stop(): Unit = synchronized(lock) {
        stops++
        subscribed = emptySet()
        live = false
        had = emptySet()
        sentFix = false
        halt()
        waiting.forEach { it.complete(Unit) }
        waiting.clear()
        sensors.want(emptySet(), false)
    }

    private fun halt() {
        ticker?.cancel()
        ticker = null
        aligning?.cancel()
        aligning = null
    }

    private fun sendAlign() = send(SensorsAlign(clock.ownNow()))

    private fun tickWhileSubscribed() {
        if (ticker != null) return
        // Data messages are never closer together than the interval, also across a restart.
        val wait = lastSentMs?.let { it + Contract.SENSOR_INTERVAL_MS - clock.ownNow() }
            ?.coerceIn(0, Contract.SENSOR_INTERVAL_MS) ?: 0
        ticker = scope.launch {
            delay(wait)
            while (isActive) {
                synchronized(lock) { if (isActive) tick() }
                delay(Contract.SENSOR_INTERVAL_MS)
            }
        }
    }

    private fun tick() {
        val groups = wanted
        val read = sensors.snapshot().only(groups)
        // A group that was lost is sent once as an empty one; an absent group would change nothing.
        val lost = had - read.present
        val snapshot = read.withUnknown(lost)
        had = read.present
        val heading = snapshot.heading
        if (snapshot.isEmpty) return
        val location = snapshot.location
        if (lost.isEmpty() && !live && groups == setOf(SensorGroup.LOCATION)) {
            if (location == null || (sentFix && location.fixMs == lastFixMs)) return
        }
        if (location != null) {
            sentFix = true
            lastFixMs = location.fixMs
        }
        val now = clock.ownNow()
        lastSentMs = now
        send(SensorsData(now, snapshot))
        if (heading != null && (heading.magneticDeg != null || heading.trueDeg != null)) {
            waiting.forEach { it.complete(Unit) }
            waiting.clear()
        }
    }
}
