@file:OptIn(ExperimentalCoroutinesApi::class)

package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.wire.BatteryReading
import com.areimel.quest3hud.link.wire.HeadingReading
import com.areimel.quest3hud.link.wire.LinkMessage
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.link.wire.SensorsAlign
import com.areimel.quest3hud.link.wire.SensorsData
import com.areimel.quest3hud.link.wire.SensorsSub
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.launch
import kotlinx.coroutines.test.TestScope
import kotlinx.coroutines.test.advanceTimeBy
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class SensorFeedTest {
    private val sensors = FakeSensors()
    private val sent = mutableListOf<LinkMessage>()

    private fun TestScope.feed() = SensorFeed(sensors, LinkClock(ownClock(), 9000), backgroundScope, sent::add)

    private fun sub(vararg groups: SensorGroup, live: Boolean = true) = SensorsSub(groups.toSet(), live)

    private fun battery() = BatteryReading(50, false)

    private fun compass() = HeadingReading(10.0, null, "high")

    @Test
    fun sendsEveryIntervalInThePhonesOwnTimeUntilStopped() = runTest {
        val feed = feed()
        sensors.battery = battery()
        sensors.heading = compass()
        feed.subscribe(sub(SensorGroup.BATTERY))
        advanceTimeBy(2001)
        val data = sent.of<SensorsData>()
        assertEquals(listOf(BASE_MS, BASE_MS + 1000, BASE_MS + 2000), data.map { it.atMs })
        assertNull(data.first().snapshot.heading)

        feed.stop()
        advanceTimeBy(5000)
        assertEquals(3, sent.size)
        assertEquals(emptySet<SensorGroup>() to false, sensors.wants.last())
    }

    @Test
    fun aNewSubscriptionReplacesTheOldWithoutCrowdingMessages() = runTest {
        val feed = feed()
        sensors.battery = battery()
        sensors.heading = compass()
        feed.subscribe(sub(SensorGroup.BATTERY))
        advanceTimeBy(100)
        feed.subscribe(sub())
        feed.subscribe(sub(SensorGroup.HEADING, live = false))
        runCurrent()
        assertEquals(1, sent.size)
        advanceTimeBy(901)
        assertEquals(BASE_MS + 1000, sent.of<SensorsData>().last().atMs)
        assertNull(sent.of<SensorsData>().last().snapshot.battery)
        assertEquals(setOf(SensorGroup.HEADING) to false, sensors.wants.last())
    }

    @Test
    fun aLostHeadingIsSaidOnceAndNothingKnownSendsNothing() = runTest {
        val feed = feed()
        feed.subscribe(sub(SensorGroup.HEADING))
        advanceTimeBy(1500)
        assertEquals(0, sent.size)
        sensors.heading = compass()
        advanceTimeBy(1000)
        sensors.heading = null
        advanceTimeBy(3000)
        val data = sent.of<SensorsData>()
        assertEquals(2, data.size)
        assertNull(data.last().snapshot.heading!!.magneticDeg)
    }

    @Test
    fun aLostGroupIsSaidOnceAsAnEmptyOne() = runTest {
        val feed = feed()
        sensors.battery = battery()
        sensors.fix(1)
        feed.subscribe(sub(SensorGroup.BATTERY, SensorGroup.LOCATION))
        advanceTimeBy(100)
        sensors.battery = null
        advanceTimeBy(2000)
        val data = sent.of<SensorsData>()
        assertEquals(3, data.size)
        assertNull(data[1].snapshot.battery!!.percent)
        assertNull(data[2].snapshot.battery)
    }

    @Test
    fun aLostSlowFixIsSaidAtOnce() = runTest {
        val feed = feed()
        sensors.fix(1)
        feed.subscribe(sub(SensorGroup.LOCATION, live = false))
        advanceTimeBy(100)
        sensors.location = null
        advanceTimeBy(5000)
        val data = sent.of<SensorsData>()
        assertEquals(2, data.size)
        assertNull(data.last().snapshot.location!!.lat)
    }

    @Test
    fun slowLocationAloneGoesOnlyOnANewFix() = runTest {
        val feed = feed()
        sensors.fix(1)
        feed.subscribe(sub(SensorGroup.LOCATION, live = false))
        advanceTimeBy(5000)
        assertEquals(1, sent.size)
        sensors.fix(2)
        advanceTimeBy(5000)
        assertEquals(2, sent.size)
        assertEquals(setOf(SensorGroup.LOCATION) to false, sensors.wants.last())
    }

    @Test
    fun alignSendsTheHeadingFirstAndLetsItGoAfterwards() = runTest {
        val feed = feed()
        sensors.battery = battery()
        feed.subscribe(sub(SensorGroup.BATTERY))
        advanceTimeBy(100)
        backgroundScope.launch { feed.align() }
        runCurrent()
        assertEquals(setOf(SensorGroup.BATTERY, SensorGroup.HEADING) to true, sensors.wants.last())
        sensors.heading = compass()
        assertEquals(0, sent.of<SensorsAlign>().size)
        advanceTimeBy(901)
        assertEquals(1, sent.of<SensorsAlign>().size)
        val before = sent[sent.lastIndex - 1] as SensorsData
        assertEquals(10.0, before.snapshot.heading!!.magneticDeg!!, 0.0)
        advanceTimeBy(5000)
        assertEquals(setOf(SensorGroup.BATTERY) to true, sensors.wants.last())
        assertNull(sent.of<SensorsData>().last().snapshot.heading)
        assertEquals(1, sent.of<SensorsAlign>().size)
    }

    @Test
    fun alignGoesWithoutAHeadingAfterTheWaitAndAtOnceWithNoSubscription() = runTest {
        val feed = feed()
        backgroundScope.launch { feed.align() }
        runCurrent()
        assertEquals(listOf(BASE_MS), sent.of<SensorsAlign>().map { it.atMs })
        assertEquals(1, sent.size)

        feed.subscribe(sub(SensorGroup.HEADING))
        backgroundScope.launch { feed.align() }
        advanceTimeBy(1499)
        assertEquals(1, sent.size)
        advanceTimeBy(2)
        assertEquals(2, sent.of<SensorsAlign>().size)
    }

    @Test
    fun alignIsDroppedWhenTheLinkGoes() = runTest {
        val feed = feed()
        feed.subscribe(sub(SensorGroup.HEADING))
        backgroundScope.launch { feed.align() }
        runCurrent()
        feed.stop()
        advanceTimeBy(3000)
        assertEquals(0, sent.size)
    }

    @Test
    fun aSubscriptionAfterStopTurnsNothingOn() = runTest {
        val feed = feed()
        sensors.battery = battery()
        feed.stop()
        feed.subscribe(sub(SensorGroup.LOCATION, SensorGroup.BATTERY))
        advanceTimeBy(3000)
        assertEquals(emptySet<SensorGroup>() to false, sensors.wants.last())
        assertEquals(0, sent.size)
    }
}
