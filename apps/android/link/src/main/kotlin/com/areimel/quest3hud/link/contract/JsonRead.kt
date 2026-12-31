// Strict readers over kotlinx's JsonElement tree. Absent and JSON null are the same.
// kotlinx accepts unquoted text such as {"a":foo} as a literal, so numbers and booleans are checked here.
package com.areimel.quest3hud.link.contract

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/** `why` never quotes content. */
class BadField(val path: String, val why: String) : Exception("$path: $why")

private val JSON_NUMBER = Regex("-?(0|[1-9][0-9]*)(\\.[0-9]+)?([eE][+-]?[0-9]+)?")
/** 2^53-1, the largest integer on the wire (protocol 1). */
const val MAX_SAFE_INTEGER = 9007199254740991L

/** The number, or null when it is quoted, unreadable or too large for a double. */
private fun JsonPrimitive.strictNumber(): Double? =
    if (isString || !JSON_NUMBER.matches(content)) null else content.toDouble().takeIf { it.isFinite() }

private fun JsonPrimitive.strictFlag(): Boolean? = when {
    isString -> null
    content == "true" -> true
    content == "false" -> false
    else -> null
}

private fun <T : Any> JsonObject.read(key: String, why: String, convert: (JsonElement) -> T?): T? {
    val value = this[key]
    if (value == null || value is JsonNull) return null
    return convert(value) ?: throw BadField(key, why)
}

private fun <T : Any> T?.required(key: String): T = this ?: throw BadField(key, "missing")

fun JsonObject.textOrNull(key: String): String? =
    read(key, "not text") { value -> (value as? JsonPrimitive)?.takeIf { it.isString }?.content }

fun JsonObject.text(key: String): String = textOrNull(key).required(key)

fun JsonObject.numberOrNull(key: String): Double? =
    read(key, "not a number") { (it as? JsonPrimitive)?.strictNumber() }

fun JsonObject.number(key: String): Double = numberOrNull(key).required(key)

/** 1 and 1.0 pass; 1.5 and anything beyond ±(2^53-1) do not. */
fun JsonObject.wholeOrNull(key: String): Long? = read(key, "not a whole number") { value ->
    (value as? JsonPrimitive)?.strictNumber()
        ?.takeIf { it >= -MAX_SAFE_INTEGER && it <= MAX_SAFE_INTEGER && it % 1.0 == 0.0 }
        ?.toLong()
}

fun JsonObject.whole(key: String): Long = wholeOrNull(key).required(key)

fun JsonObject.flagOrNull(key: String): Boolean? =
    read(key, "not true or false") { (it as? JsonPrimitive)?.strictFlag() }

fun JsonObject.flag(key: String): Boolean = flagOrNull(key).required(key)

fun JsonObject.objOrNull(key: String): JsonObject? = read(key, "not an object") { it as? JsonObject }

fun JsonObject.obj(key: String): JsonObject = objOrNull(key).required(key)

fun JsonObject.items(key: String): JsonArray = read(key, "not a list") { it as? JsonArray }.required(key)

/** Null when the text is not JSON, unquoted words and very deep nesting included. */
fun parseJson(text: String): JsonElement? = try {
    Json.parseToJsonElement(text).takeIf(::onlyJsonLiterals)
} catch (e: IllegalArgumentException) { // SerializationException is one
    null
} catch (e: StackOverflowError) {
    null
}

private fun onlyJsonLiterals(root: JsonElement): Boolean {
    val pending = ArrayDeque(listOf(root))
    while (pending.isNotEmpty()) {
        when (val element = pending.removeLast()) {
            is JsonObject -> pending.addAll(element.values)
            is JsonArray -> pending.addAll(element)
            is JsonNull -> Unit
            is JsonPrimitive ->
                if (!element.isString && element.strictFlag() == null && !JSON_NUMBER.matches(element.content)) return false
        }
    }
    return true
}
