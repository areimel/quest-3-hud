// Naming, renaming and deleting a whole list.
package com.areimel.quest3hud.phone.ui.notes

import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.unit.dp
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.phone.R

@Composable
internal fun ListActions(list: NoteList, holder: NotesHolder) {
    var deleting by rememberSaveable(list.id) { mutableStateOf(false) }
    Row(horizontalArrangement = Arrangement.spacedBy(12.dp)) {
        TextButton(onClick = { holder.startRename(list) }) { Text(stringResource(R.string.notes_rename_list)) }
        TextButton(onClick = { deleting = true }) { Text(stringResource(R.string.notes_delete_list)) }
    }
    if (deleting) {
        AlertDialog(
            onDismissRequest = { deleting = false },
            text = { Text(stringResource(R.string.notes_delete_confirm, list.name)) },
            confirmButton = {
                TextButton(onClick = {
                    holder.deleteList(list.id)
                    deleting = false
                }) { Text(stringResource(R.string.notes_delete_yes)) }
            },
            dismissButton = { TextButton(onClick = { deleting = false }) { Text(stringResource(R.string.common_cancel)) } },
        )
    }
}

@Composable
internal fun NameDialog(name: ListName, holder: NotesHolder) {
    val new = name.listId == null
    AlertDialog(
        onDismissRequest = holder::cancelName,
        title = { Text(stringResource(if (new) R.string.notes_new_list else R.string.notes_rename_list)) },
        text = {
            Column {
                OutlinedTextField(
                    value = name.text,
                    onValueChange = holder::typeName,
                    readOnly = name.saving,
                    label = { Text(stringResource(R.string.notes_list_name)) },
                    singleLine = true,
                    modifier = Modifier.fillMaxWidth(),
                )
                name.problem?.let { Text(it, color = MaterialTheme.colorScheme.error) }
            }
        },
        confirmButton = {
            TextButton(onClick = { holder.saveName() }, enabled = name.text.isNotBlank() && !name.saving) {
                Text(stringResource(if (new) R.string.notes_create else R.string.common_save))
            }
        },
        dismissButton = { TextButton(onClick = holder::cancelName) { Text(stringResource(R.string.common_cancel)) } },
    )
}
