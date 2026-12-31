package com.areimel.quest3hud.phone.ui.notes

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.selection.toggleable
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Checkbox
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.semantics.contentDescription
import androidx.compose.ui.semantics.semantics
import androidx.compose.ui.text.style.TextDecoration
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.areimel.quest3hud.link.actions.SeenLine
import com.areimel.quest3hud.link.actions.isFull
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.phone.R
import com.areimel.quest3hud.phone.ui.Hint
import com.areimel.quest3hud.phone.ui.ScreenColumn
import com.areimel.quest3hud.phone.ui.SectionTitle

@Composable
fun NoteListScreen(list: NoteList, holder: NotesHolder) {
    val editing by holder.editing.collectAsStateWithLifecycle()
    var clearing by remember(list.id) { mutableStateOf(false) }
    ScreenColumn {
        TextButton(onClick = holder::close) {
            Icon(painterResource(R.drawable.ic_back), contentDescription = null, Modifier.padding(end = 8.dp))
            Text(stringResource(R.string.notes_back))
        }
        SectionTitle(list.name)
        Hint(stringResource(R.string.notes_line_count, list.lines.size, Contract.NotesLimits.MAX_LINES_PER_LIST))
        if (list.lines.isEmpty()) Text(stringResource(R.string.notes_empty))
        list.lines.forEachIndexed { index, line ->
            LineRow(
                line,
                onToggle = { holder.toggle(list.id, SeenLine.of(list.lines, index)) },
                onEdit = { holder.startEdit(list.id, SeenLine.of(list.lines, index)) },
                onRemove = { holder.remove(list.id, SeenLine.of(list.lines, index)) },
            )
        }
        AddLine(list, holder)
        TextButton(onClick = { clearing = true }, enabled = hasDone(list)) {
            Text(stringResource(R.string.notes_clear_done))
        }
        ListActions(list, holder)
    }
    editing?.takeIf { it.listId == list.id }?.let { EditDialog(it, holder) }
    if (clearing) {
        AlertDialog(
            onDismissRequest = { clearing = false },
            text = { Text(stringResource(R.string.notes_clear_confirm)) },
            confirmButton = {
                TextButton(onClick = {
                    holder.clearDone(list.id)
                    clearing = false
                }) { Text(stringResource(R.string.notes_clear_yes)) }
            },
            dismissButton = { TextButton(onClick = { clearing = false }) { Text(stringResource(R.string.common_cancel)) } },
        )
    }
}

@Composable
private fun LineRow(line: NoteLine, onToggle: () -> Unit, onEdit: () -> Unit, onRemove: () -> Unit) =
    Row(Modifier.fillMaxWidth().heightIn(min = 48.dp), verticalAlignment = Alignment.CenterVertically) {
        if (line.isCheckbox) {
            val tick = stringResource(R.string.notes_tick, line.text)
            Checkbox(
                checked = line.done,
                onCheckedChange = { onToggle() },
                modifier = Modifier.semantics { contentDescription = tick },
            )
        }
        Text(
            line.text,
            Modifier.weight(1f).padding(horizontal = 4.dp),
            color = if (line.done) MaterialTheme.colorScheme.onSurfaceVariant else MaterialTheme.colorScheme.onSurface,
            textDecoration = if (line.done) TextDecoration.LineThrough else null,
        )
        IconButton(onClick = onEdit, Modifier.size(48.dp)) {
            Icon(painterResource(R.drawable.ic_edit), stringResource(R.string.notes_edit, line.text))
        }
        IconButton(onClick = onRemove, Modifier.size(48.dp)) {
            Icon(painterResource(R.drawable.ic_delete), stringResource(R.string.notes_remove, line.text))
        }
    }

@Composable
private fun LineField(value: String, onChange: (String) -> Unit, readOnly: Boolean = false) = OutlinedTextField(
    value = value,
    onValueChange = onChange,
    readOnly = readOnly,
    label = { Text(stringResource(R.string.notes_new_line)) },
    supportingText = {
        Text(stringResource(R.string.notes_length, value.length, Contract.NotesLimits.MAX_LINE_LENGTH))
    },
    singleLine = true,
    modifier = Modifier.fillMaxWidth(),
)

@Composable
private fun AddLine(list: NoteList, holder: NotesHolder) {
    val text by holder.draft.collectAsStateWithLifecycle()
    var tickBox by rememberSaveable(list.id) { mutableStateOf(true) }
    if (list.isFull) {
        Text(stringResource(R.string.notes_full, Contract.NotesLimits.MAX_LINES_PER_LIST))
        return
    }
    LineField(text, holder::typeDraft)
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp), verticalAlignment = Alignment.CenterVertically) {
        Row(
            Modifier.weight(1f).heightIn(min = 48.dp)
                .toggleable(value = tickBox, role = Role.Checkbox, onValueChange = { tickBox = it }),
            verticalAlignment = Alignment.CenterVertically,
            horizontalArrangement = Arrangement.spacedBy(8.dp),
        ) {
            Checkbox(checked = tickBox, onCheckedChange = null)
            Text(stringResource(R.string.notes_tick_box))
        }
        Button(
            onClick = { holder.add(list.id, tickBox) },
            enabled = text.isNotBlank(),
        ) { Text(stringResource(R.string.notes_add)) }
    }
}

@Composable
private fun EditDialog(edit: LineEdit, holder: NotesHolder) = AlertDialog(
    onDismissRequest = holder::cancelEdit,
    title = { Text(stringResource(R.string.notes_edit_title)) },
    text = {
        Column {
            LineField(edit.text, holder::typeEdit, readOnly = edit.saving)
            edit.problem?.let { Text(it, color = MaterialTheme.colorScheme.error) }
            if (edit.lost) {
                TextButton(onClick = { holder.addEditAsNew() }, enabled = edit.text.isNotBlank() && !edit.saving) {
                    Text(stringResource(R.string.notes_add_as_new))
                }
            }
        }
    },
    confirmButton = {
        TextButton(onClick = { holder.saveEdit() }, enabled = edit.text.isNotBlank() && !edit.saving) {
            Text(stringResource(R.string.common_save))
        }
    },
    dismissButton = { TextButton(onClick = holder::cancelEdit) { Text(stringResource(R.string.common_cancel)) } },
)
