// The operations of `phoneOps`, each with the input and output of the PC operation of the same id.
// Input is checked strictly: an unknown, missing or mistyped field is refused.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.BadField
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.flagOrNull
import com.areimel.quest3hud.link.contract.number
import com.areimel.quest3hud.link.contract.numberOrNull
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.textOrNull
import com.areimel.quest3hud.link.contract.whole
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Prefs
import com.areimel.quest3hud.link.docs.TimerState
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Refused
import com.areimel.quest3hud.link.sync.LinkClock
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.addJsonObject
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put
import kotlinx.serialization.json.putJsonArray
import kotlinx.serialization.json.putJsonObject

internal class Operation(val fields: Set<String>, val run: suspend (JsonObject) -> JsonElement)

internal suspend fun runOperation(operations: Map<String, Operation>, id: String, input: JsonObject): JsonElement {
    val operation = operations[id] ?: throw Refused("The phone has no operation \"$id\".")
    if (!operation.fields.containsAll(input.keys)) throw Refused("The input has a field $id does not take.")
    return try {
        withContext(Dispatchers.IO) { operation.run(input) }
    } catch (e: BadField) {
        throw Refused("${e.path}: ${e.why}")
    }
}

private fun JsonObject.listId(): String = text("listId").ifEmpty { throw BadField("listId", "empty") }

private fun JsonObject.index(): Int {
    val value = whole("index")
    if (value < 0) throw BadField("index", "below 0")
    return minOf(value, Int.MAX_VALUE.toLong()).toInt()
}

private fun JsonObject.durationMs(): Long {
    val value = this["duration"] as? JsonPrimitive ?: throw badLength()
    val ms = if (value.isString) {
        parseDuration(value.content)
    } else {
        numberOrNull("duration")?.let { Math.round(it * 1000) }
    }
    return ms ?: throw badLength()
}

private fun JsonObject.effect(key: String): String? = textOrNull(key)?.also {
    if (it !in Contract.effectLevels) throw BadField(key, "not an effect level")
}

private fun prefsChange(input: JsonObject): (Prefs) -> Prefs {
    val profile = input.textOrNull("activeProfileId")
    val use24Hour = input.flagOrNull("use24Hour")
    val brightness = input.numberOrNull("brightness")
    val effects = input.flagOrNull("effectsEnabled")
    val sound = input.flagOrNull("soundEnabled")
    val brightRoom = input.flagOrNull("brightRoom")
    val radius = input.numberOrNull("curveRadius")
    val glow = input.effect("glow")
    val texture = input.effect("displayTexture")
    val glass = input.effect("glass")
    val motes = input.effect("motes")
    return { p ->
        p.copy(
            activeProfileId = profile ?: p.activeProfileId,
            use24Hour = use24Hour ?: p.use24Hour,
            brightness = brightness ?: p.brightness,
            effectsEnabled = effects ?: p.effectsEnabled,
            soundEnabled = sound ?: p.soundEnabled,
            brightRoom = brightRoom ?: p.brightRoom,
            curveRadius = radius ?: p.curveRadius,
            glow = glow ?: p.glow,
            displayTexture = texture ?: p.displayTexture,
            glass = glass ?: p.glass,
            motes = motes ?: p.motes,
        )
    }
}

private val prefsFields = setOf(
    "activeProfileId", "use24Hour", "brightness", "effectsEnabled", "soundEnabled", "brightRoom",
    "glow", "displayTexture", "glass", "motes", "curveRadius",
)

/** The PC's summary of a profile. */
private fun summary(library: Library, entry: ProfileEntry): JsonObject {
    val wire = DocumentCodec.write(entry.profile)
    return buildJsonObject {
        for (key in listOf("id", "name", "themeId", "follow")) wire[key]?.let { put(key, it) }
        put("widgetCount", entry.profile.groups.sumOf { it.widgets.size })
        put("shipped", entry.shipped)
        put("modified", entry.modified)
        put("active", library.isActive(entry))
    }
}

private fun summaries(lists: List<NoteList>) = buildJsonObject {
    putJsonArray("lists") {
        for (list in lists) addJsonObject {
            put("id", list.id)
            put("name", list.name)
            put("lineCount", list.lines.size)
            put("openCount", list.lines.count { it.isCheckbox && !it.done })
        }
    }
}

/** The saved timer and what it says now. */
private fun timerState(timer: TimerState, now: Long): JsonObject {
    val view = TimerView.of(timer, now)
    return buildJsonObject {
        put("timer", DocumentCodec.write(timer))
        putJsonObject("display") {
            put("mode", view.mode)
            put("phase", view.phase)
            put("running", view.running)
            put("elapsedMs", view.elapsedMs)
            put("remainingMs", view.remainingMs)
            put("time", view.time)
            put("progress", view.progress)
            put("completedPomodoros", view.completedPomodoros)
            put("alertPending", view.alertPending)
            put("overdueMs", view.overdueMs)
            put("caption", view.caption)
            put("detail", view.detail)
            put("primaryLabel", view.primaryLabel)
            put("urgent", view.urgent)
            put("canReset", view.canReset)
            put("canSetLength", view.canSetLength)
            put("length", view.length)
            val alert = view.alert
            if (alert == null) {
                put("alert", JsonNull)
            } else {
                putJsonObject("alert") {
                    put("title", alert.title)
                    put("message", alert.message)
                }
            }
        }
    }
}

internal fun phoneOperations(
    actions: PhoneActions,
    documents: Documents,
    clock: LinkClock,
): Map<String, Operation> {
    fun op(vararg fields: String, run: suspend (JsonObject) -> JsonElement) = Operation(fields.toSet(), run)
    fun notes(vararg fields: String, run: suspend (JsonObject) -> NoteList) =
        Operation(fields.toSet() + "listId") { DocumentCodec.write(run(it)) }
    fun timer(vararg fields: String, run: suspend (JsonObject) -> TimerState) =
        Operation(fields.toSet()) { timerState(run(it), clock.now()) }

    return linkedMapOf(
        "profiles.list" to op {
            val library = documents.readLibrary()
            buildJsonObject {
                putJsonArray("profiles") { library.entries.forEach { add(summary(library, it)) } }
            }
        },
        // The PC also returns the visor layout; the phone does not port the layout rules.
        "profiles.activate" to op("profileId") { input ->
            val entry = documents.activate(input.text("profileId").ifEmpty { throw BadField("profileId", "empty") })
            buildJsonObject { put("profile", summary(documents.readLibrary(), entry)) }
        },
        "prefs.get" to op { DocumentCodec.write(actions.prefs()) },
        "prefs.set" to Operation(prefsFields) { DocumentCodec.write(actions.setPrefs(prefsChange(it))) },
        "weather.get" to op { DocumentCodec.write(actions.weather()) },
        "weather.searchPlaces" to op("query") { input ->
            val found = actions.searchPlaces(input.text("query"))
            buildJsonObject {
                putJsonArray("places") {
                    for (place in found) addJsonObject {
                        put("placeName", place.placeName)
                        put("latitude", place.latitude)
                        put("longitude", place.longitude)
                    }
                }
            }
        },
        "weather.setPlace" to op("placeName", "latitude", "longitude") {
            val place = Place(it.text("placeName"), it.number("latitude"), it.number("longitude"))
            DocumentCodec.write(actions.setPlace(place))
        },
        "weather.clearPlace" to op { DocumentCodec.write(actions.clearPlace()) },
        "weather.setUnit" to op("unit") { DocumentCodec.write(actions.setUnit(it.text("unit"))) },
        "notes.lists" to op { summaries(actions.noteLists()) },
        "notes.get" to notes { documents.findList(it.listId()) },
        "notes.createList" to op("name") { DocumentCodec.write(actions.createList(it.text("name"))) },
        "notes.renameList" to notes("name") { actions.renameList(it.listId(), it.text("name")) },
        "notes.deleteList" to notes { actions.deleteList(it.listId()) },
        "notes.addLine" to notes("text", "isCheckbox", "index") {
            val at = if (it["index"] == null || it["index"] is JsonNull) null else it.index()
            documents.insertLine(it.listId(), it.text("text"), it.flagOrNull("isCheckbox") ?: true, at)
        },
        "notes.setLine" to notes("index", "text", "isCheckbox", "done") {
            actions.setLine(
                it.listId(), it.index(), it.textOrNull("text"), it.flagOrNull("isCheckbox"), it.flagOrNull("done"),
            )
        },
        "notes.toggleLine" to notes("index") { actions.toggleLine(it.listId(), it.index()) },
        "notes.removeLine" to notes("index") { actions.removeLine(it.listId(), it.index()) },
        "notes.clearDone" to notes { actions.clearDone(it.listId()) },
        "timer.get" to timer { actions.timer() },
        "timer.start" to timer { actions.startTimer() },
        "timer.pause" to timer { actions.pauseTimer() },
        "timer.reset" to timer { actions.resetTimer() },
        "timer.acknowledge" to timer { actions.acknowledgeTimer() },
        "timer.setMode" to timer("mode") { actions.setTimerMode(it.text("mode")) },
        "timer.setCountdown" to timer("duration", "start") {
            actions.setCountdown(it.durationMs(), it.flagOrNull("start") ?: false)
        },
    )
}
