package com.areimel.quest3hud.phone.ui.notes

import androidx.activity.compose.BackHandler
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.heightIn
import androidx.compose.material3.Button
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.semantics.Role
import androidx.compose.ui.unit.dp
import androidx.lifecycle.compose.collectAsStateWithLifecycle
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.phone.AppGraph
import com.areimel.quest3hud.phone.R
import com.areimel.quest3hud.phone.ui.Hint
import com.areimel.quest3hud.phone.ui.Loading
import com.areimel.quest3hud.phone.ui.ScreenColumn
import com.areimel.quest3hud.phone.ui.ShowMessages
import com.areimel.quest3hud.phone.ui.rememberSavedHolder

@Composable
fun NotesScreen(graph: AppGraph) {
    val holder = rememberSavedHolder("notes") { scope, saved ->
        NotesHolder(graph.documents, graph.actions, scope, saved)
    }
    ShowMessages(holder)
    val model = holder.state.collectAsStateWithLifecycle().value ?: return Loading()
    val open = model.open
    if (open != null) {
        BackHandler { holder.close() }
        NoteListScreen(open, holder)
    } else {
        ScreenColumn {
            if (model.lists.isEmpty()) Text(stringResource(R.string.notes_none))
            for (list in model.lists) ListRow(list) { holder.open(list.id) }
            Button(onClick = holder::startNewList) { Text(stringResource(R.string.notes_new_list)) }
        }
    }
    val naming by holder.naming.collectAsStateWithLifecycle()
    naming?.let { NameDialog(it, holder) }
}

@Composable
private fun ListRow(list: NoteList, onOpen: () -> Unit) = Row(
    modifier = Modifier.fillMaxWidth().heightIn(min = 48.dp).clickable(role = Role.Button, onClick = onOpen),
    verticalAlignment = Alignment.CenterVertically,
    horizontalArrangement = Arrangement.spacedBy(12.dp),
) {
    Text(list.name, Modifier.weight(1f))
    Hint(stringResource(R.string.notes_open_count, openCount(list)))
}
