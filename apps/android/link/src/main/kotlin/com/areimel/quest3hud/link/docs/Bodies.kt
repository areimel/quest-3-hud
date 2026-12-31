// The bodies of the five synced kinds (protocol 5.3 to 5.6). Enums stay text; toString never shows content.
package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.contract.Contract

sealed interface DocBody

data class FollowSettings(
    val mode: String, val swayStrength: Double, val deadZoneDegrees: Double, val pitchDeadZoneDegrees: Double,
    val easeSeconds: Double, val distance: Double, val scale: Double,
) {
    override fun toString() = "FollowSettings"
}

data class WidgetPlacement(val widget: String, val options: Map<String, String>) {
    override fun toString() = "WidgetPlacement"
}

/** Also the shape of an `unplaced` group, whose section may be any text. */
data class WidgetGroup(val id: String, val section: String, val widgets: List<WidgetPlacement>) {
    override fun toString() = "WidgetGroup"
}

data class Profile(
    val id: String, val name: String, val themeId: String, val follow: FollowSettings,
    val groups: List<WidgetGroup>, val unplaced: List<WidgetGroup> = emptyList(),
    val version: Int = Contract.ProfileLimits.VERSION,
) : DocBody {
    override fun toString() = "Profile"
}

data class NoteLine(val text: String, val isCheckbox: Boolean, val done: Boolean) {
    override fun toString() = "NoteLine"
}

data class NoteList(val id: String, val name: String, val lines: List<NoteLine>) : DocBody {
    override fun toString() = "NoteList"
}

data class TimerState(
    val mode: String, val running: Boolean, val durationMs: Long, val anchorUtcMs: Long, val accumulatedMs: Long,
    val label: String, val phase: String, val workMs: Long, val breakMs: Long, val completedPomodoros: Int,
    val alertPending: Boolean, val alertDueUtcMs: Long,
) : DocBody {
    override fun toString() = "TimerState"
}

data class Weather(
    val placeName: String, val latitude: Double, val longitude: Double, val hasLocation: Boolean, val unit: String,
) : DocBody {
    override fun toString() = "Weather"
}

/** `curveRadius` is `visor.curveRadius` on the wire. */
data class Prefs(
    val activeProfileId: String, val use24Hour: Boolean, val brightness: Double, val effectsEnabled: Boolean,
    val soundEnabled: Boolean, val brightRoom: Boolean, val curveRadius: Double,
    val glow: String, val displayTexture: String, val glass: String, val motes: String,
) : DocBody {
    override fun toString() = "Prefs"
}
