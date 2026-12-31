package com.areimel.quest3hud.phone.ui.hud

import com.areimel.quest3hud.link.actions.Place
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.phone.ui.HolderFixture
import kotlinx.coroutines.flow.first
import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test
import java.util.concurrent.CountDownLatch

class HudHolderTest {
    private val fixture = HolderFixture()
    private val holder = HudHolder(fixture.documents, fixture.actions, fixture.scope)

    @Test
    fun profilesKeepShippedOrderAndOneIsMarkedActive() = fixture.run {
        with(fixture) {
            val first = holder.state.await()
            assertEquals(Contract.shippedProfileIds, first.profiles.map { it.id })
            assertEquals(listOf(Contract.DEFAULT_PROFILE_ID), first.profiles.filter { it.active }.map { it.id })

            holder.activate("roam").join()
            val next = holder.state.await { model -> model.prefs.activeProfileId == "roam" }
            assertEquals(listOf("roam"), next.profiles.filter { it.active }.map { it.id })
            assertEquals(Contract.shippedProfileIds, next.profiles.map { it.id })
        }
    }

    @Test
    fun aSearchResultBecomesThePlaceAndCanBeCleared() = fixture.run {
        with(fixture) {
            assertNull(holder.state.await().placeName)
            places = listOf(Place("Oslo, Norway", 59.9, 10.7))
            holder.searchPlaces("Oslo")?.join()
            assertEquals(1, holder.search.value.results?.size)

            holder.choose(places.first()).join()
            holder.state.await { it.placeName == "Oslo, Norway" }
            assertNull(holder.search.value.results)

            holder.clearPlace().join()
            holder.state.await { it.placeName == null }
        }
    }

    @Test
    fun aFailedSearchShowsItsSentence() = fixture.run {
        fixture.offline = true
        holder.searchPlaces("Oslo")?.join()
        assertEquals("Could not reach the place search.", holder.messages.first().text)
        assertEquals(PlaceSearchState(), holder.search.value)
    }

    @Test
    fun aBrightnessThatDidNotSaveSendsTheSliderBack() = fixture.run {
        fixture.full = true
        holder.setBrightness(0.5).join()
        assertEquals(1, holder.brightnessFailures.value)
    }

    @Test
    fun resultsShowOnlyUnderTheTextTheyWereFoundFor() = fixture.run {
        fixture.places = listOf(Place("Oslo, Norway", 59.9, 10.7))
        holder.searchPlaces("Oslo")?.join()
        assertEquals(fixture.places, holder.search.value.resultsFor(" Oslo "))
        assertNull(holder.search.value.resultsFor("Bergen"))
    }

    @Test
    fun aSlowChoiceDoesNotClearANewerSearch() = fixture.run {
        val writing = CountDownLatch(1)
        val release = CountDownLatch(1)
        val oslo = Place("Oslo, Norway", 59.9, 10.7)
        val bergen = Place("Bergen, Norway", 60.4, 5.3)
        fixture.places = listOf(oslo)
        holder.searchPlaces("Oslo")?.join()

        fixture.beforeWrite = {
            writing.countDown()
            release.await()
        }
        val choice = holder.choose(oslo)
        writing.await()
        fixture.places = listOf(bergen)
        holder.searchPlaces("Bergen")?.join()
        release.countDown()
        choice.join()

        assertEquals(listOf(bergen), holder.search.value.results)
    }

    @Test
    fun aFailedWriteSaysSoInsteadOfThrowing() = fixture.run {
        fixture.full = true
        holder.setUnit("Fahrenheit").join()
        assertEquals("Could not save.", holder.messages.first().text)
    }
}
