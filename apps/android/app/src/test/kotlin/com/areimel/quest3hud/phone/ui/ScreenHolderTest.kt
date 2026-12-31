package com.areimel.quest3hud.phone.ui

import kotlinx.coroutines.CoroutineExceptionHandler
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.flow.merge
import kotlinx.coroutines.flow.filterNotNull
import kotlinx.coroutines.flow.map
import org.junit.Assert.assertEquals
import org.junit.Test

class ScreenHolderTest {
    private val fixture = HolderFixture()

    @Test
    fun aFailedReadSaysSoAndTheNextVisitReadsAgain() = fixture.run {
        val escaped = kotlinx.coroutines.CompletableDeferred<Throwable>()
        // As a view model's scope: nothing above it catches.
        val scope = CoroutineScope(
            SupervisorJob() + Dispatchers.Unconfined + CoroutineExceptionHandler { _, e -> escaped.complete(e) },
        )
        var broken = true
        val holder = object : ScreenHolder(scope) {
            val state = fixture.documents.watch { if (broken) error("unreadable") else "read" }.held()
        }

        val first = merge(
            holder.state.filterNotNull(),
            holder.messages.map { it.text.orEmpty() },
            kotlinx.coroutines.flow.flow { emit("escaped: " + escaped.await().message) },
        ).first()
        assertEquals("Could not read.", first)

        broken = false
        assertEquals("read", holder.state.filterNotNull().first())
    }
}
