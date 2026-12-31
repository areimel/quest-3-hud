package com.areimel.quest3hud.phone.ui.status

import com.areimel.quest3hud.link.wire.SensorGroup
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

@OptIn(ExperimentalCoroutinesApi::class)
class StatusViewModelTest {
    private val sharing = FakeSharing()
    private val sensors = FakeSensors()
    private val none = Permissions(false, false, false, false)

    @Test
    fun asksBeforeTurningASwitchOn() = runTest {
        val model = StatusViewModel(sharing, sensors, this)
        assertTrue(model.toggle(SensorGroup.STEPS, true, none))
        assertTrue(sensors.enabled.value.isEmpty())
        assertFalse(model.toggle(SensorGroup.HEADING, true, none))
        assertFalse(model.toggle(SensorGroup.STEPS, true, none.copy(steps = true)))
        assertEquals(setOf(SensorGroup.HEADING, SensorGroup.STEPS), sensors.enabled.value)
        assertFalse(model.toggle(SensorGroup.STEPS, false, none))
        assertEquals(setOf(SensorGroup.HEADING), sensors.enabled.value)
    }

    @Test
    fun tellsBothSidesAfterAnyAnswerAndRemembersARefusalForGood() = runTest {
        val model = StatusViewModel(sharing, sensors, this)
        model.answered(SensorGroup.STEPS, none, canAskAgain = false)
        assertEquals(setOf(SensorGroup.STEPS), model.blocked.value)
        assertEquals(1, sensors.permissionCalls)
        assertEquals(listOf("permissions"), sharing.calls)

        model.resumed(none.copy(steps = true))
        assertTrue(model.blocked.value.isEmpty())

        model.answered(SensorGroup.LOCATION, none.copy(coarseLocation = true), canAskAgain = true)
        assertEquals(setOf(SensorGroup.LOCATION), sensors.enabled.value)
    }

    @Test
    fun alignIsBusyUntilTheAnswerAndSendsOnce() = runTest {
        val model = StatusViewModel(sharing, sensors, this)
        model.align()
        model.align()
        runCurrent()
        assertEquals(AlignState.BUSY, model.align.value)
        sharing.aligned.complete(true)
        runCurrent()
        assertEquals(AlignState.SENT, model.align.value)
        assertEquals(listOf("align"), sharing.calls)
    }
}
