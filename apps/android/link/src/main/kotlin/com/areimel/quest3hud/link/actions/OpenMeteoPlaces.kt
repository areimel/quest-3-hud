// Open-Meteo place search, after packages/core/src/weather/places.ts. Only the typed text is sent,
// under a fixed client name, and nothing is logged.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.BadField
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.flagOrNull
import com.areimel.quest3hud.link.contract.number
import com.areimel.quest3hud.link.contract.parseJson
import com.areimel.quest3hud.link.contract.textOrNull
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.store.Refused
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.net.HttpURLConnection
import java.net.URL
import java.net.URLEncoder

private const val SEARCH_URL = "https://geocoding-api.open-meteo.com/v1/search"
private const val RESULT_COUNT = 5
private const val TIMEOUT_MS = 15_000
private const val MAX_REPLY_BYTES = 262_144
/** In place of the default, which names the phone's model, OS version and build. */
private const val CLIENT_NAME = "Quest3Hud"

class HttpReply(val status: Int, val body: String)

internal fun placeSearchUrl(query: String): URL =
    URL("$SEARCH_URL?name=${URLEncoder.encode(query.trim(), "UTF-8")}&count=$RESULT_COUNT&language=en&format=json")

/** Null when the reply is not a search result. An entry without a name or usable coordinates is left out. */
internal fun parsePlaces(reply: String): List<Place>? {
    val root = parseJson(reply) as? JsonObject ?: return null
    try {
        if (root.flagOrNull("error") == true) return null
    } catch (e: BadField) {
        return null
    }
    // Open-Meteo leaves "results" out entirely when nothing matches.
    val results = root["results"]
    if (results == null || results is JsonNull) return emptyList()
    return (results as? JsonArray)?.mapNotNull { (it as? JsonObject)?.let(::place) }
}

private fun place(entry: JsonObject): Place? = try {
    fun part(key: String) = try {
        Text.trim(entry.textOrNull(key).orEmpty())
    } catch (e: BadField) {
        ""
    }
    val name = part("name")
    val latitude = entry.number("latitude")
    val longitude = entry.number("longitude")
    if (name.isEmpty() || latitude !in -90.0..90.0 || longitude !in -180.0..180.0) {
        null
    } else {
        val full = listOf(name, part("admin1"), part("country")).filter { it.isNotEmpty() }.joinToString(", ")
        Place(Text.flat(full, Contract.PLACE_NAME_MAX_LENGTH), latitude, longitude)
    }
} catch (e: BadField) {
    null
}

internal fun get(url: URL): HttpReply {
    val deadline = System.nanoTime() + TIMEOUT_MS * 1_000_000L
    val connection = url.openConnection() as HttpURLConnection
    try {
        connection.connectTimeout = TIMEOUT_MS
        connection.readTimeout = TIMEOUT_MS
        connection.setRequestProperty("User-Agent", CLIENT_NAME)
        val status = connection.responseCode
        if (status !in 200..299) return HttpReply(status, "")
        val body = ByteArrayOutputStream()
        connection.inputStream.use { input ->
            val buffer = ByteArray(8192)
            while (true) {
                val read = input.read(buffer)
                if (read < 0) break
                if (body.size() + read > MAX_REPLY_BYTES) return HttpReply(status, "")
                if (System.nanoTime() > deadline) throw IOException("too slow")
                body.write(buffer, 0, read)
            }
        }
        return HttpReply(status, body.toString("UTF-8"))
    } finally {
        connection.disconnect()
    }
}

class OpenMeteoPlaces(private val fetch: (URL) -> HttpReply = ::get) : PlaceSearch {
    override suspend fun search(query: String): List<Place> = withContext(Dispatchers.IO) {
        val reply = try {
            fetch(placeSearchUrl(query))
        } catch (e: IOException) {
            throw Refused("Could not reach the place search. Check the connection.")
        }
        if (reply.status !in 200..299) {
            throw Refused("The place search failed (HTTP ${reply.status}). Try again later.")
        }
        parsePlaces(reply.body) ?: throw Refused("The place search sent an unreadable reply.")
    }
}
