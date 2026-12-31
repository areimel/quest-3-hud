package com.areimel.quest3hud.link.sync

/** Local changes waiting to be sent: the ids of each commit, kept together. Thread-safe. */
internal class ChangeQueue {
    private var groups = listOf<Set<String>>()

    @Synchronized
    fun add(ids: List<String>) {
        if (ids.isEmpty()) return
        // Commits that touch the same document have to travel together.
        val (shared, apart) = groups.partition { group -> ids.any { it in group } }
        groups = apart + listOf(shared.flatten().toSet() + ids)
    }

    /** Everything queued, as groups that share no id; the queue is then empty. */
    @Synchronized
    fun take(): List<Set<String>> = groups.also { groups = emptyList() }
}
