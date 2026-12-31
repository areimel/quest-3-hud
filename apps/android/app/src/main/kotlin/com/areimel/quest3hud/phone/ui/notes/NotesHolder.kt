package com.areimel.quest3hud.phone.ui.notes

import com.areimel.quest3hud.link.actions.PhoneActions
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Refused
import com.areimel.quest3hud.phone.R
import com.areimel.quest3hud.phone.ui.Message
import com.areimel.quest3hud.phone.ui.ScreenHolder
import com.areimel.quest3hud.phone.ui.watch
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.buildJsonObject
import kotlinx.serialization.json.put

/** `open` is the list being looked at, or null for the overview. */
class NotesModel(val lists: List<NoteList>, val open: NoteList?)

fun notesModel(lists: List<NoteList>, openId: String?) = NotesModel(lists, lists.firstOrNull { it.id == openId })

fun openCount(list: NoteList): Int = list.lines.count { it.isCheckbox && !it.done }

fun isFull(list: NoteList): Boolean = list.lines.size >= Contract.NotesLimits.MAX_LINES_PER_LIST

fun hasDone(list: NoteList): Boolean = list.lines.any { it.isCheckbox && it.done }

/** What a line field keeps of what was typed or pasted. */
fun limitLine(typed: String): String = Text.truncate(typed, Contract.NotesLimits.MAX_LINE_LENGTH)

/** Where a shown line is now: at its old place, else wherever the same line moved to. */
fun positionOf(list: NoteList, index: Int, line: NoteLine): Int =
    if (list.lines.getOrNull(index) == line) index else list.lines.indexOf(line)

class NotesHolder(documents: Documents, private val actions: PhoneActions, scope: CoroutineScope) : ScreenHolder(scope) {
    private val openId = MutableStateFlow<String?>(null)

    val state: StateFlow<NotesModel?> = documents.watch { actions.noteLists() }
        .combine(openId) { lists, id ->
            val model = notesModel(lists, id)
            // Deleted on the headset: back to the lists, and stay there if it comes back.
            if (id != null && model.open == null) openId.compareAndSet(id, null)
            model
        }.held()

    fun open(listId: String) {
        openId.value = listId
    }

    fun close() {
        openId.value = null
    }

    fun add(listId: String, text: String, isCheckbox: Boolean): Job = edit { actions.addLine(listId, text, isCheckbox) }

    /** Lines have no ids, so each edit looks the shown line up again: the headset may have moved it. */
    private fun onLine(listId: String, index: Int, line: NoteLine, block: suspend (Int) -> Unit): Job = edit {
        val list = actions.noteLists().firstOrNull { it.id == listId } ?: throw Refused(CHANGED)
        val at = positionOf(list, index, line)
        if (at < 0) throw Refused(CHANGED)
        block(at)
    }

    fun toggle(listId: String, index: Int, line: NoteLine): Job =
        onLine(listId, index, line) { actions.toggleLine(listId, it) }

    fun change(listId: String, index: Int, line: NoteLine, text: String): Job =
        onLine(listId, index, line) { actions.setLine(listId, it, text, null, null) }

    fun remove(listId: String, index: Int, line: NoteLine): Job = onLine(listId, index, line) { at ->
        actions.removeLine(listId, at)
        show(Message(textRes = R.string.notes_removed, actionRes = R.string.notes_undo) { restore(listId, at, line) })
    }

    /** Puts a removed line back where it was, ticked if it was. */
    fun restore(listId: String, index: Int, line: NoteLine): Job = edit {
        val list = actions.noteLists().firstOrNull { it.id == listId } ?: throw Refused(CHANGED)
        val at = minOf(index, list.lines.size)
        // The typed method only appends; the operation takes a position.
        actions.invoke(
            "notes.addLine",
            buildJsonObject {
                put("listId", JsonPrimitive(listId))
                put("text", line.text)
                put("isCheckbox", line.isCheckbox)
                put("index", at)
            },
        )
        if (line.done) actions.setLine(listId, at, null, null, true)
    }

    fun clearDone(listId: String): Job = edit { actions.clearDone(listId) }

    private companion object {
        const val CHANGED = "The list changed. Try again."
    }
}
