package com.areimel.quest3hud.phone.ui.hud

import com.areimel.quest3hud.link.actions.PhoneActions
import com.areimel.quest3hud.link.actions.Place
import com.areimel.quest3hud.link.actions.ProfileChoice
import com.areimel.quest3hud.link.docs.Prefs
import com.areimel.quest3hud.link.docs.Weather
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.phone.ui.ScreenHolder
import com.areimel.quest3hud.phone.ui.watch
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/** `placeName` is null when no place is chosen. */
class HudModel(val profiles: List<ProfileChoice>, val prefs: Prefs, val unit: String, val placeName: String?)

fun hudModel(profiles: List<ProfileChoice>, prefs: Prefs, weather: Weather) =
    HudModel(profiles, prefs, weather.unit, weather.placeName.takeIf { weather.hasLocation })

/** `results` is null before the first search and after one is used; empty means nothing matched. */
data class PlaceSearchState(val searching: Boolean = false, val results: List<Place>? = null, val query: String = "") {
    /** The results, while the field still holds the text they were found for. */
    fun resultsFor(typed: String): List<Place>? = results.takeIf { typed.trim() == query }
}

class HudHolder(documents: Documents, private val actions: PhoneActions, scope: CoroutineScope) : ScreenHolder(scope) {
    val state: StateFlow<HudModel?> =
        documents.watch { hudModel(actions.profiles(), actions.prefs(), actions.weather()) }.held()

    private val found = MutableStateFlow(PlaceSearchState())
    val search: StateFlow<PlaceSearchState> = found.asStateFlow()

    fun activate(profileId: String): Job = edit { actions.activateProfile(profileId) }

    private val unsaved = MutableStateFlow(0)
    /** Goes up when a brightness did not save, so the slider goes back to the stored one. */
    val brightnessFailures: StateFlow<Int> = unsaved.asStateFlow()

    fun setBrightness(value: Double): Job = edit {
        var saved = false
        try {
            actions.setPrefs { it.copy(brightness = value) }
            saved = true
        } finally {
            if (!saved) unsaved.value++
        }
    }

    fun setPrefs(change: (Prefs) -> Prefs): Job = edit { actions.setPrefs(change) }

    fun setUnit(unit: String): Job = edit { actions.setUnit(unit) }

    fun clearPlace(): Job = edit { actions.clearPlace() }

    /** Sends the typed text to the place search. One search at a time. */
    fun searchPlaces(query: String): Job? {
        if (found.value.searching) return null
        found.value = PlaceSearchState(searching = true)
        return edit {
            var results: List<Place>? = null
            try {
                results = actions.searchPlaces(query)
            } finally {
                found.value = PlaceSearchState(results = results, query = if (results == null) "" else query.trim())
            }
        }
    }

    fun choose(place: Place): Job {
        val from = found.value
        return edit {
            actions.setPlace(place)
            // A search made while this one was saving keeps its results.
            found.compareAndSet(from, PlaceSearchState())
        }
    }
}
