// The shape of each served kind (protocol 5.3 to 5.6), in the order of the TypeScript schemas.
package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.contract.Contract

internal val placeableSections = Contract.sectionIds - "Centre"
private const val NOTE_BREAKS = "\r\n\u0085\u2028\u2029"

internal fun Check.readBody(kind: String): DocBody = when (kind) {
    "profile" -> readProfile()
    "notes" -> readNoteList()
    "timer" -> readTimer()
    "weather" -> readWeather()
    else -> readPrefs()
}

private fun Check.readProfile(): Profile {
    val version = Contract.ProfileLimits.VERSION.toLong()
    whole("version", version, version)
    val id = safeId("id")
    val maxName = Contract.PROFILE_NAME_WIRE_MAX_LENGTH
    val name = text("name", maxName, min = 1)
    val themeId = text("themeId", maxName, min = 1)
    val follow = obj("follow").readFollow()
    val max = Contract.PROFILE_MAX_GROUPS
    val groups = objects("groups", max) { readGroup(placeable = true) }
    val unplaced = if (has("unplaced")) objects("unplaced", max) { readGroup(placeable = false) } else emptyList()
    val all = groups + unplaced
    if (all.distinctBy { it.id }.size != all.size) invalid("groups", "two groups have one id")
    return Profile(id, name, themeId, follow, groups, unplaced)
}

private fun Check.readFollow() = FollowSettings(
    mode = choice("mode", Contract.followModes),
    swayStrength = number("swayStrength", Contract.Follow.swayStrength),
    deadZoneDegrees = number("deadZoneDegrees", Contract.Follow.deadZoneDegrees),
    pitchDeadZoneDegrees = number("pitchDeadZoneDegrees", Contract.Follow.pitchDeadZoneDegrees),
    easeSeconds = number("easeSeconds", Contract.Follow.easeSeconds),
    distance = number("distance", Contract.Follow.distance),
    scale = number("scale", Contract.Follow.scale),
)

private fun Check.readGroup(placeable: Boolean): WidgetGroup {
    val id = text("id", Contract.GROUP_ID_MAX_LENGTH, min = 1)
    val widgets = objects("widgets", Contract.GROUP_MAX_WIDGETS, min = 1) {
        WidgetPlacement(text("widget", Contract.WIDGET_ID_MAX_LENGTH, min = 1), options("options"))
    }
    val section = if (placeable) {
        choice("section", placeableSections)
    } else {
        text("section", Contract.SECTION_NAME_MAX_LENGTH)
    }
    return WidgetGroup(id, section, widgets)
}

private fun Check.readNoteList() = NoteList(
    id = safeId("id"),
    name = line("name", Contract.NotesLimits.MAX_NAME_LENGTH, NOTE_BREAKS),
    lines = objects("lines", Contract.NotesLimits.MAX_LINES_PER_LIST) {
        NoteLine(
            line("text", Contract.NotesLimits.MAX_LINE_LENGTH, NOTE_BREAKS),
            flag("isCheckbox"),
            flag("done"),
        )
    },
)

private fun Check.readTimer(): TimerState {
    val min = Contract.TimerLimits.MIN_LENGTH_MS
    val max = Contract.TIMER_MAX_LENGTH_MS
    return TimerState(
        mode = choice("mode", Contract.timerModes),
        running = flag("running"),
        durationMs = whole("durationMs", min, max),
        anchorUtcMs = whole("anchorUtcMs", 0),
        accumulatedMs = whole("accumulatedMs", 0),
        label = line("label", Contract.TIMER_LABEL_MAX_LENGTH),
        phase = choice("phase", Contract.pomodoroPhases),
        workMs = whole("workMs", min, max),
        breakMs = whole("breakMs", min, max),
        completedPomodoros = whole("completedPomodoros", 0, Int.MAX_VALUE.toLong()).toInt(),
        alertPending = flag("alertPending"),
        alertDueUtcMs = whole("alertDueUtcMs", 0),
    )
}

private fun Check.readWeather() = Weather(
    placeName = line("placeName", Contract.PLACE_NAME_MAX_LENGTH),
    latitude = number("latitude", -90.0, 90.0),
    longitude = number("longitude", -180.0, 180.0),
    hasLocation = flag("hasLocation"),
    unit = choice("unit", Contract.temperatureUnits),
)

private fun Check.readPrefs(): Prefs {
    val fallback = Defaults.prefs()
    val levels = Contract.effectLevels
    return Prefs(
        activeProfileId = safeId("activeProfileId"),
        use24Hour = flag("use24Hour"),
        brightness = number("brightness", Contract.PrefsLimits.brightness),
        effectsEnabled = flag("effectsEnabled"),
        soundEnabled = flag("soundEnabled"),
        brightRoom = flag("brightRoom"),
        curveRadius = obj("visor").number("curveRadius", Contract.PrefsLimits.curveRadius),
        glow = choiceOr("glow", levels, fallback.glow),
        displayTexture = choiceOr("displayTexture", levels, fallback.displayTexture),
        glass = choiceOr("glass", levels, fallback.glass),
        motes = choiceOr("motes", levels, fallback.motes),
    )
}
