// What the owner has open or is typing on the notes screens, and how it survives process death.
package com.areimel.quest3hud.phone.ui.notes

import com.areimel.quest3hud.link.actions.SeenLine
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.phone.ui.SavedValues

/**
 * The line in the edit dialog, as it was seen when the dialog opened, and what has been typed since.
 * `lost` once the line can no longer be found. `session` tells one opening of the dialog from the next.
 */
data class LineEdit(
    val listId: String,
    val seen: SeenLine,
    val text: String,
    val session: Int,
    val problem: String? = null,
    val saving: Boolean = false,
    val lost: Boolean = false,
)

/** The name dialog: a new list when `listId` is null, else a rename. */
data class ListName(
    val listId: String?,
    val text: String,
    val session: Int,
    val problem: String? = null,
    val saving: Boolean = false,
)

internal class SavedNotes(private val values: SavedValues) {
    var openId: String?
        get() = values["open"] as? String
        set(value) { values["open"] = value }

    var draft: String
        get() = values["draft"] as? String ?: ""
        set(value) { values["draft"] = value }

    var edit: LineEdit?
        get() {
            val listId = values["edit.list"] as? String ?: return null
            val line = NoteLine(
                values["edit.line"] as String, values["edit.box"] as Boolean, values["edit.done"] as Boolean,
            )
            val seen = SeenLine(values["edit.index"] as Int, line, values["edit.twins"] as Int)
            return LineEdit(listId, seen, values["edit.text"] as String, session = 0, lost = values["edit.lost"] as Boolean)
        }
        set(value) {
            values["edit.list"] = value?.listId
            if (value == null) return
            values["edit.line"] = value.seen.line.text
            values["edit.box"] = value.seen.line.isCheckbox
            values["edit.done"] = value.seen.line.done
            values["edit.index"] = value.seen.index
            values["edit.twins"] = value.seen.twins
            values["edit.text"] = value.text
            values["edit.lost"] = value.lost
        }
}
