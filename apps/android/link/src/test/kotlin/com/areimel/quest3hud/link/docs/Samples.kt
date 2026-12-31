// The examples of protocol 5.3 to 5.6 and helpers that change one value of them.
package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.contract.parseJson
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Assert.assertEquals

internal fun obj(text: String) = parseJson(text) as JsonObject

internal val profile = obj(
    """{"version":2,"id":"desk","name":"Desk","themeId":"phosphor",
    "follow":{"mode":"RoomPinned","swayStrength":1,"deadZoneDegrees":30,"pitchDeadZoneDegrees":15,
    "easeSeconds":0.4,"distance":1,"scale":1},
    "groups":[{"id":"g-topright","section":"TopRight","widgets":[{"widget":"timers","options":{"mode":"Pomodoro"}}]},
    {"id":"g-right","section":"Right","widgets":[{"widget":"notes","options":{"list":"To-do"}}]}]}""",
)

internal val notes = obj(
    """{"id":"to-do","name":"To-do","lines":[{"text":"Reply to messages","isCheckbox":true,"done":false},
    {"text":"Top task first","isCheckbox":false,"done":false}]}""",
)

internal val timer = obj(
    """{"mode":"Countdown","running":true,"durationMs":600000,"anchorUtcMs":1798675200000,"accumulatedMs":0,
    "label":"Glue","phase":"Work","workMs":1500000,"breakMs":300000,"completedPomodoros":0,
    "alertPending":false,"alertDueUtcMs":0}""",
)

internal val weather = obj(
    """{"placeName":"Leeds, England, United Kingdom","latitude":53.79648,"longitude":-1.54785,
    "hasLocation":true,"unit":"Celsius"}""",
)

internal val prefs = obj(
    """{"activeProfileId":"workbench","use24Hour":true,"brightness":1,"effectsEnabled":true,"soundEnabled":true,
    "brightRoom":false,"visor":{"curveRadius":0.8},"glow":"Full","displayTexture":"Full","glass":"Full","motes":"Low"}""",
)

internal fun element(value: Any?): JsonElement = when (value) {
    null -> JsonNull
    is JsonElement -> value
    is String -> JsonPrimitive(value)
    is Number -> JsonPrimitive(value)
    is Boolean -> JsonPrimitive(value)
    is List<*> -> JsonArray(value.map(::element))
    else -> error("no JSON form")
}

/** A copy with the value at a dotted path replaced; `REMOVE` drops it. */
internal fun JsonElement.with(path: String, value: Any?): JsonObject = change(path.split('.'), value) as JsonObject

internal val REMOVE = Any()

private fun JsonElement.change(path: List<String>, value: Any?): JsonElement {
    val key = path.first()
    val rest = path.drop(1)
    return when (this) {
        is JsonArray -> JsonArray(mapIndexed { i, item -> if (i == key.toInt()) item.next(rest, value) else item })
        is JsonObject -> if (rest.isEmpty() && value === REMOVE) {
            JsonObject(this - key)
        } else {
            JsonObject(this + (key to (this[key] ?: JsonNull).next(rest, value)))
        }
        else -> error("no such path")
    }
}

private fun JsonElement.next(rest: List<String>, value: Any?) =
    if (rest.isEmpty()) element(value) else change(rest, value)

internal fun parsed(id: String, body: JsonElement?): DocBody =
    (DocumentCodec.parse(id, body) as? ParsedDoc.Ok)?.body
        ?: error("rejected: ${DocumentCodec.parse(id, body).let { (it as ParsedDoc.Rejected).message }}")

internal fun assertRejected(code: String, id: String, body: JsonElement?) {
    val result = DocumentCodec.parse(id, body)
    assertEquals(code, (result as? ParsedDoc.Rejected)?.code ?: "ok")
}

internal fun assertOk(id: String, body: JsonElement) {
    parsed(id, body)
}
