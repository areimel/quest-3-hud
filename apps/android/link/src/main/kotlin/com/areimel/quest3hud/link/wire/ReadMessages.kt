// Reads one message of protocol 9 from its JSON object. Every check that fails throws BadField; LinkCodec
// turns that into bad-message, or into Ignored for an invalid sensors.sub.
package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.contract.BadField
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.flagOrNull
import com.areimel.quest3hud.link.contract.items
import com.areimel.quest3hud.link.contract.obj
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.textOrNull
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.store.Revision
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject

internal object ReadMessages {
    /** `type` is known and this phone reads it. */
    fun read(type: String, json: JsonObject): LinkMessage = when (type) {
        "hello" -> readHello(json)
        "challenge" -> readChallenge(json)
        "auth" -> Auth(WireChecks.proof(json, "proof"))
        "welcome" -> readWelcome(json)
        "ping" -> Ping(WireChecks.timeMs(json, "sentMs"), WireChecks.timeMsOrNull(json, "linkMs"))
        "pong" -> Pong(WireChecks.timeMs(json, "sentMs"), WireChecks.timeMs(json, "pcMs"))
        "sync.manifest" -> readManifest(json)
        "sync.docs" -> readDocs(json)
        "sync.done" -> SyncDone(WireChecks.intAtLeast(json, "count", 0))
        "sync.reject" -> readReject(json)
        "sync.ack" -> SyncAck(WireChecks.intAtLeast(json, "seq", 1))
        "unpair" -> Unpair
        "error" -> readError(json)
        "sensors.sub" -> readSub(json)
        else -> throw BadField("type", "not read by this phone")
    }

    private fun readHello(json: JsonObject) = Hello(
        protocolMin = WireChecks.intAtLeast(json, "protocolMin", 1),
        protocolMax = WireChecks.intAtLeast(json, "protocolMax", 1),
        mode = WireChecks.oneOf(json, "mode", Contract.handshakeModes),
        deviceId = WireChecks.deviceId(json, "deviceId", "hs"),
        deviceName = WireChecks.displayName(json, "deviceName"),
        appVersion = WireChecks.displayName(json, "appVersion"),
        nonce = WireChecks.nonce(json, "nonce"),
    )

    /** `kind` absent or null means "pc"; the id must be of that kind. */
    private fun readChallenge(json: JsonObject): Challenge {
        val prefix = when (json.textOrNull("kind") ?: "pc") {
            "pc" -> "pc"
            "phone" -> "ph"
            else -> throw BadField("kind", "not a peer kind")
        }
        return Challenge(
            protocol = WireChecks.intAtLeast(json, "protocol", 1),
            pcId = WireChecks.deviceId(json, "pcId", prefix),
            pcName = json.text("pcName"),
            nonce = WireChecks.nonce(json, "nonce"),
            codeSalt = json.textOrNull("codeSalt")?.let { WireChecks.codeSalt(it, "codeSalt") },
        )
    }

    /** `docKinds` is optional; its entries must be text, and are not kept (protocol 12.2). */
    private fun readWelcome(json: JsonObject): Welcome {
        if (json.isPresent("docKinds")) {
            json.items("docKinds").forEach { if (it.textValue() == null) throw BadField("docKinds", "not text") }
        }
        val addresses = json.items("addresses").map { element ->
            WireChecks.ipv4Address(element.textValue() ?: throw BadField("addresses", "not text"), "addresses")
        }
        if (addresses.isEmpty() || addresses.size > Contract.MAX_PC_ADDRESSES) throw BadField("addresses", "1 to 4")
        val port = WireChecks.intAtLeast(json, "port", 1)
        if (port > 65535) throw BadField("port", "out of range")
        return Welcome(
            proof = WireChecks.proof(json, "proof"),
            addresses = addresses,
            port = port,
            appVersion = json.text("appVersion"),
        )
    }

    /** Entries are `id -> revision`; tombstones are listed like the rest (protocol 9, 7). */
    private fun readManifest(json: JsonObject): SyncManifest {
        val docs = LinkedHashMap<String, Revision>()
        for ((id, value) in json.obj("docs")) docs[id] = WireChecks.revision(value, "docs")
        return SyncManifest(docs)
    }

    private fun readDocs(json: JsonObject): SyncDocs {
        val seq = WireChecks.intAtLeast(json, "seq", 1)
        val items = json.items("docs")
        if (items.size > Contract.MAX_DOCUMENTS_PER_MESSAGE) throw BadField("docs", "more than 50")
        val docs = items.map(::readDoc)
        if (docs.map { Text.foldCase(it.id) }.toSet().size != docs.size) throw BadField("docs", "repeated id")
        return SyncDocs(seq, docs)
    }

    /** Exactly one of a body that is not null, or `deleted: true`. The body is checked later (5.4). */
    private fun readDoc(element: JsonElement): WireDoc {
        val doc = element as? JsonObject ?: throw BadField("docs", "not an object")
        val body = doc["body"]?.takeUnless { it is JsonNull }
        val deleted = doc.flagOrNull("deleted") ?: false
        if ((body != null) == deleted) throw BadField("docs", "needs exactly one of body or deleted")
        return WireDoc(
            id = doc.text("id"),
            rev = WireChecks.revision(doc["rev"], "rev"),
            body = body,
            deleted = deleted,
        )
    }

    private fun readReject(json: JsonObject): SyncReject = SyncReject(
        seq = WireChecks.intAtLeast(json, "seq", 1),
        docs = json.items("docs").map { element ->
            val doc = element as? JsonObject ?: throw BadField("docs", "not an object")
            val message = doc.text("message")
            if (message.length > Contract.MAX_REJECT_MESSAGE_LENGTH) throw BadField("message", "too long")
            RejectedDoc(
                id = doc.text("id"),
                rev = WireChecks.revision(doc["rev"], "rev"),
                code = WireChecks.oneOf(doc, "code", Contract.rejectCodes),
                message = message,
            )
        },
    )

    private fun readError(json: JsonObject): LinkError = LinkError(
        code = WireChecks.oneOf(json, "code", Contract.errorCodes),
        message = json.text("message"),
        attemptsLeft = WireChecks.intAtLeastOrNull(json, "attemptsLeft", 0),
        protocolMin = WireChecks.intAtLeastOrNull(json, "protocolMin", 1),
        protocolMax = WireChecks.intAtLeastOrNull(json, "protocolMax", 1),
    )

    /**
     * `groups` is a list of text; unknown and repeated names are dropped. An invalid message throws, and
     * LinkCodec then ignores it (protocol 12.5).
     */
    private fun readSub(json: JsonObject): SensorsSub {
        val names = json.items("groups").map { it.textValue() ?: throw BadField("groups", "not text") }
        val rate = json.textOrNull("locationRate")
        if (rate != null && rate !in Contract.locationRates) throw BadField("locationRate", "not a known rate")
        val groups = names.mapNotNull { name -> SensorGroup.entries.firstOrNull { it.wire == name } }.toSet()
        return SensorsSub(groups, live = rate != "slow")
    }
}
