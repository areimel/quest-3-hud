package com.areimel.quest3hud.phone.sensors

import java.time.LocalDateTime
import java.time.ZoneId
import org.junit.Assert.assertEquals
import org.junit.Test

class StepDayTest {
    private val zone = ZoneId.of("Europe/Berlin")
    private var time = at(10, 12)
    private var saved: StepState? = null
    private val store = object : StepStore {
        override fun load() = saved
        override fun save(state: StepState) {
            saved = state
        }
    }

    private fun at(day: Int, hour: Int) = LocalDateTime.of(2026, 3, day, hour, 0).atZone(zone).toInstant().toEpochMilli()

    private fun day() = StepDay(store, { time }, { zone })

    private fun StepDay.assertToday(count: Long, sinceMs: Long) {
        val reading = reading()!!
        assertEquals(count, reading.today)
        assertEquals(sinceMs, reading.sinceMs)
    }

    @Test
    fun countsFromTheFirstTotal() {
        val steps = day().apply { start() }
        steps.add(5000)
        steps.add(5040)
        steps.assertToday(40, at(10, 12))
    }

    @Test
    fun startsAgainAtLocalMidnight() {
        val steps = day().apply { start() }
        steps.add(100)
        steps.add(300)
        time = at(11, 1)
        steps.assertToday(0, at(11, 0))
        steps.add(325)
        steps.assertToday(25, at(11, 0))
    }

    @Test
    fun aRestartOfThePhoneKeepsTheCount() {
        day().apply { start() }.run {
            add(9000)
            add(9100)
        }
        time = at(10, 15)
        val steps = day().apply { start() }
        steps.add(20)
        steps.add(50)
        steps.assertToday(130, at(10, 12))
    }

    @Test
    fun aTotalThatGoesDownAddsNothing() {
        val steps = day().apply { start() }
        steps.add(500)
        steps.add(10)
        steps.add(15)
        steps.assertToday(5, at(10, 12))
    }

    @Test
    fun stepsWhileNotSharingAreNotCounted() {
        val steps = day().apply { start() }
        steps.add(100)
        steps.add(110)
        steps.stop()
        steps.add(400)
        steps.start()
        steps.add(600)
        steps.add(601)
        steps.assertToday(11, at(10, 12))
    }

    @Test
    fun sharingAgainOnALaterDayBeginsThen() {
        day().apply { start() }.add(100)
        time = at(12, 9)
        val steps = day().apply { start() }
        steps.add(900)
        steps.assertToday(0, at(12, 9))
    }

    @Test
    fun aCounterThatDidNotRegisterGivesNoReading() {
        assertEquals(null, day().apply { start(registered = false) }.reading())
    }

    @Test
    fun aDateThatStepsBackOneDayKeepsTheCount() {
        val steps = day().apply { start() }
        steps.add(100)
        steps.add(150)
        time = at(9, 23) // flown west, or the clock was put back past midnight
        steps.assertToday(50, at(10, 12))
    }

    @Test
    fun aDateFarBackStartsAgain() {
        time = at(20, 12)
        val steps = day().apply { start() }
        steps.add(100)
        steps.add(150)
        time = at(10, 12) // the clock had been wrong
        steps.assertToday(0, at(10, 0))
    }
}
