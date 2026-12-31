package com.areimel.quest3hud.phone.ui.notes

import com.areimel.quest3hud.link.actions.LINE_AMBIGUOUS
import com.areimel.quest3hud.link.actions.LINE_GONE
import com.areimel.quest3hud.link.actions.LineChange
import com.areimel.quest3hud.link.actions.PhoneActions
import com.areimel.quest3hud.link.actions.SeenLine
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.phone.R
import com.areimel.quest3hud.phone.ui.MapSavedValues
import com.areimel.quest3hud.phone.ui.Message
import com.areimel.quest3hud.phone.ui.SavedValues
import com.areimel.quest3hud.phone.ui.ScreenHolder
import com.areimel.quest3hud.phone.ui.watch
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.combine
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

/** `open` is the list being looked at, or null for the overview. */
class NotesModel(val lists: List<NoteList>, val open: NoteList?)

fun notesModel(lists: List<NoteList>, openId: String?) = NotesModel(lists, lists.firstOrNull { it.id == openId })

fun openCount(list: NoteList): Int = list.lines.count { it.isCheckbox && !it.done }

fun hasDone(list: NoteList): Boolean = list.lines.any { it.isCheckbox && it.done }

/** What a line field keeps of what was typed or pasted. */
fun limitLine(typed: String): String = Text.truncate(typed, Contract.NotesLimits.MAX_LINE_LENGTH)

fun limitName(typed: String): String = Text.truncate(typed, Contract.NotesLimits.MAX_NAME_LENGTH)

class NotesHolder(
    documents: Documents,
    private val actions: PhoneActions,
    scope: CoroutineScope,
    saved: SavedValues = MapSavedValues(),
) : ScreenHolder(scope) {
    private val kept = SavedNotes(saved)
    private val openId = MutableStateFlow(kept.openId)

    // What is being typed is held here, so that it outlives a rotation.
    private val editState = MutableStateFlow(kept.edit)
    val editing: StateFlow<LineEdit?> = editState.asStateFlow()
    private val draftState = MutableStateFlow(kept.draft)
    /** The text of the new line field. */
    val draft: StateFlow<String> = draftState.asStateFlow()
    private val nameState = MutableStateFlow<ListName?>(null)
    val naming: StateFlow<ListName?> = nameState.asStateFlow()
    private var adding: Job? = null
    private var sessions = 0
    /** Moves on whenever the new line field starts afresh. */
    private var fields = 0

    init {
        scope.launch { openId.collect { kept.openId = it } }
        scope.launch { draftState.collect { kept.draft = it } }
        scope.launch { editState.collect { kept.edit = it } }
    }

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
        fields++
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
        val field = fields
        adding = edit {
            actions.addLineById(listId, text, isCheckbox)
            if (field == fields) draftState.compareAndSet(text, "")
        }
    }

    fun startEdit(listId: String, seen: SeenLine) {
        editState.value = LineEdit(listId, seen, seen.line.text, ++sessions)
    }

    /** The field takes nothing while a save is under way: it would be thrown away. */
    fun typeEdit(text: String) {
        editState.update { if (it == null || it.saving) it else it.copy(text = limitLine(text), problem = null) }
    }

    fun cancelEdit() {
        editState.value = null
    }

    /** Closes the dialog once saved; otherwise it stays, with the typed text and the reason. */
    fun saveEdit(): Job? = submitEdit { actions.changeSeenLine(it.listId, it.seen, LineChange.Rewrite(it.text)) }

    /** For a line that is gone: keeps what was typed, as a new line. */
    fun addEditAsNew(): Job? = submitEdit { actions.addLineById(it.listId, it.text, it.seen.line.isCheckbox) }

    private fun submitEdit(save: suspend (LineEdit) -> Unit): Job? {
        val target = editState.value?.takeUnless { it.saving } ?: return null
        editState.value = target.copy(saving = true, problem = null)
        // Only the dialog that asked: it may have been closed, and another opened, meanwhile.
        fun answer(change: (LineEdit) -> LineEdit?) =
            editState.update { if (it?.session == target.session) change(it) else it }
        return edit(onProblem = { problem ->
            val lost = problem == LINE_GONE || problem == LINE_AMBIGUOUS
            answer { it.copy(saving = false, problem = problem, lost = it.lost || lost) }
        }) {
            save(target)
            answer { null }
        }
    }

    /** Sets the opposite of what was shown, so a tick the headset made first is not undone. */
    fun toggle(listId: String, seen: SeenLine): Job = edit {
        actions.changeSeenLine(listId, seen, LineChange.Tick(!seen.line.done))
    }

    fun remove(listId: String, seen: SeenLine): Job = edit {
        val removed = actions.changeSeenLine(listId, seen, LineChange.Remove)
        show(Message(textRes = R.string.notes_removed, actionRes = R.string.notes_undo) {
            restore(listId, removed.index, removed.line)
        })
    }

    /** Puts a removed line back where it was, ticked if it was. */
    fun restore(listId: String, index: Int, line: NoteLine): Job = edit { actions.putBackLine(listId, index, line) }

    fun clearDone(listId: String): Job = edit { actions.clearDoneById(listId) }

    fun startNewList() {
        nameState.value = ListName(null, "", ++sessions)
    }

    fun startRename(list: NoteList) {
        nameState.value = ListName(list.id, list.name, ++sessions)
    }

    fun typeName(text: String) {
        nameState.update { if (it == null || it.saving) it else it.copy(text = limitName(text), problem = null) }
    }

    fun cancelName() {
        nameState.value = null
    }

    /** A new list is opened; a refused name stays in the dialog with the reason. */
    fun saveName(): Job? {
        val target = nameState.value?.takeUnless { it.saving } ?: return null
        nameState.value = target.copy(saving = true, problem = null)
        fun answer(change: (ListName) -> ListName?) =
            nameState.update { if (it?.session == target.session) change(it) else it }
        return edit(onProblem = { problem -> answer { it.copy(saving = false, problem = problem) } }) {
            if (target.listId == null) {
                val made = actions.createList(target.text)
                if (nameState.value?.session == target.session) open(made.id)
            } else {
                actions.renameListById(target.listId, target.text)
            }
            answer { null }
        }
    }

    fun deleteList(listId: String): Job = edit { actions.deleteListById(listId) }
}
