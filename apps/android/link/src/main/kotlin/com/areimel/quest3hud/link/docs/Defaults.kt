package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.contract.Contract

/** The documents of a fresh install: `defaults` of the contract. */
object Defaults {
    /** Note lists, timer, weather and prefs; shipped profiles are not documents. */
    fun documents(): List<Pair<String, DocBody>> =
        noteLists().map { "notes/${it.id}" to it } +
            listOf("timer" to timer(), "weather" to weather(), "prefs" to prefs())

    private fun noteLists(): List<NoteList> = listOf(
        NoteList(
            "bench", "Bench",
            listOf(
                NoteLine("Iron: 350 C for leaded solder", false, false),
                NoteLine("Check polarity before power", true, false),
                NoteLine("Unplug iron when done", true, false),
            ),
        ),
        NoteList(
            "to-do", "To-do",
            listOf(
                NoteLine("Reply to messages", true, false),
                NoteLine("Drink some water", true, false),
                NoteLine("Top task first", false, false),
            ),
        ),
    )

    fun timer(): TimerState = TimerState(
        mode = "Countdown", running = false, durationMs = 300_000, anchorUtcMs = 0, accumulatedMs = 0, label = "",
        phase = "Work", workMs = 1_500_000, breakMs = 300_000, completedPomodoros = 0, alertPending = false,
        alertDueUtcMs = 0,
    )

    fun weather(): Weather = Weather("", 0.0, 0.0, false, "Celsius")

    fun prefs(): Prefs = Prefs(
        activeProfileId = Contract.DEFAULT_PROFILE_ID, use24Hour = true,
        brightness = Contract.PrefsLimits.brightness.default, effectsEnabled = true, soundEnabled = true,
        brightRoom = false, curveRadius = Contract.PrefsLimits.curveRadius.default,
        glow = "Full", displayTexture = "Full", glass = "Full", motes = "Low",
    )
}
