// The messages of protocol section 9 and 12. Those that carry a secret or content hide it from toString.
package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.store.Revision
import kotlinx.serialization.json.JsonElement

sealed interface LinkMessage

data class Hello(
    val protocolMin: Int, val protocolMax: Int, val mode: String, val deviceId: String,
    val deviceName: String, val appVersion: String, val nonce: String,
) : LinkMessage

/** Written with `kind: "phone"`. */
data class Challenge(val protocol: Int, val pcId: String, val pcName: String, val nonce: String, val codeSalt: String?) : LinkMessage {
    override fun toString() = "Challenge($pcId)"
}

data class Auth(val proof: String) : LinkMessage {
    override fun toString() = "Auth"
}

/** Written with `docKinds`. */
data class Welcome(val proof: String, val addresses: List<String>, val port: Int, val appVersion: String) : LinkMessage {
    override fun toString() = "Welcome"
}

data class Ping(val sentMs: Long, val linkMs: Long?) : LinkMessage
data class Pong(val sentMs: Long, val pcMs: Long) : LinkMessage
data class SyncManifest(val docs: Map<String, Revision>) : LinkMessage

data class WireDoc(val id: String, val rev: Revision, val body: JsonElement?, val deleted: Boolean) {
    override fun toString() = "WireDoc($id)"
}

data class SyncDocs(val seq: Int, val docs: List<WireDoc>) : LinkMessage
data class SyncDone(val count: Int) : LinkMessage
data class RejectedDoc(val id: String, val rev: Revision, val code: String, val message: String)
data class SyncReject(val seq: Int, val docs: List<RejectedDoc>) : LinkMessage
data class SyncAck(val seq: Int) : LinkMessage
data object Unpair : LinkMessage

data class LinkError(
    val code: String, val message: String, val attemptsLeft: Int? = null,
    val protocolMin: Int? = null, val protocolMax: Int? = null,
) : LinkMessage

data class SensorsSub(val groups: Set<SensorGroup>, val live: Boolean) : LinkMessage

/** Not a data class: no toString of a location. */
class SensorsData(val atMs: Long, val snapshot: SensorSnapshot) : LinkMessage

data class SensorsAlign(val atMs: Long) : LinkMessage

sealed interface Incoming {
    data class Message(val message: LinkMessage) : Incoming
    data object Ignored : Incoming
    data class Bad(val code: String) : Incoming
}
