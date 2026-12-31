package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.store.Refused
import kotlinx.coroutines.runBlocking
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Test
import java.io.IOException

private const val SAVED = """{"results":[
 {"name":"Leeds","admin1":"England","country":"United Kingdom","latitude":53.79648,"longitude":-1.54785,"id":1},
 {"name":"Nowhere","latitude":99,"longitude":0},
 {"name":" ","latitude":1,"longitude":1},
 {"name":"Leeds","admin1":"","latitude":1.5,"longitude":2}
]}"""

class PlacesTest {
    @Test fun readsASavedReply() {
        assertEquals(
            listOf(Place("Leeds, England, United Kingdom", 53.79648, -1.54785), Place("Leeds", 1.5, 2.0)),
            parsePlaces(SAVED),
        )
        assertEquals(emptyList<Place>(), parsePlaces("""{"generationtime_ms":1}"""))
    }

    @Test fun rejectsErrorRepliesAndRubbish() {
        assertNull(parsePlaces("""{"error":true,"reason":"x"}"""))
        assertNull(parsePlaces("<html>"))
        assertNull(parsePlaces("[]"))
        assertNull(parsePlaces("""{"results":5}"""))
    }

    @Test fun saysWhyASearchFailed() {
        fun message(fetch: () -> HttpReply) = assertThrows(Refused::class.java) {
            runBlocking { OpenMeteoPlaces { fetch() }.search("Leeds") }
        }.message
        assertEquals("Could not reach the place search. Check the connection.", message { throw IOException() })
        assertEquals("The place search failed (HTTP 500). Try again later.", message { HttpReply(500, "") })
        assertEquals("The place search sent an unreadable reply.", message { HttpReply(200, "nope") })
    }

    @Test fun sendsOnlyTheTypedText() {
        assertEquals(
            "name=New+York&count=5&language=en&format=json",
            placeSearchUrl("  New York ").query,
        )
    }
}
