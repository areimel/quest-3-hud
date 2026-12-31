package com.areimel.quest3hud.link.docs

import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject

sealed interface ParsedDoc {
    data class Ok(val body: DocBody) : ParsedDoc
    data class Rejected(val code: String, val message: String) : ParsedDoc
}

object DocumentCodec {
    fun parse(id: String, body: JsonElement?): ParsedDoc = TODO("android-4")
    fun clean(body: DocBody): DocBody = TODO("android-4")
    fun write(body: DocBody): JsonObject = TODO("android-4")
}
