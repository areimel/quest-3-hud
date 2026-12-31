package com.areimel.quest3hud.phone.sensors

import android.content.SharedPreferences

internal class PrefsStepStore(private val prefs: SharedPreferences) : StepStore {
    override fun load(): StepState? {
        if (!prefs.contains("stepDay")) return null
        return StepState(
            day = prefs.getLong("stepDay", 0),
            count = prefs.getLong("stepCount", 0),
            lastTotal = if (prefs.contains("stepTotal")) prefs.getLong("stepTotal", 0) else null,
            sinceMs = prefs.getLong("stepSince", 0),
        )
    }

    override fun save(state: StepState) {
        val edit = prefs.edit()
            .putLong("stepDay", state.day)
            .putLong("stepCount", state.count)
            .putLong("stepSince", state.sinceMs)
        if (state.lastTotal == null) edit.remove("stepTotal") else edit.putLong("stepTotal", state.lastTotal)
        edit.apply()
    }
}
