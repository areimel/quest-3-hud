package com.areimel.quest3hud.phone

import java.util.concurrent.Executor
import org.junit.Assert.assertEquals
import org.junit.Test

class TasksTest {
    @Test
    fun aFailedTaskReportsItsClassOnly() {
        val reported = mutableListOf<String>()
        Executor { it.run() }.guarded(reported::add) { throw IllegalStateException("data") }
        assertEquals(listOf("IllegalStateException"), reported)
    }
}
