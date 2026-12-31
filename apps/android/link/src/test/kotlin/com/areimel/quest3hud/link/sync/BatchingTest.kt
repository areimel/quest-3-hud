package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.store.Revision
import com.areimel.quest3hud.link.wire.WireDoc
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Test

class BatchingTest {
    private fun doc(id: String, size: Int = 1) =
        WireDoc(id, Revision(1, "ph_0000000000000001"), JsonPrimitive("x".repeat(size)), false)

    @Test
    fun keepsGroupsTogetherWithinTheLimits() {
        val singles = List(49) { listOf(doc("notes/a$it")) }
        val pair = listOf(doc("notes/p"), doc("profile/p"))
        assertEquals(listOf(49, 2), toBatches(singles + listOf(pair)).map { it.size })
        val big = List(5) { listOf(doc("notes/b$it", 60_000)) }
        assertEquals(listOf(4, 1), toBatches(big).map { it.size })
    }

    @Test
    fun neverNamesADocumentTwiceInOneMessage() {
        val groups = listOf(listOf(doc("notes/a")), listOf(doc("notes/A")))
        assertEquals(listOf(1, 1), toBatches(groups).map { it.size })
    }

    @Test
    fun mergesCommitsThatShareADocument() {
        val queue = ChangeQueue()
        queue.add(listOf("a", "b"))
        queue.add(listOf("c"))
        queue.add(listOf("b", "d"))
        assertEquals(listOf(setOf("c"), setOf("a", "b", "d")), queue.take())
        assertEquals(emptyList<Set<String>>(), queue.take())
    }
}
