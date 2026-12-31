package com.areimel.quest3hud.phone.store

import com.areimel.quest3hud.link.docs.Ids
import com.areimel.quest3hud.link.server.PairedHeadset
import com.areimel.quest3hud.link.server.PairingStore
import com.areimel.quest3hud.link.store.SyncHistory
import java.util.Base64

/** The phone's own settings as text. Calls are synchronous and may come from any thread. */
interface Meta {
    fun get(key: String): String?

    /** All or nothing; a null value removes the key. */
    fun put(values: Map<String, String?>)
}

private const val DEVICE_ID = "device.id"
private const val SHARING = "sharing.on"
private const val OFFSET = "link.offsetMs"
private const val EVER_SYNCED = "sync.everDone"
private const val UNREAD_IDS = "sync.unreadIds"

private const val HEADSET_ID = "pairing.id"
private const val HEADSET_NAME = "pairing.name"
private const val HEADSET_SECRET = "pairing.secret"
private const val HEADSET_SYNC = "pairing.lastSyncMs"

/** Made on the first call, then always the same. */
fun Meta.deviceId(): String = get(DEVICE_ID) ?: Ids.newDeviceId().also { put(mapOf(DEVICE_ID to it)) }

var Meta.sharingOn: Boolean
    get() = get(SHARING) == "true"
    set(value) = put(mapOf(SHARING to value.toString()))

var Meta.offsetMs: Long
    get() = get(OFFSET)?.toLongOrNull() ?: 0
    set(value) = put(mapOf(OFFSET to value.toString()))

/** Outlives the pairing: forgetting a headset leaves it set. */
class MetaSyncHistory(private val meta: Meta) : SyncHistory {
    override var everSynced: Boolean
        get() = meta.get(EVER_SYNCED) == "true"
        set(value) = meta.put(mapOf(EVER_SYNCED to value.toString()))

    /** Document ids hold no commas. */
    override var unreadIds: Set<String>
        get() = meta.get(UNREAD_IDS)?.split(',')?.toSet().orEmpty()
        set(value) = meta.put(mapOf(UNREAD_IDS to value.joinToString(",").ifEmpty { null }))
}

/** The pairing, kept with the other settings. */
class MetaPairingStore(private val meta: Meta) : PairingStore {
    override fun load(): PairedHeadset? {
        val id = meta.get(HEADSET_ID) ?: return null
        val name = meta.get(HEADSET_NAME) ?: return null
        val secret = try {
            Base64.getDecoder().decode(meta.get(HEADSET_SECRET) ?: return null)
        } catch (e: IllegalArgumentException) {
            return null
        }
        return PairedHeadset(id, name, secret, meta.get(HEADSET_SYNC)?.toLongOrNull())
    }

    override fun save(headset: PairedHeadset) = meta.put(
        mapOf(
            HEADSET_ID to headset.deviceId,
            HEADSET_NAME to headset.name,
            HEADSET_SECRET to Base64.getEncoder().encodeToString(headset.secret),
            HEADSET_SYNC to headset.lastSyncMs?.toString(),
        ),
    )

    override fun clear() = meta.put(listOf(HEADSET_ID, HEADSET_NAME, HEADSET_SECRET, HEADSET_SYNC).associateWith { null })
}
