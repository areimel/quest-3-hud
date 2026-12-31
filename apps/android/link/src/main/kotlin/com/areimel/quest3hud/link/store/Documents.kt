package com.areimel.quest3hud.link.store

import com.areimel.quest3hud.link.docs.DocBody
import com.areimel.quest3hud.link.wire.WireDoc

sealed interface DocChange {
    val id: String

    data class Put(override val id: String, val body: DocBody) : DocChange
    data class Delete(override val id: String) : DocChange
}

/** A plain sentence, shown to the owner. */
class Refused(message: String) : Exception(message)

sealed interface ApplyResult {
    val id: String
    val rev: Revision

    data class Applied(override val id: String, override val rev: Revision) : ApplyResult
    data class Ignored(override val id: String, override val rev: Revision) : ApplyResult
    data class Kept(override val id: String, override val rev: Revision) : ApplyResult
    data class Rejected(override val id: String, override val rev: Revision, val code: String, val message: String) : ApplyResult
}

/** The rules of which edit wins, over a [DocStore]. */
class Documents(store: DocStore, deviceId: String, linkNow: () -> Long) {
    fun seed(): Unit = TODO("android-5")
    fun get(id: String): DocBody? = TODO("android-5")
    fun row(id: String): DocRow? = TODO("android-5")
    fun list(kind: String): List<DocBody> = TODO("android-5")
    fun commit(changes: List<DocChange>): List<String> = TODO("android-5")

    /** A re-entrant lock for read-then-commit. */
    fun <T> exclusive(block: () -> T): T = TODO("android-5")
    fun manifest(peer: Map<String, Revision>?): Map<String, ManifestEntry> = TODO("android-5")
    fun readForSend(ids: Collection<String>): List<WireDoc> = TODO("android-5")
    fun applyRemote(docs: List<WireDoc>): List<ApplyResult> = TODO("android-5")
    fun dropPlaceholderNoteLists(): Unit = TODO("android-5")

    /** Listeners return at once. */
    fun onChange(listener: (ids: List<String>, local: Boolean) -> Unit): AutoCloseable = TODO("android-5")
}
