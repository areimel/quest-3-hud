package com.areimel.quest3hud.phone.ui.timer

import com.areimel.quest3hud.link.actions.TimerView
import com.areimel.quest3hud.link.docs.Defaults
import com.areimel.quest3hud.phone.ui.HolderFixture
import kotlinx.coroutines.flow.first
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNotNull
import org.junit.Test

class TimerHolderTest {
    private val fixture = HolderFixture()
    private val holder = TimerHolder(fixture.documents, fixture.actions, fixture.scope)

    private fun view(mode: String, phase: String = "Work") =
        TimerView.of(Defaults.timer().copy(mode = mode, phase = phase), fixture.now)

    @Test
    fun textForEachModeAndPhase() {
        assertEquals("Countdown" to "05:00", view("Countdown").let { it.caption to it.time })
        assertEquals("Stopwatch" to "00:00", view("Stopwatch").let { it.caption to it.time })
        assertEquals("Pomodoro, work" to "25:00", view("Pomodoro").let { it.caption to it.time })
        assertEquals("Pomodoro, break" to "05:00", view("Pomodoro", "Break").let { it.caption to it.time })
    }

    @Test
    fun lengthIsChosenOnlyForAnUntouchedCountdown() {
        assertEquals(LengthChoice.OPEN, lengthChoice(view("Countdown")))
        assertEquals(LengthChoice.HIDDEN, lengthChoice(view("Stopwatch")))
        assertEquals(LengthChoice.HIDDEN, lengthChoice(view("Pomodoro")))
        val running = Defaults.timer().copy(running = true, anchorUtcMs = fixture.now)
        assertEquals(LengthChoice.LOCKED, lengthChoice(TimerView.of(running, fixture.now)))
    }

    @Test
    fun startsAndShowsAnEndedCountdownWithoutWriting() = fixture.run {
        with(fixture) {
            holder.setTypedLength("10s").join()
            holder.startOrPause(running = false).join()
            val started = holder.state.await { it.running }
            val saved = documents.row("timer")?.rev

            now += 20_000
            assertNotNull(TimerView.of(started, now).alert)
            assertEquals(saved, documents.row("timer")?.rev)

            holder.dismiss().join()
            holder.state.await { !it.alertPending && !it.running }
        }
    }

    @Test
    fun aBadLengthShowsItsSentence() = fixture.run {
        holder.setTypedLength("soon").join()
        assertNotNull(holder.messages.first().text)
    }

    @Test
    fun aFailedWriteSaysSoInsteadOfThrowing() = fixture.run {
        fixture.full = true
        holder.setMode("Stopwatch").join()
        assertEquals("Could not save.", holder.messages.first().text)
    }
}
