// Whether this phone has ever completed a sync with a headset (protocol 12).
package com.areimel.quest3hud.link.store

/** Kept across restarts, and not cleared when the pairing is forgotten. */
interface SyncHistory {
    var everSynced: Boolean
}

/** For tests and the test server. */
class MemorySyncHistory(override var everSynced: Boolean = false) : SyncHistory
