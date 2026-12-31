package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.wire.BatteryReading
import com.areimel.quest3hud.link.wire.HeadingReading
import com.areimel.quest3hud.link.wire.LinkMessage
import com.areimel.quest3hud.link.wire.LocationReading
import com.areimel.quest3hud.link.wire.PhoneSensors
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.link.wire.SensorSnapshot
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.currentTime

const val BASE_MS = 1798675200000L

/** The phone's own clock under virtual time. */
@OptIn(ExperimentalCoroutinesApi::class)
fun TestScope.ownClock(): () -> Long = { BASE_MS + currentTime }

class FakeSensors : PhoneSensors {
    var location: LocationReading? = null
    var heading: HeadingReading? = null
    var battery: BatteryReading? = null
    val wants = mutableListOf<Pair<Set<SensorGroup>, Boolean>>()

    override fun want(groups: Set<SensorGroup>, live: Boolean) {
        wants.add(groups to live)
    }

    override fun snapshot() = SensorSnapshot(location = location, heading = heading, battery = battery)

    fun fix(atMs: Long) {
        location = LocationReading(1.0, 2.0, null, null, null, null, atMs)
    }
}

inline fun <reified T : LinkMessage> List<LinkMessage>.of(): List<T> = filterIsInstance<T>()
