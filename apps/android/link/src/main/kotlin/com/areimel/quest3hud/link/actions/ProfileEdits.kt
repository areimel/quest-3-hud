// The profiles as the headset has them (protocol 5.3), after packages/core/src/ops/profiles/library.ts.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.Profile
import com.areimel.quest3hud.link.docs.Shipped
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Refused

internal data class ProfileEntry(val profile: Profile, val shipped: Boolean, val modified: Boolean)

internal class Library(val entries: List<ProfileEntry>, val active: ProfileEntry) {
    fun isActive(entry: ProfileEntry) = Text.sameIgnoringCase(entry.profile.id, active.profile.id)

    fun choice(entry: ProfileEntry) =
        ProfileChoice(entry.profile.id, entry.profile.name, entry.shipped, isActive(entry))

    /** The profile with that id, else with that name, ignoring case. */
    fun find(idOrName: String): ProfileEntry {
        entries.firstOrNull { Text.sameIgnoringCase(it.profile.id, idOrName) }?.let { return it }
        val name = Text.flat(idOrName, Contract.PROFILE_NAME_WIRE_MAX_LENGTH)
        val byName = entries.filter { Text.sameIgnoringCase(it.profile.name, name) }
        if (byName.size > 1) {
            val ids = byName.joinToString(", ") { it.profile.id }
            throw Refused("More than one profile is called \"$name\"; use an id: $ids.")
        }
        return byName.firstOrNull() ?: throw Refused("There is no profile called \"$idOrName\".")
    }
}

/** The shipped profiles in shipped order, then the others as the headset sorts its files. */
internal fun Documents.readLibrary(): Library {
    val own = list("profile").filterIsInstance<Profile>().toMutableList()
    val shipped = Shipped.profiles().map { original ->
        val edited = own.firstOrNull { Text.sameIgnoringCase(it.id, original.id) }
        if (edited != null) own.remove(edited)
        val profile = edited ?: original
        ProfileEntry(profile, shipped = true, modified = DocumentCodec.clean(profile) != DocumentCodec.clean(original))
    }
    val others = own.sortedBy { "${it.id}.json" }.map { ProfileEntry(it, shipped = false, modified = false) }
    val entries = shipped + others
    fun named(id: String) = entries.firstOrNull { Text.sameIgnoringCase(it.profile.id, id) }
    val active = named(readPrefs().activeProfileId) ?: checkNotNull(named(Contract.DEFAULT_PROFILE_ID))
    return Library(entries, active)
}

/** Returns the profile that is now active. */
internal fun Documents.activate(idOrName: String): ProfileEntry = exclusive {
    val entry = readLibrary().find(idOrName)
    val prefs = readPrefs()
    if (prefs.activeProfileId != entry.profile.id) put(PREFS_ID, prefs.copy(activeProfileId = entry.profile.id))
    entry
}
