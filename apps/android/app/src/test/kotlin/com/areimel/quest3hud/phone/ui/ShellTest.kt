package com.areimel.quest3hud.phone.ui

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import kotlin.math.pow

class ShellTest {
    @Test
    fun startsOnPairUntilAHeadsetIsPaired() {
        assertEquals(Tab.PAIR, startTab(null))
        assertEquals(Tab.STATUS, startTab("Quest 3"))
    }

    @Test
    fun backGoesToStatusThenLeaves() {
        for (tab in Tab.entries - Tab.STATUS) assertEquals(Tab.STATUS, backTarget(tab))
        assertNull(backTarget(Tab.STATUS))
    }

    @Test
    fun textColoursContrastWithEveryBackground() {
        val texts = listOf(Palette.TEXT, Palette.MUTED, Palette.PRIMARY, Palette.LIVE, Palette.ALERT)
        val grounds = listOf(Palette.BACKGROUND, Palette.SURFACE, Palette.SURFACE_HIGH)
        for (text in texts) for (ground in grounds) assertTrue(contrast(text, ground) >= 4.5)
        assertTrue(contrast(Palette.TEXT, Palette.CONTAINER) >= 4.5)
        assertTrue(contrast(Palette.BACKGROUND, Palette.PRIMARY) >= 4.5)
    }

    private fun luminance(argb: Long): Double {
        fun channel(shift: Int): Double {
            val c = ((argb shr shift) and 0xFF) / 255.0
            return if (c <= 0.04045) c / 12.92 else ((c + 0.055) / 1.055).pow(2.4)
        }
        return 0.2126 * channel(16) + 0.7152 * channel(8) + 0.0722 * channel(0)
    }

    private fun contrast(a: Long, b: Long): Double {
        val (low, high) = listOf(luminance(a), luminance(b)).sorted()
        return (high + 0.05) / (low + 0.05)
    }
}
