package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.RepoFiles
import com.areimel.quest3hud.link.contract.items
import com.areimel.quest3hud.link.contract.text
import com.areimel.quest3hud.link.contract.whole
import com.areimel.quest3hud.link.contract.wholeOrNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import kotlinx.serialization.json.long
import org.junit.Assert.assertEquals
import org.junit.Test

class LinkClockTest {
    @Test
    fun followsThePhoneClockVectors() {
        for (case in RepoFiles.vectors("revisions").items("phoneClock").map { it as JsonObject }) {
            var now = 0L
            val clock = LinkClock({ now })
            clock.newConnection()
            val offsets = case.items("pings").map { it as JsonObject }.map { ping ->
                now = ping.whole("nowMs")
                clock.onPing(ping.wholeOrNull("linkMs"))
                clock.offsetMs
            }
            assertEquals(case.text("name"), case.items("offsets").map { (it as JsonPrimitive).long }, offsets)
        }
    }

    @Test
    fun keepsTheOffsetAcrossConnectionsUntilANewPairing() {
        val saved = mutableListOf<Long>()
        val clock = LinkClock({ 1000 }, initialOffsetMs = 500, onOffset = saved::add)
        assertEquals(1500, clock.now())
        clock.newConnection()
        assertEquals(500, clock.offsetMs)
        clock.onPing(1550) // the first ping of a connection counts, however near
        assertEquals(550, clock.offsetMs)
        clock.reset()
        assertEquals(1000, clock.now())
        assertEquals(listOf(550L, 0L), saved)
    }
}
