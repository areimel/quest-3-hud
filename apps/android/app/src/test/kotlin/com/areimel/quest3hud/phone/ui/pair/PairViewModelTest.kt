package com.areimel.quest3hud.phone.ui.pair

import com.areimel.quest3hud.phone.ui.status.FakeSharing
import kotlinx.coroutines.ExperimentalCoroutinesApi
import kotlinx.coroutines.test.runCurrent
import kotlinx.coroutines.test.runTest
import org.junit.Assert.assertEquals
import org.junit.Test

@OptIn(ExperimentalCoroutinesApi::class)
class PairViewModelTest {
    private val sharing = FakeSharing()

    @Test
    fun showingACodeTurnsSharingOnOnce() = runTest {
        val model = PairViewModel(sharing, this)
        model.showCode()
        model.showCode()
        assertEquals(PairWork(busy = true), model.work.value)
        runCurrent()
        // `start` would save the switch as on; `startPairing` turns sharing on by itself.
        assertEquals(listOf("pair"), sharing.calls)
        assertEquals(PairWork(), model.work.value)
    }

    @Test
    fun saysWhenNoCodeCouldBeMade() = runTest {
        sharing.pairingFails = true
        val model = PairViewModel(sharing, this)
        model.showCode()
        runCurrent()
        assertEquals(PairWork(failed = true), model.work.value)
    }

    @Test
    fun saysWhenForgettingCouldNotBeSaved() = runTest {
        sharing.forgetFails = true
        val model = PairViewModel(sharing, this)
        model.forget()
        runCurrent()
        assertEquals(PairWork(saveFailed = true), model.work.value)
    }
}
