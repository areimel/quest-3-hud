// Whether this phone has ever completed a sync with a headset (protocol 12).
package com.areimel.quest3hud.link.store

/** Kept across restarts, and not cleared when the pairing is forgotten. */
interface SyncHistory {
    var everSynced: Boolean

    /**
     * Ids the headset has a version of that this phone could not take, while it had no right to
     * replace it: before the first sync, or over content it never edited (12.1).
     */
    var unreadIds: Set<String>
}

/** For tests and the test server. */
class MemorySyncHistory(override var everSynced: Boolean = false) : SyncHistory {
    override var unreadIds: Set<String> = emptySet()
}
