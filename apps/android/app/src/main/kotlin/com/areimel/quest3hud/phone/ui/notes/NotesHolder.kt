package com.areimel.quest3hud.phone.ui.notes

import com.areimel.quest3hud.link.actions.PhoneActions
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.store.DocChange
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Refused
import com.areimel.quest3hud.phone.R
import com.areimel.quest3hud.phone.ui.Message
import com.areimel.quest3hud.phone.ui.ScreenHolder
import com.areimel.quest3hud.phone.ui.watch
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.withContext

/** `open` is the list being looked at, or null for the overview. */
class NotesModel(val lists: List<NoteList>, val open: NoteList?)

fun notesModel(lists: List<NoteList>, openId: String?) = NotesModel(lists, lists.firstOrNull { it.id == openId })

fun openCount(list: NoteList): Int = list.lines.count { it.isCheckbox && !it.done }

fun isFull(list: NoteList): Boolean = list.lines.size >= Contract.NotesLimits.MAX_LINES_PER_LIST

fun hasDone(list: NoteList): Boolean = list.lines.any { it.isCheckbox && it.done }

/** What a line field keeps of what was typed or pasted. */
fun limitLine(typed: String): String = Text.truncate(typed, Contract.NotesLimits.MAX_LINE_LENGTH)

/**
 * Where a shown line is now: at its old place, else wherever it moved to. A line ticked meanwhile is still
 * the same line.
 */
fun positionOf(list: NoteList, index: Int, line: NoteLine): Int {
    fun same(at: Int) = list.lines.getOrNull(at)?.let { it.text == line.text && it.isCheckbox == line.isCheckbox }
    if (same(index) == true) return index
    val moved = list.lines.indices.filter { same(it) == true }
    return moved.firstOrNull { list.lines[it].done == line.done } ?: moved.firstOrNull() ?: -1
}

/** The line in the edit dialog, as it was when the dialog opened, and what has been typed since. */
data class LineEdit(
    val listId: String,
    val index: Int,
    val line: NoteLine,
    val text: String,
    val problem: String? = null,
    val saving: Boolean = false,
)

class NotesHolder(
    private val documents: Documents,
    private val actions: PhoneActions,
    scope: CoroutineScope,
) : ScreenHolder(scope) {
    private val openId = MutableStateFlow<String?>(null)

    // What is being typed is held here, so that it outlives a rotation.
    private val editState = MutableStateFlow<LineEdit?>(null)
    val editing: StateFlow<LineEdit?> = editState.asStateFlow()
    private val draftState = MutableStateFlow("")
    /** The text of the new line field. */
    val draft: StateFlow<String> = draftState.asStateFlow()
    private var adding: Job? = null

    val state: StateFlow<NotesModel?> = documents.watch { actions.noteLists() }
        .combine(openId) { lists, id ->
            val model = notesModel(lists, id)
            // Deleted on the headset: back to the lists, and stay there if it comes back.
            if (id != null && model.open == null) openId.compareAndSet(id, null)
            model
        }.held()

    fun open(listId: String) {
        clearTyped()
        openId.value = listId
    }

    fun close() {
        clearTyped()
        openId.value = null
    }

    private fun clearTyped() {
        editState.value = null
        draftState.value = ""
    }

    fun typeDraft(text: String) {
        draftState.value = limitLine(text)
    }

    /** Adds what is in the field, which is cleared only once the line is in the list. */
    fun add(listId: String, isCheckbox: Boolean) {
        if (adding?.isActive == true) return
        val text = draftState.value
        adding = edit {
            actions.addLine(listId, text, isCheckbox)
            draftState.compareAndSet(text, "")
        }
    }

    fun startEdit(listId: String, index: Int, line: NoteLine) {
        editState.value = LineEdit(listId, index, line, line.text)
    }

    fun typeEdit(text: String) {
        editState.update { it?.copy(text = limitLine(text), problem = null) }
    }

    fun cancelEdit() {
        editState.value = null
    }

    /** Closes the dialog once saved; otherwise it stays, with the typed text and the reason. */
    fun saveEdit(): Job? {
        val target = editState.value?.takeUnless { it.saving } ?: return null
        editState.value = target.copy(saving = true, problem = null)
        return edit(onProblem = { problem -> editState.update { it?.copy(saving = false, problem = problem) } }) {
            onLine(target.listId, target.index, target.line) { lines, at ->
                val text = Text.joined(target.text, Contract.NotesLimits.MAX_LINE_LENGTH)
                if (text.isEmpty()) throw Refused("A line cannot be blank. Remove it instead.")
                lines[at] = lines[at].copy(text = text)
            }
            editState.value = null
        }
    }

    /**
     * Reads a list, changes its lines and stores it in one exclusive step, so that a sync cannot move the
     * lines in between.
     */
    private suspend fun <T> onList(listId: String, change: (MutableList<NoteLine>, NoteList) -> T): T =
        withContext(Dispatchers.IO) {
            documents.exclusive {
                val list = documents.get("notes/$listId") as? NoteList ?: throw Refused(CHANGED)
                val lines = list.lines.toMutableList()
                val result = change(lines, list)
                documents.commit(listOf(DocChange.Put("notes/$listId", list.copy(lines = lines))))
                result
            }
        }

    /** Lines have no ids, so each edit looks the shown line up again: the headset may have moved it. */
    private suspend fun <T> onLine(
        listId: String,
        index: Int,
        line: NoteLine,
        change: (MutableList<NoteLine>, Int) -> T,
    ): T = onList(listId) { lines, list ->
        val at = positionOf(list, index, line)
        if (at < 0) throw Refused(CHANGED)
        change(lines, at)
    }

    /** Sets the opposite of what was shown, so a tick the headset made first is not undone. */
    fun toggle(listId: String, index: Int, line: NoteLine): Job = edit {
        onLine(listId, index, line) { lines, at ->
            if (!line.isCheckbox) throw Refused("Only a tick-box line can be ticked.")
            lines[at] = lines[at].copy(done = !line.done)
        }
    }

    fun remove(listId: String, index: Int, line: NoteLine): Job = edit {
        val (at, removed) = onLine(listId, index, line) { lines, at -> at to lines.removeAt(at) }
        show(Message(textRes = R.string.notes_removed, actionRes = R.string.notes_undo) { restore(listId, at, removed) })
    }

    /** Puts a removed line back where it was, ticked if it was. */
    fun restore(listId: String, index: Int, line: NoteLine): Job = edit {
        onList(listId) { lines, list ->
            if (isFull(list)) throw Refused("The list is full.")
            lines.add(minOf(index, lines.size), line)
        }
    }

    fun clearDone(listId: String): Job = edit { actions.clearDone(listId) }

    private companion object {
        const val CHANGED = "The list changed. Try again."
    }
}
