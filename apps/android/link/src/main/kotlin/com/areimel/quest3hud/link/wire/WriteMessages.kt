// Writes the messages of protocol 9 as JSON objects. Null fields are left out. The sensor messages are
// written by SensorCodec.
package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.store.Revision
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

internal object WriteMessages {
    fun toJson(message: LinkMessage): JsonObject = when (message) {
        is Hello -> typed(
            "hello",
            "protocolMin" to JsonPrimitive(message.protocolMin),
            "protocolMax" to JsonPrimitive(message.protocolMax),
            "mode" to JsonPrimitive(message.mode),
            "deviceId" to JsonPrimitive(message.deviceId),
            "deviceName" to JsonPrimitive(message.deviceName),
            "appVersion" to JsonPrimitive(message.appVersion),
            "nonce" to JsonPrimitive(message.nonce),
        )
        is Challenge -> typed(
            "challenge",
            "protocol" to JsonPrimitive(message.protocol),
            "pcId" to JsonPrimitive(message.pcId),
            "pcName" to JsonPrimitive(message.pcName),
            "nonce" to JsonPrimitive(message.nonce),
            "codeSalt" to message.codeSalt?.let({ JsonPrimitive(it) }),
            "kind" to JsonPrimitive("phone"),
        )
        is Auth -> typed("auth", "proof" to JsonPrimitive(message.proof))
        is Welcome -> typed(
            "welcome",
            "proof" to JsonPrimitive(message.proof),
            "addresses" to JsonArray(message.addresses.map({ JsonPrimitive(it) })),
            "port" to JsonPrimitive(message.port),
            "appVersion" to JsonPrimitive(message.appVersion),
            "docKinds" to JsonArray(Contract.phoneDocumentKinds.map({ JsonPrimitive(it) })),
        )
        is Ping -> typed(
            "ping",
            "sentMs" to JsonPrimitive(message.sentMs),
            "linkMs" to message.linkMs?.let({ JsonPrimitive(it) }),
        )
        is Pong -> typed(
            "pong",
            "sentMs" to JsonPrimitive(message.sentMs),
            "pcMs" to JsonPrimitive(message.pcMs),
        )
        is SyncManifest -> typed(
            "sync.manifest",
            "docs" to JsonObject(message.docs.mapValues { revisionJson(it.value) }),
        )
        is SyncDocs -> typed(
            "sync.docs",
            "seq" to JsonPrimitive(message.seq),
            "docs" to JsonArray(message.docs.map(::docJson)),
        )
        is SyncDone -> typed("sync.done", "count" to JsonPrimitive(message.count))
        is SyncReject -> typed(
            "sync.reject",
            "seq" to JsonPrimitive(message.seq),
            "docs" to JsonArray(message.docs.map(::rejectJson)),
        )
        is SyncAck -> typed("sync.ack", "seq" to JsonPrimitive(message.seq))
        Unpair -> typed("unpair")
        is LinkError -> typed(
            "error",
            "code" to JsonPrimitive(message.code),
            "message" to JsonPrimitive(message.message),
            "attemptsLeft" to message.attemptsLeft?.let({ JsonPrimitive(it) }),
            "protocolMin" to message.protocolMin?.let({ JsonPrimitive(it) }),
            "protocolMax" to message.protocolMax?.let({ JsonPrimitive(it) }),
        )
        is SensorsSub -> typed(
            "sensors.sub",
            "groups" to JsonArray(SensorGroup.entries.filter { it in message.groups }.map { JsonPrimitive(it.wire) }),
            "locationRate" to JsonPrimitive(if (message.live) "live" else "slow"),
        )
        is SensorsData -> SensorCodec.write(message)
        is SensorsAlign -> typed("sensors.align", "atMs" to JsonPrimitive(message.atMs))
    }

    private fun typed(type: String, vararg fields: Pair<String, JsonElement?>): JsonObject =
        fields("type" to JsonPrimitive(type), *fields)

    private fun fields(vararg pairs: Pair<String, JsonElement?>): JsonObject = JsonObject(
        buildMap { for ((key, value) in pairs) if (value != null) put(key, value) },
    )

    private fun revisionJson(rev: Revision): JsonObject =
        fields("t" to JsonPrimitive(rev.t), "d" to JsonPrimitive(rev.d))

    /** A deleted document has no body; a live one must have a body. */
    private fun docJson(doc: WireDoc): JsonObject {
        val body = if (doc.deleted) null else requireNotNull(doc.body) { "sync.docs entry without a body" }
        return fields(
            "id" to JsonPrimitive(doc.id),
            "rev" to revisionJson(doc.rev),
            "body" to body,
            "deleted" to if (doc.deleted) JsonPrimitive(true) else null,
        )
    }

    private fun rejectJson(doc: RejectedDoc): JsonObject = fields(
        "id" to JsonPrimitive(doc.id),
        "rev" to revisionJson(doc.rev),
        "code" to JsonPrimitive(doc.code),
        "message" to JsonPrimitive(doc.message),
    )
}
