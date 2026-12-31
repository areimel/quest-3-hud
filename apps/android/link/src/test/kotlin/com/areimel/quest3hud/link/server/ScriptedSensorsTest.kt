package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.RepoFiles
import com.areimel.quest3hud.link.contract.items
import com.areimel.quest3hud.link.contract.number
import com.areimel.quest3hud.link.contract.obj
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.whole
import kotlinx.serialization.json.JsonObject
import org.junit.Assert.assertEquals
import org.junit.Test

class ScriptedSensorsTest {
    @Test
    fun matchesTheFirstDataVector() {
        val message = (RepoFiles.vectors("sensors").obj("data").items("valid").first() as JsonObject).obj("message")
        val at = message.whole("atMs")
        val sensors = ScriptedSensors { at }.snapshot()

        val location = message.obj("location")
        with(sensors.location!!) {
            assertEquals(location.number("lat"), lat!!, 0.0)
            assertEquals(location.number("lon"), lon!!, 0.0)
            assertEquals(location.number("accuracyM"), accuracyM!!, 0.0)
            assertEquals(location.number("altitudeM"), altitudeM!!, 0.0)
            assertEquals(location.number("speedMps"), speedMps!!, 0.0)
            assertEquals(location.number("courseDeg"), courseDeg!!, 0.0)
            assertEquals(location.whole("fixMs"), fixMs)
        }
        val bearing = checkNotNull(sensors.heading)
        val steps = checkNotNull(sensors.steps)
        val battery = checkNotNull(sensors.battery)
        val radio = checkNotNull(sensors.signal)
        val heading = message.obj("heading")
        assertEquals(heading.number("magneticDeg"), bearing.magneticDeg!!, 0.0)
        assertEquals(heading.number("trueDeg"), bearing.trueDeg!!, 0.0)
        assertEquals(heading.text("accuracy"), bearing.accuracy)
        assertEquals(message.obj("steps").whole("today"), steps.today)
        assertEquals(message.obj("steps").whole("sinceMs"), steps.sinceMs)
        assertEquals(message.obj("battery").whole("percent").toInt(), battery.percent)
        assertEquals("false", message.obj("battery")["charging"].toString())
        assertEquals(false, battery.charging)
        val signal = message.obj("signal")
        assertEquals(signal.text("network"), radio.network)
        assertEquals(signal.text("generation"), radio.generation)
        assertEquals(signal.whole("bars").toInt(), radio.bars)
    }
}
