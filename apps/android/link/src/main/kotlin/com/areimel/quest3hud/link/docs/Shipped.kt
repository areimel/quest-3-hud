package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.parseJson
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive

/** The profiles both apps come with, read from the `shipped/` resources (the headset's own files). */
object Shipped {
    /** In file-name order. A class loader cannot list a folder inside an APK. */
    internal val files = listOf("10-workbench.json", "20-desk.json", "30-roam.json")

    private val loaded: List<Profile> by lazy { files.map(::load) }

    fun profiles(): List<Profile> = loaded

    fun isShipped(profileId: String): Boolean = profileId in Contract.shippedProfileIds

    private fun load(file: String): Profile {
        val stream = checkNotNull(Shipped::class.java.classLoader?.getResourceAsStream("shipped/$file")) {
            "missing shipped profile $file"
        }
        val raw = stream.use { parseJson(it.readBytes().toString(Charsets.UTF_8).removePrefix("\uFEFF")) }
        val profile = checkNotNull(raw as? JsonObject) { "unreadable shipped profile $file" }
        val id = (profile["id"] as JsonPrimitive).content
        val parsed = DocumentCodec.parse("profile/$id", complete(profile))
        return checkNotNull(parsed as? ParsedDoc.Ok) { "bad shipped profile $file" }.body as Profile
    }

    /** The files leave out what the wire requires: some follow fields, and empty options. */
    private fun complete(profile: JsonObject): JsonObject {
        val follow = JsonObject(defaultFollow() + (profile["follow"] as JsonObject))
        val groups = (profile["groups"] as JsonArray).map { item ->
            val group = item as JsonObject
            val widgets = (group["widgets"] as JsonArray).map { widget ->
                JsonObject(mapOf("options" to JsonObject(emptyMap())) + (widget as JsonObject))
            }
            JsonObject(group + ("widgets" to JsonArray(widgets)))
        }
        return JsonObject(profile + ("follow" to follow) + ("groups" to JsonArray(groups)))
    }

    private fun defaultFollow() = mapOf(
        "mode" to JsonPrimitive("Sway"),
        "swayStrength" to JsonPrimitive(Contract.Follow.swayStrength.default),
        "deadZoneDegrees" to JsonPrimitive(Contract.Follow.deadZoneDegrees.default),
        "pitchDeadZoneDegrees" to JsonPrimitive(Contract.Follow.pitchDeadZoneDegrees.default),
        "easeSeconds" to JsonPrimitive(Contract.Follow.easeSeconds.default),
        "distance" to JsonPrimitive(Contract.Follow.distance.default),
        "scale" to JsonPrimitive(Contract.Follow.scale.default),
    )
}
