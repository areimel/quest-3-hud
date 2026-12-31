package com.areimel.quest3hud.phone.ui

import com.areimel.quest3hud.link.actions.PhoneActions
import com.areimel.quest3hud.link.actions.Place
import com.areimel.quest3hud.link.actions.PlaceSearch
import com.areimel.quest3hud.link.store.DocRow
import com.areimel.quest3hud.link.store.DocStore
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.MemoryDocStore
import com.areimel.quest3hud.link.store.Refused
import com.areimel.quest3hud.link.sync.LinkClock
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.cancel
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.first
import kotlinx.coroutines.runBlocking
import kotlinx.coroutines.withTimeout

/** Real documents and actions in memory, with a clock the test moves. */
class HolderFixture {
    var now = 1_700_000_000_000L
    var places: List<Place> = emptyList()
    var offline = false

    /** Every write throws, as with full storage. */
    var full = false

    /** Runs before each write; a test can hold the disk thread here. */
    var beforeWrite: () -> Unit = {}
    private val store = object : DocStore {
        private val memory = MemoryDocStore()
        override fun <T> transaction(block: () -> T) = memory.transaction(block)
        override fun read(id: String) = memory.read(id)
        override fun readAll() = memory.readAll()
        override fun write(row: DocRow) {
            beforeWrite()
            if (full) throw IllegalStateException("full")
            memory.write(row)
        }
        override fun delete(ids: Collection<String>) = memory.delete(ids)
    }
    val documents = Documents(store, "ph_0000000000000001") { now }.also { it.seed() }
    val actions = PhoneActions(
        documents,
        LinkClock({ now }),
        object : PlaceSearch {
            override suspend fun search(query: String): List<Place> =
                if (offline) throw Refused("Could not reach the place search.") else places
        },
    )
    val scope = CoroutineScope(Job() + Dispatchers.Unconfined)

    fun run(block: suspend () -> Unit) = runBlocking {
        try {
            withTimeout(10_000) { block() }
        } finally {
            scope.cancel()
        }
    }

    /** Collects until the state satisfies `ready`. */
    suspend fun <T : Any> StateFlow<T?>.await(ready: (T) -> Boolean = { true }): T =
        first { it != null && ready(it) }!!
}
