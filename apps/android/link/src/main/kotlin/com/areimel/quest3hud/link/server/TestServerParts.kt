// What the command-line test server puts where the app has sensors and a database.
package com.areimel.quest3hud.link.server

import com.areimel.quest3hud.link.contract.obj
import com.areimel.quest3hud.link.contract.objOrNull
import com.areimel.quest3hud.link.contract.parseJson
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.wholeOrNull
import com.areimel.quest3hud.link.docs.Ids
import com.areimel.quest3hud.link.wire.BatteryReading
import com.areimel.quest3hud.link.wire.HeadingReading
import com.areimel.quest3hud.link.wire.LocationReading
import com.areimel.quest3hud.link.wire.PhoneSensors
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.link.wire.SensorSnapshot
import com.areimel.quest3hud.link.wire.SignalReading
import com.areimel.quest3hud.link.wire.StepsReading
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonObject
import java.io.File
import java.util.Base64

/** How old the vector's fix and step count are when it is sent. */
internal const val FIX_AGE_MS = 400L
internal const val STEPS_AGE_MS = 36_000_000L

/** The first `data.valid` case of `vectors/sensors.json`, with times near the present. */
internal class ScriptedSensors(private val now: () -> Long) : PhoneSensors {
    override fun want(groups: Set<SensorGroup>, live: Boolean) = Unit

    override fun snapshot(): SensorSnapshot {
        val at = now()
        return SensorSnapshot(
            location = LocationReading(53.79648, -1.54785, 4.5, 63.2, 1.4, 271.5, at - FIX_AGE_MS),
            heading = HeadingReading(268.25, 267.5, "high"),
            steps = StepsReading(4210, at - STEPS_AGE_MS),
            battery = BatteryReading(81, false),
            signal = SignalReading("cell", "5g", 3),
        )
    }
}

/** The device id and the pairing in `<dir>/link.json`, so that `resume` works after a restart. */
internal class FilePairingStore(directory: File) : PairingStore {
    private val file = File(directory.apply { mkdirs() }, "link.json")
    private val saved = if (file.exists()) parseJson(file.readText()) as? JsonObject else null
    val deviceId: String = saved?.text("deviceId") ?: Ids.newDeviceId()
    private var headset: PairedHeadset? = saved?.objOrNull("headset")?.let {
        PairedHeadset(it.text("deviceId"), it.text("name"), Base64.getDecoder().decode(it.text("secret")), it.wholeOrNull("lastSyncMs"))
    }

    init {
        write()
    }

    @Synchronized
    override fun load(): PairedHeadset? = headset

    @Synchronized
    override fun save(headset: PairedHeadset) {
        this.headset = headset
        write()
    }

    @Synchronized
    override fun clear() {
        headset = null
        write()
    }

    private fun write() {
        val json = buildJsonObject {
            put("deviceId", deviceId)
            headset?.let {
                putJsonObject("headset") {
                    put("deviceId", it.deviceId)
                    put("name", it.name)
                    put("secret", Base64.getEncoder().encodeToString(it.secret))
                    it.lastSyncMs?.let { at -> put("lastSyncMs", at) }
                }
            }
        }
        file.writeText(json.toString())
    }
}
