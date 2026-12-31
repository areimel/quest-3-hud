package com.areimel.quest3hud.phone.ui.timer

import com.areimel.quest3hud.link.actions.PhoneActions
import com.areimel.quest3hud.link.actions.TimerView
import com.areimel.quest3hud.link.docs.TimerState
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.phone.ui.ScreenHolder
import com.areimel.quest3hud.phone.ui.watch
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.StateFlow
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/** Whether a countdown length can be chosen: not in other modes, and not once it has started. */
enum class LengthChoice { HIDDEN, LOCKED, OPEN }

fun lengthChoice(view: TimerView): LengthChoice = when {
    view.mode != "Countdown" -> LengthChoice.HIDDEN
    view.canSetLength -> LengthChoice.OPEN
    else -> LengthChoice.LOCKED
}

class TimerHolder(documents: Documents, private val actions: PhoneActions, scope: CoroutineScope) : ScreenHolder(scope) {
    /** The saved timer. The screen works out what it says now; that is never written back. */
    val state: StateFlow<TimerState?> = documents.watch { actions.timer() }.held()

    val presets: List<Long> get() = actions.timerPresets

    /** The one button that starts, pauses or resumes. */
    fun startOrPause(running: Boolean): Job = edit { if (running) actions.pauseTimer() else actions.startTimer() }

    fun reset(): Job = edit { actions.resetTimer() }

    fun dismiss(): Job = edit { actions.acknowledgeTimer() }

    fun setMode(mode: String): Job = edit { actions.setTimerMode(mode) }

    fun setLength(durationMs: Long): Job = edit { actions.setCountdown(durationMs, start = false) }

    /** A typed length such as "5m" or "25:00"; the operation reads it and refuses what it cannot. */
    fun setTypedLength(text: String): Job = edit {
        actions.invoke(
            "timer.setCountdown",
            buildJsonObject {
                put("duration", text)
                put("start", false)
            },
        )
    }
}
