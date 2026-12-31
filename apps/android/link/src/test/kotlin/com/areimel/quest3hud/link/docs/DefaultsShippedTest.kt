package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.RepoFiles
import com.areimel.quest3hud.link.contract.items
import com.areimel.quest3hud.link.contract.obj
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Test

class DefaultsShippedTest {
    @Test
    fun defaultsEqualTheContract() {
        val defaults = RepoFiles.contract().obj("defaults")
        val lists = defaults.items("notes").map {
            val id = ((it as JsonObject)["id"] as JsonPrimitive).content
            "notes/$id" to parsed("notes/$id", it)
        }
        val others = listOf("timer", "weather", "prefs").map { it to parsed(it, defaults.obj(it)) }
        assertEquals(lists + others, Defaults.documents())
    }

    @Test
    fun shippedProfilesAreThoseOfTheContract() {
        val order = RepoFiles.contract().obj("shippedProfiles").items("order").map { (it as JsonPrimitive).content }
        assertEquals(order, Shipped.profiles().map { it.id })
        assertEquals(order, Shipped.files.map { it.substringAfter('-').removeSuffix(".json") })
        for (profile in Shipped.profiles()) {
            assertEquals(true, Shipped.isShipped(profile.id))
            assertEquals(profile, parsed("profile/${profile.id}", DocumentCodec.write(profile)))
        }
        assertEquals(false, Shipped.isShipped("mine"))
    }
}
