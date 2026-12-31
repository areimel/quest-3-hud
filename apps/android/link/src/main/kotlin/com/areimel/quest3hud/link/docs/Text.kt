package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.contract.Contract
import java.util.Locale

/** The text rules of protocol 5.2, as `packages/schema/src/text.ts`. Lengths are UTF-16 units. */
object Text {
    /** C# white space; Kotlin's `isWhitespace` differs. */
    private fun isSpace(c: Char): Boolean = when (c.code) {
        in 0x09..0x0D, 0x20, 0x85, 0xA0, 0x1680, in 0x2000..0x200A,
        0x2028, 0x2029, 0x202F, 0x205F, 0x3000,
        -> true
        else -> false
    }

    /** The breaks of the Joined rule; a note line or list name may hold none. */
    internal const val LINE_BREAKS = "\r\n\u0085\u2028\u2029"
    private val lineBreak = LINE_BREAKS.toCharArray()

    fun trim(s: String): String = s.trim(::isSpace)

    /** At the limit, one unit earlier if that would split a surrogate pair; then trim the end. */
    fun truncate(s: String, max: Int): String {
        if (s.length <= max) return s
        if (max <= 0) return ""
        val end = if (s[max - 1].isHighSurrogate()) max - 1 else max
        return s.substring(0, end).trimEnd(::isSpace)
    }

    fun joined(s: String, max: Int): String =
        truncate(s.split(*lineBreak).map(::trim).filter { it.isNotEmpty() }.joinToString(" "), max)

    fun flat(s: String, max: Int): String = truncate(trim(s.replace('\r', ' ').replace('\n', ' ')), max)

    private inline fun perCodePoint(s: String, change: (String) -> String): String {
        val out = StringBuilder(s.length)
        var i = 0
        while (i < s.length) {
            val size = Character.charCount(s.codePointAt(i))
            out.append(change(s.substring(i, i + size)))
            i += size
        }
        return out.toString()
    }

    /** `ToLowerInvariant()`: no context rule, and U+0130 stays one character. */
    internal fun lowerInvariant(s: String): String =
        perCodePoint(s) { if (it == "\u0130") "i" else it.lowercase(Locale.ROOT) }

    /** The key under which `OrdinalIgnoreCase` treats two strings as equal. */
    fun foldCase(s: String): String = perCodePoint(s) {
        val upper = it.uppercase(Locale.ROOT)
        if (upper.length == it.length) upper else it
    }

    fun sameIgnoringCase(a: String, b: String): Boolean = foldCase(a) == foldCase(b)

    private val outsideSlug = Regex("[^a-z0-9]+")

    /** The id for a new note list, given the ids of the live lists (contract `noteListIds`). */
    fun noteListId(name: String, taken: Collection<String>): String {
        val stem = lowerInvariant(name)
            .replace(outsideSlug, "-")
            .removePrefix("-")
            .take(Contract.NOTE_LIST_SLUG_MAX_LENGTH)
            .trimEnd('-')
            .ifEmpty { Contract.NOTE_LIST_FALLBACK_ID }
        val used = taken.mapTo(HashSet(), ::foldCase)
        var candidate = stem
        var n = 2
        while (foldCase(candidate) in used) candidate = "$stem-${n++}"
        return candidate
    }
}
