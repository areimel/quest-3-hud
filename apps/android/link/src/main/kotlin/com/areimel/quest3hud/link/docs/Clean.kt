// What a sender does before sending: the text rules and limits. Idempotent, as the TypeScript `clean*`.
package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.MAX_SAFE_INTEGER
import java.util.Locale

/** Placement options that stay on each side. */
private val localOptions = mapOf("notes" to setOf("page"))

/** Within the range, with at most 3 decimals, as the headset stores 32-bit floats. */
private fun setting(value: Double, range: Contract.Range): Double {
    val finite = if (value.isFinite()) value else range.default
    return Math.round(finite.coerceIn(range.min, range.max) * 1000) / 1000.0
}

private fun cleanFollow(f: FollowSettings) = FollowSettings(
    mode = f.mode,
    swayStrength = setting(f.swayStrength, Contract.Follow.swayStrength),
    deadZoneDegrees = setting(f.deadZoneDegrees, Contract.Follow.deadZoneDegrees),
    pitchDeadZoneDegrees = setting(f.pitchDeadZoneDegrees, Contract.Follow.pitchDeadZoneDegrees),
    easeSeconds = setting(f.easeSeconds, Contract.Follow.easeSeconds),
    distance = setting(f.distance, Contract.Follow.distance),
    scale = setting(f.scale, Contract.Follow.scale),
)

private fun cleanPlacement(placement: WidgetPlacement): WidgetPlacement {
    val local = localOptions[placement.widget].orEmpty()
    val kept = placement.options.entries
        .filter { (key, _) -> key.length in 1..Contract.OPTION_KEY_MAX_LENGTH && key !in local }
        .take(Contract.PLACEMENT_MAX_OPTIONS)
        .associate { (key, value) -> key to Text.truncate(value, Contract.OPTION_VALUE_MAX_LENGTH) }
    return WidgetPlacement(placement.widget, kept)
}

/** Drops unusable widgets and the groups that are then empty. */
private fun tidy(groups: List<WidgetGroup>): List<WidgetGroup> = groups.map { group ->
    group.copy(
        widgets = group.widgets
            .filter { it.widget.length in 1..Contract.WIDGET_ID_MAX_LENGTH }
            .take(Contract.GROUP_MAX_WIDGETS)
            .map(::cleanPlacement),
    )
}.filter { it.widgets.isNotEmpty() }

/** `g-<section in lowercase>`, then `-2`, `-3`, the first not in [used]. */
private fun freeGroupId(section: String, used: Set<String>): String {
    val stem = Text.truncate("g-" + section.lowercase(Locale.ROOT), Contract.GROUP_ID_MAX_LENGTH - 4)
    var id = stem
    var n = 2
    while (id in used) id = "$stem-${n++}"
    return id
}

/** Gives every group without a usable, unique id one derived from its section. */
private fun assignGroupIds(groups: List<WidgetGroup>): List<WidgetGroup> {
    val used = HashSet<String>()
    val keeps = groups.map { it.id.length in 1..Contract.GROUP_ID_MAX_LENGTH && used.add(it.id) }
    return groups.mapIndexed { index, group ->
        if (keeps[index]) group else group.copy(id = freeGroupId(group.section, used).also { used.add(it) })
    }
}

internal fun cleanProfile(draft: Profile): Profile {
    val listed = tidy(draft.groups)
    val set = tidy(draft.unplaced)
    val named = assignGroupIds(listed + set)
    val (groups, misplaced) = named.take(listed.size).partition { it.section in placeableSections }
    val unplaced = (named.drop(listed.size) + misplaced)
        .take(Contract.PROFILE_MAX_GROUPS)
        .map { it.copy(section = Text.truncate(it.section, Contract.SECTION_NAME_MAX_LENGTH)) }
    val maxName = Contract.PROFILE_NAME_WIRE_MAX_LENGTH
    return Profile(
        id = draft.id,
        name = Text.flat(draft.name, maxName).ifEmpty { draft.id },
        themeId = Text.truncate(draft.themeId, maxName).ifEmpty { Contract.DEFAULT_THEME_ID },
        follow = cleanFollow(draft.follow),
        groups = groups.take(Contract.PROFILE_MAX_GROUPS),
        unplaced = unplaced,
    )
}

internal fun cleanNoteList(list: NoteList): NoteList {
    val lines = list.lines
        .map { NoteLine(Text.joined(it.text, Contract.NotesLimits.MAX_LINE_LENGTH), it.isCheckbox, it.isCheckbox && it.done) }
        .filter { it.text.isNotEmpty() }
        .take(Contract.NotesLimits.MAX_LINES_PER_LIST)
    val name = Text.joined(list.name, Contract.NotesLimits.MAX_NAME_LENGTH)
    return NoteList(list.id, name.ifEmpty { Contract.NotesLimits.FALLBACK_LIST_NAME }, lines)
}

internal fun cleanTimer(t: TimerState): TimerState {
    fun length(value: Long) = value.coerceIn(Contract.TimerLimits.MIN_LENGTH_MS, Contract.TIMER_MAX_LENGTH_MS)
    fun time(value: Long) = value.coerceIn(0, MAX_SAFE_INTEGER)
    return t.copy(
        durationMs = length(t.durationMs),
        anchorUtcMs = time(t.anchorUtcMs),
        accumulatedMs = time(t.accumulatedMs),
        label = Text.flat(t.label, Contract.TIMER_LABEL_MAX_LENGTH),
        workMs = length(t.workMs),
        breakMs = length(t.breakMs),
        completedPomodoros = t.completedPomodoros.coerceAtLeast(0),
        alertDueUtcMs = time(t.alertDueUtcMs),
    )
}

internal fun cleanWeather(w: Weather): Weather {
    fun coordinate(value: Double, limit: Double) =
        if (w.hasLocation && value.isFinite()) value.coerceIn(-limit, limit) else 0.0
    return w.copy(
        placeName = if (w.hasLocation) Text.flat(w.placeName, Contract.PLACE_NAME_MAX_LENGTH) else "",
        latitude = coordinate(w.latitude, 90.0),
        longitude = coordinate(w.longitude, 180.0),
    )
}

internal fun cleanPrefs(p: Prefs): Prefs = p.copy(
    activeProfileId = if (Ids.isSafe(p.activeProfileId)) p.activeProfileId else Contract.DEFAULT_PROFILE_ID,
    brightness = setting(p.brightness, Contract.PrefsLimits.brightness),
    curveRadius = setting(p.curveRadius, Contract.PrefsLimits.curveRadius),
)
