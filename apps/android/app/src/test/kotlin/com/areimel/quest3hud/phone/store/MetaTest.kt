package com.areimel.quest3hud.phone.store

import com.areimel.quest3hud.link.server.PairedHeadset
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test

private class MapMeta : Meta {
    val values = HashMap<String, String>()
    override fun get(key: String) = values[key]
    override fun put(values: Map<String, String?>) {
        for ((key, value) in values) if (value == null) this.values.remove(key) else this.values[key] = value
    }
}

class MetaTest {
    private val meta = MapMeta()

    @Test
    fun theDeviceIdIsMadeOnce() {
        assertEquals(meta.deviceId(), meta.deviceId())
    }

    @Test
    fun switchAndOffsetStartOff() {
        assertFalse(meta.sharingOn)
        assertEquals(0L, meta.offsetMs)
        meta.offsetMs = -42
        assertEquals(-42L, meta.offsetMs)
    }

    @Test
    fun havingSyncedIsKeptAlsoWithoutThePairing() {
        assertFalse(MetaSyncHistory(meta).everSynced)
        MetaSyncHistory(meta).everSynced = true
        MetaPairingStore(meta).clear()
        assertTrue(MetaSyncHistory(meta).everSynced)
    }

    @Test
    fun theUnreadIdsAreKept() {
        assertEquals(emptySet<String>(), MetaSyncHistory(meta).unreadIds)
        MetaSyncHistory(meta).unreadIds = setOf("timer", "notes/to-do")
        assertEquals(setOf("timer", "notes/to-do"), MetaSyncHistory(meta).unreadIds)
        MetaSyncHistory(meta).unreadIds = emptySet()
        assertEquals(emptyMap<String, String>(), meta.values)
    }

    @Test
    fun thePairingComesBackAndCanBeCleared() {
        val store = MetaPairingStore(meta)
        assertNull(store.load())
        val secret = byteArrayOf(0, 1, -1, 127)
        store.save(PairedHeadset("hs_0000000000000000", "Quest", secret, 5))
        val loaded = store.load()!!
        assertEquals("Quest", loaded.name)
        assertArrayEquals(secret, loaded.secret)
        assertEquals(5L, loaded.lastSyncMs)
        store.save(PairedHeadset("hs_0000000000000000", "Quest", secret, null))
        assertNull(store.load()!!.lastSyncMs)
        store.clear()
        assertNull(store.load())
        assertEquals(emptyMap<String, String>(), meta.values)
    }
}
