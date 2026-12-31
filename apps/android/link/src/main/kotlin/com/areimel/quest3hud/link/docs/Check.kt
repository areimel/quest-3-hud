// Strict validation of an arriving body. A wrong value throws at once; an over-long one is only
// remembered, since `invalid` is reported in preference to `limit` (protocol 7.5).
package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.contract.BadField
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.flag
import com.areimel.quest3hud.link.contract.items
import com.areimel.quest3hud.link.contract.number
import com.areimel.quest3hud.link.contract.obj
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.textOrNull
import com.areimel.quest3hud.link.contract.whole
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject

private const val UNUSABLE = "missing, wrong type or out of range"

/** Reads the fields of [json]; [path] is its place in the body, "" at the top. Messages never quote content. */
internal class Check(
    private val json: JsonObject,
    private val path: String = "",
    private val limits: MutableList<String> = mutableListOf(),
) {
    /** The first over-long value, as "path: rule". */
    val overLimit: String? get() = limits.firstOrNull()

    private fun at(key: String) = if (path.isEmpty()) key else "$path.$key"

    fun invalid(key: String, why: String = UNUSABLE): Nothing = throw BadField(at(key), why)

    private fun limit(key: String, why: String) {
        limits.add("${at(key)}: $why")
    }

    private fun <T> field(key: String, read: JsonObject.() -> T): T = try {
        json.read()
    } catch (e: BadField) {
        invalid(key)
    }

    fun flag(key: String): Boolean = field(key) { flag(key) }

    fun number(key: String, min: Double, max: Double): Double =
        field(key) { number(key) }.also { if (it < min || it > max) invalid(key) }

    fun number(key: String, range: Contract.Range): Double = number(key, range.min, range.max)

    fun whole(key: String, min: Long, max: Long = MAX_SAFE): Long =
        field(key) { whole(key) }.also { if (it < min || it > max) invalid(key) }

    fun text(key: String, max: Int, min: Int = 0): String {
        val value = field(key) { text(key) }
        if (value.length < min) invalid(key)
        if (value.length > max) limit(key, "longer than $max")
        return value
    }

    /** Text that may hold none of [breaks]. */
    fun line(key: String, max: Int, breaks: String = "\r\n"): String =
        text(key, max).also { value -> if (value.any { it in breaks }) invalid(key, "holds a line break") }

    fun choice(key: String, values: List<String>): String =
        field(key) { text(key) }.also { if (it !in values) invalid(key) }

    fun choiceOr(key: String, values: List<String>, fallback: String): String =
        if (field(key) { textOrNull(key) } == null) fallback else choice(key, values)

    fun safeId(key: String): String =
        field(key) { text(key) }.also { if (!Ids.isSafe(it)) invalid(key, "not a usable id") }

    fun obj(key: String): Check = Check(field(key) { obj(key) }, at(key), limits)

    fun <T> objects(key: String, max: Int, min: Int = 0, read: Check.() -> T): List<T> {
        val array: JsonArray = field(key) { items(key) }
        if (array.size < min) invalid(key)
        if (array.size > max) limit(key, "more than $max")
        return array.mapIndexed { index, item ->
            val where = "${at(key)}.$index"
            Check(item as? JsonObject ?: throw BadField(where, UNUSABLE), where, limits).read()
        }
    }

    /** A map of text to text. Its keys are content, so every message stops at [key]. */
    fun options(key: String): Map<String, String> {
        val source = field(key) { obj(key) }
        val result = LinkedHashMap<String, String>()
        for (name in source.keys) {
            val value = try {
                source.textOrNull(name) ?: continue
            } catch (e: BadField) {
                invalid(key)
            }
            if (name.isEmpty()) invalid(key, "an option key is empty")
            if (name.length > Contract.OPTION_KEY_MAX_LENGTH) limit(key, "longer than ${Contract.OPTION_KEY_MAX_LENGTH}")
            if (value.length > Contract.OPTION_VALUE_MAX_LENGTH) {
                limit(key, "longer than ${Contract.OPTION_VALUE_MAX_LENGTH}")
            }
            result[name] = value
        }
        if (result.size > Contract.PLACEMENT_MAX_OPTIONS) limit(key, "more than ${Contract.PLACEMENT_MAX_OPTIONS}")
        return result
    }

    fun has(key: String): Boolean = json[key].let { it != null && it !is JsonNull }

    companion object {
        const val MAX_SAFE = 9007199254740991L
    }
}
