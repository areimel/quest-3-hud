package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.contract.BadField
import com.areimel.quest3hud.link.contract.Contract
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject

sealed interface ParsedDoc {
    data class Ok(val body: DocBody) : ParsedDoc
    data class Rejected(val code: String, val message: String) : ParsedDoc
}

object DocumentCodec {
    /**
     * Validates an arriving document of a kind the phone serves and normalises it. `conflict` and
     * `storage-failed` are the store's to decide. Messages name a path and a rule, never content.
     */
    fun parse(id: String, body: JsonElement?): ParsedDoc {
        val parsed = Ids.parse(id)
        if (parsed == null || parsed.kind !in Contract.phoneDocumentKinds) {
            return rejected("unknown-kind", "unknown document id")
        }
        if (body == null) return rejected("invalid", "body: missing")
        return try {
            val max = Contract.MAX_DOCUMENT_BYTES
            if (body.toString().toByteArray(Charsets.UTF_8).size > max) {
                return rejected("too-large", "body: more than $max bytes")
            }
            if (body !is JsonObject) return rejected("invalid", "body: not an object")
            val check = Check(body)
            val value = check.readBody(parsed.kind)
            val over = check.overLimit
            when {
                over != null -> rejected("limit", over)
                parsed.key != null && parsed.key != keyOf(value) ->
                    rejected("id-mismatch", "id: differs from the document id")
                else -> ParsedDoc.Ok(clean(value))
            }
        } catch (e: BadField) {
            rejected("invalid", "${e.path}: ${e.why}")
        } catch (e: StackOverflowError) { // very deep nesting
            rejected("invalid", "body: unreadable")
        }
    }

    fun clean(body: DocBody): DocBody = when (body) {
        is Profile -> cleanProfile(body)
        is NoteList -> cleanNoteList(body)
        is TimerState -> cleanTimer(body)
        is Weather -> cleanWeather(body)
        is Prefs -> cleanPrefs(body)
    }

    fun write(body: DocBody): JsonObject = writeBody(body)

    private fun keyOf(body: DocBody): String? = when (body) {
        is Profile -> body.id
        is NoteList -> body.id
        else -> null
    }

    private fun rejected(code: String, message: String) = ParsedDoc.Rejected(code, message)
}
