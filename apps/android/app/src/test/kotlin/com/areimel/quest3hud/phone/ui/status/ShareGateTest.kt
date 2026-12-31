package com.areimel.quest3hud.phone.ui.status

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class ShareGateTest {
    private val gate = ShareGate()
    private var marked = 0
    private var ran = 0

    private fun run(granted: Boolean = false, asked: Boolean = false) =
        gate.run(granted, asked, markAsked = { marked++ }) { ran++ }

    @Test
    fun theActionWaitsForTheAnswerAndRunsOnce() {
        run()
        assertTrue(gate.explaining.value)
        gate.explained()
        assertEquals(0, ran)
        gate.answered()
        gate.answered()
        assertEquals(1, ran)
    }

    @Test
    fun aQuestionNeverAnsweredIsNotRecordedAsAsked() {
        run()
        assertEquals(0, marked)
        gate.answered()
        assertEquals(1, marked)
    }

    @Test
    fun runsAtOnceWhenHeldOrAlreadyAsked() {
        run(granted = true)
        run(asked = true)
        assertEquals(2, ran)
        assertFalse(gate.explaining.value)
    }
}
