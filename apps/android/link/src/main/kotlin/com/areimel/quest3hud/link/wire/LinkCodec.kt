// Turns link text into messages and back (protocol 4.5, 9, 12.5). Refuses exactly what the protocol refuses.
package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.contract.BadField
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.parseJson
import com.areimel.quest3hud.link.contract.textOrNull
import kotlinx.serialization.json.JsonObject

object LinkCodec {
    /** Known types this phone never reads: the headset's pictures, and the sensor messages it sends back. */
    private val neverRead = setOf("pictures.want", "sensors.data", "sensors.align")

    /**
     * Reads one WebSocket text message. Over [maxBytes] is `too-large`; unreadable JSON, no text `type` and
     * a bad field are `bad-message`; an unknown or never-read type is ignored. An invalid `sensors.sub` is
     * ignored too, so the earlier subscription stands.
     */
    fun read(text: String, maxBytes: Int): Incoming {
        if (WireChecks.utf8Length(text) > maxBytes) return Incoming.Bad("too-large")
        val json = parseJson(text) as? JsonObject ?: return Incoming.Bad("bad-message")
        val type = typeOf(json) ?: return Incoming.Bad("bad-message")
        if (type !in Contract.messageTypes || type in neverRead) return Incoming.Ignored
        return try {
            Incoming.Message(ReadMessages.read(type, json))
        } catch (e: BadField) {
            if (type == "sensors.sub") Incoming.Ignored else Incoming.Bad("bad-message")
        }
    }

    /** Written JSON with null fields left out, at most 1 MiB. */
    fun write(message: LinkMessage): String {
        val text = WriteMessages.toJson(message).toString()
        if (WireChecks.utf8Length(text) > Contract.MAX_MESSAGE_BYTES) {
            throw IllegalArgumentException("${message::class.simpleName} is over 1 MiB")
        }
        return text
    }

    private fun typeOf(json: JsonObject): String? = try {
        json.textOrNull("type")
    } catch (e: BadField) {
        null
    }
}
