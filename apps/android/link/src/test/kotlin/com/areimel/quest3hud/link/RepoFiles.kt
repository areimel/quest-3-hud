package com.areimel.quest3hud.link

import com.areimel.quest3hud.link.contract.parseJson
import kotlinx.serialization.json.JsonObject
import java.io.File

/** Files of `packages/schema`, found through the `schemaDir` property that Gradle sets. */
object RepoFiles {
    private val schemaDir: File
        get() = File(checkNotNull(System.getProperty("schemaDir")) { "run the tests through Gradle" })

    fun contract(): JsonObject = read("hud-contract.json")

    /** `vectors("sensors")` reads `vectors/sensors.json`. */
    fun vectors(name: String): JsonObject = read("vectors/${name.removeSuffix(".json")}.json")

    private fun read(path: String): JsonObject =
        checkNotNull(parseJson(File(schemaDir, path).readText()) as? JsonObject) { "$path is not a JSON object" }
}
