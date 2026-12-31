// Lines have no ids, and the headset may move, tick or remove them while the owner is looking. A screen
// therefore names a line by what the owner saw.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.store.Refused

const val LINE_GONE = "That line changed or was removed."
const val LINE_AMBIGUOUS = "The list changed, and more than one line could be that one."

/** The same line, ticked or not. */
private fun NoteLine.readsAs(other: NoteLine) = text == other.text && isCheckbox == other.isCheckbox

/** `index` is where it was, only a hint; `twins` is how many lines then read like it, itself included. */
data class SeenLine(val index: Int, val line: NoteLine, val twins: Int) {
    override fun toString() = "SeenLine($index)"

    /** Where the line is now; refuses rather than guess. */
    internal fun positionIn(lines: List<NoteLine>): Int {
        val alike = lines.indices.filter { lines[it].readsAs(line) }
        val same = alike.filter { lines[it].done == line.done }
        return when {
            index in same -> index
            // Ticked where it was.
            index in alike && same.isEmpty() -> index
            alike.isEmpty() -> throw Refused(LINE_GONE)
            // It left its place: with twins, then or now, no way to tell which one it is.
            twins > 1 -> throw Refused(LINE_AMBIGUOUS)
            alike.size == 1 -> alike[0]
            index !in alike && same.size == 1 -> same[0]
            else -> throw Refused(LINE_AMBIGUOUS)
        }
    }

    companion object {
        fun of(lines: List<NoteLine>, index: Int): SeenLine =
            SeenLine(index, lines[index], lines.count { it.readsAs(lines[index]) })
    }
}

/** What a screen does to a seen line. */
sealed interface LineChange {
    data class Rewrite(val text: String) : LineChange {
        override fun toString() = "Rewrite"
    }

    data class Tick(val done: Boolean) : LineChange
    data object Remove : LineChange
}

/** Where the line was found, and what it read before the change. */
data class LineAt(val index: Int, val line: NoteLine)
