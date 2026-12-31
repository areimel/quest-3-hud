package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.RepoFiles
import com.areimel.quest3hud.link.contract.items
import com.areimel.quest3hud.link.contract.text
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.jsonObject

/** Reading of `vectors/handshake.json`. */
object Vectors {
    private val file by lazy { RepoFiles.vectors("handshake") }

    fun cases(key: String): List<JsonObject> = file.items(key).map { it.jsonObject }

    fun hex(text: String): ByteArray = ByteArray(text.length / 2) { text.substring(it * 2, it * 2 + 2).toInt(16).toByte() }

    fun hex(bytes: ByteArray): String = bytes.joinToString("") { "%02x".format(it.toInt() and 0xff) }

    /** A `{hex, base64url}` pair of a case's input. */
    fun bytes(input: JsonObject, key: String): ByteArray = hex(input.getValue(key).jsonObject.text("hex"))
}
