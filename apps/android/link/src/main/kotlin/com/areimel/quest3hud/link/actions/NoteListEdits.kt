// Whole note lists (protocol 5.4), with the rules of packages/core/src/ops/notes.ts and notes/references.ts.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Profile
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.docs.WidgetGroup
import com.areimel.quest3hud.link.store.DocChange
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Refused

private fun cleanListName(name: String) = Text.joined(name, Contract.NotesLimits.MAX_NAME_LENGTH)

/** The cleaned name, when no list but `ownId` has it, ignoring case. */
private fun freeName(lists: List<NoteList>, name: String, ownId: String?): String {
    val cleaned = cleanListName(name)
    if (cleaned.isEmpty()) throw Refused("A list needs a name.")
    val holder = lists.firstOrNull { Text.sameIgnoringCase(it.name, cleaned) }
    if (holder != null && holder.id != ownId) throw Refused("There is already a list called \"${holder.name}\".")
    return cleaned
}

internal fun Documents.addList(name: String): NoteList = exclusive {
    val lists = readLists()
    val cleaned = freeName(lists, name, null)
    val list = NoteList(Text.noteListId(cleaned, lists.map { it.id }), cleaned, emptyList())
    put("notes/${list.id}", list)
    DocumentCodec.clean(list) as NoteList
}

/** One commit, so that the list and the profiles that show it reach the headset together. */
internal fun Documents.renameNoteList(
    idOrName: String,
    name: String,
    read: Documents.(String) -> NoteList = Documents::findList,
): NoteList = exclusive {
    val list = read(idOrName)
    val cleaned = freeName(readLists(), name, list.id)
    if (cleaned == list.name) return@exclusive list
    val renamed = list.copy(name = cleaned)
    commit(listOf(DocChange.Put("notes/${list.id}", renamed)) + retargetProfiles(list.name, cleaned))
    renamed
}

/** The store refuses to delete the last list. */
internal fun Documents.deleteNoteList(
    idOrName: String,
    read: Documents.(String) -> NoteList = Documents::findList,
): NoteList = exclusive {
    val list = read(idOrName)
    commit(listOf(DocChange.Delete("notes/${list.id}")))
    list
}

/** Points every notes widget naming `from` at `to`, in shipped profiles never edited too. */
private fun Documents.retargetProfiles(from: String, to: String): List<DocChange> =
    readLibrary().entries.mapNotNull { entry ->
        var named = false
        fun retarget(group: WidgetGroup) = group.copy(
            widgets = group.widgets.map { placement ->
                val option = placement.options["list"]
                if (placement.widget != "notes" || option == null) return@map placement
                if (!Text.sameIgnoringCase(cleanListName(option), from)) return@map placement
                named = true
                placement.copy(options = placement.options + ("list" to to))
            },
        )
        val profile: Profile = entry.profile
        val body = profile.copy(groups = profile.groups.map(::retarget), unplaced = profile.unplaced.map(::retarget))
        if (named) DocChange.Put("profile/${body.id}", body) else null
    }
