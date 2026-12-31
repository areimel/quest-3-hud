// Bodies as JSON, with the field names of the protocol.
package com.areimel.quest3hud.link.docs

import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

private fun json(vararg fields: Pair<String, Any>): JsonObject =
    JsonObject(fields.associate { (key, value) -> key to element(value) })

private fun element(value: Any): JsonElement = when (value) {
    is JsonElement -> value
    is String -> JsonPrimitive(value)
    is Boolean -> JsonPrimitive(value)
    // Whole values print without a point; NaN and infinity are not JSON.
    is Double -> when {
        !value.isFinite() -> JsonPrimitive(0)
        value % 1.0 == 0.0 -> JsonPrimitive(value.toLong())
        else -> JsonPrimitive(value)
    }
    is Number -> JsonPrimitive(value)
    else -> error("no JSON form")
}

private fun <T> array(items: List<T>, write: (T) -> JsonObject) = JsonArray(items.map(write))

private fun groups(list: List<WidgetGroup>) = array(list) { group ->
    json(
        "id" to group.id,
        "section" to group.section,
        "widgets" to array(group.widgets) { placement ->
            json(
                "widget" to placement.widget,
                "options" to JsonObject(placement.options.mapValues { JsonPrimitive(it.value) }),
            )
        },
    )
}

private fun follow(f: FollowSettings) = json(
    "mode" to f.mode, "swayStrength" to f.swayStrength, "deadZoneDegrees" to f.deadZoneDegrees,
    "pitchDeadZoneDegrees" to f.pitchDeadZoneDegrees, "easeSeconds" to f.easeSeconds,
    "distance" to f.distance, "scale" to f.scale,
)

internal fun writeBody(body: DocBody): JsonObject = when (body) {
    is Profile -> {
        val main = json(
            "version" to body.version, "id" to body.id, "name" to body.name, "themeId" to body.themeId,
            "follow" to follow(body.follow), "groups" to groups(body.groups),
        )
        if (body.unplaced.isEmpty()) main else JsonObject(main + ("unplaced" to groups(body.unplaced)))
    }
    is NoteList -> json(
        "id" to body.id,
        "name" to body.name,
        "lines" to array(body.lines) { json("text" to it.text, "isCheckbox" to it.isCheckbox, "done" to it.done) },
    )
    is TimerState -> json(
        "mode" to body.mode, "running" to body.running, "durationMs" to body.durationMs,
        "anchorUtcMs" to body.anchorUtcMs, "accumulatedMs" to body.accumulatedMs, "label" to body.label,
        "phase" to body.phase, "workMs" to body.workMs, "breakMs" to body.breakMs,
        "completedPomodoros" to body.completedPomodoros, "alertPending" to body.alertPending,
        "alertDueUtcMs" to body.alertDueUtcMs,
    )
    is Weather -> json(
        "placeName" to body.placeName, "latitude" to body.latitude, "longitude" to body.longitude,
        "hasLocation" to body.hasLocation, "unit" to body.unit,
    )
    is Prefs -> json(
        "activeProfileId" to body.activeProfileId, "use24Hour" to body.use24Hour, "brightness" to body.brightness,
        "effectsEnabled" to body.effectsEnabled, "soundEnabled" to body.soundEnabled,
        "brightRoom" to body.brightRoom, "visor" to json("curveRadius" to body.curveRadius), "glow" to body.glow,
        "displayTexture" to body.displayTexture, "glass" to body.glass, "motes" to body.motes,
    )
}
