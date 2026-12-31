// Note lines (protocol 5.4), after packages/core/src/ops/notes.ts and notes/book.ts.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Refused
import java.text.Collator
import java.util.Locale

private const val MAX_LINES = Contract.NotesLimits.MAX_LINES_PER_LIST

/** Every list, by name ignoring case, then by id. */
internal fun Documents.readLists(): List<NoteList> {
    val collator = Collator.getInstance(Locale.ENGLISH).apply { strength = Collator.SECONDARY }
    return list("notes").filterIsInstance<NoteList>()
        .sortedWith(Comparator<NoteList> { a, b -> collator.compare(a.name, b.name) }.thenBy { it.id })
}

/** The list with that id, else with that name, ignoring case. */
internal fun Documents.findList(idOrName: String): NoteList {
    val lists = readLists()
    val name = Text.joined(idOrName, Contract.NotesLimits.MAX_NAME_LENGTH)
    return lists.firstOrNull { Text.sameIgnoringCase(it.id, idOrName) }
        ?: lists.firstOrNull { name.isNotEmpty() && Text.sameIgnoringCase(it.name, name) }
        ?: throw Refused("There is no list called \"$idOrName\".")
}

/** Reads one list, edits its lines and stores it only when something changed. */
private fun Documents.editLines(listId: String, change: (NoteList) -> List<NoteLine>): NoteList = exclusive {
    val list = findList(listId)
    val next = DocumentCodec.clean(list.copy(lines = change(list))) as NoteList
    if (next != DocumentCodec.clean(list)) put("notes/${next.id}", next)
    next
}

private fun NoteList.lineAt(index: Int): NoteLine =
    lines.getOrNull(index) ?: throw Refused("The list \"$name\" has no line at index $index.")

private fun NoteList.replaced(index: Int, line: NoteLine) = lines.toMutableList().also { it[index] = line }

private fun requireCheckbox(line: NoteLine) {
    if (!line.isCheckbox) throw Refused("Only a tick-box line can be ticked.")
}

private fun cleanLineText(text: String) = Text.joined(text, Contract.NotesLimits.MAX_LINE_LENGTH)

/** `index` null appends. */
internal fun Documents.insertLine(listId: String, text: String, isCheckbox: Boolean, index: Int?): NoteList =
    editLines(listId) { list ->
        val cleaned = cleanLineText(text)
        if (cleaned.isEmpty()) throw Refused("The line has no text.")
        if (list.lines.size >= MAX_LINES) throw Refused("The list is full: it holds at most $MAX_LINES lines.")
        val at = index ?: list.lines.size
        if (at !in 0..list.lines.size) throw Refused("The list \"${list.name}\" has no position $at.")
        list.lines.toMutableList().also { it.add(at, NoteLine(cleaned, isCheckbox, false)) }
    }

internal fun Documents.changeLine(
    listId: String, index: Int, text: String?, isCheckbox: Boolean?, done: Boolean?,
): NoteList = editLines(listId) { list ->
    val current = list.lineAt(index)
    val cleaned = if (text == null) current.text else cleanLineText(text)
    if (cleaned.isEmpty()) throw Refused("A line cannot be blank. Remove it instead.")
    val line = NoteLine(cleaned, isCheckbox ?: current.isCheckbox, done ?: current.done)
    if (done == true) requireCheckbox(line)
    list.replaced(index, line)
}

internal fun Documents.flipLine(listId: String, index: Int): NoteList = editLines(listId) { list ->
    val line = list.lineAt(index)
    requireCheckbox(line)
    list.replaced(index, line.copy(done = !line.done))
}

internal fun Documents.dropLine(listId: String, index: Int): NoteList = editLines(listId) { list ->
    list.lineAt(index)
    list.lines.filterIndexed { at, _ -> at != index }
}

internal fun Documents.dropDone(listId: String): NoteList =
    editLines(listId) { list -> list.lines.filterNot { it.isCheckbox && it.done } }
