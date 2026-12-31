// Preferences and the weather place (protocol 5.6), after packages/core/src/ops/{prefs,weather}.ts.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.Prefs
import com.areimel.quest3hud.link.docs.Profile
import com.areimel.quest3hud.link.docs.Shipped
import com.areimel.quest3hud.link.docs.Text
import com.areimel.quest3hud.link.docs.Weather
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Refused

/** The id as it is stored, of a profile of the wearer's own or a shipped one. */
private fun Documents.existingProfileId(id: String): String =
    list("profile").filterIsInstance<Profile>()
        .firstOrNull { Text.sameIgnoringCase(it.id, id) }?.id
        ?: if (Shipped.isShipped(id)) id.lowercase() else throw Refused("There is no profile with the id \"$id\".")

/** Writing untouched defaults would give them a revision that beats the headset's content. */
internal fun Documents.editPrefs(change: (Prefs) -> Prefs): Prefs = exclusive {
    val current = readPrefs()
    var wanted = change(current)
    if (wanted.activeProfileId != current.activeProfileId) {
        wanted = wanted.copy(activeProfileId = existingProfileId(wanted.activeProfileId))
    }
    val next = DocumentCodec.clean(wanted) as Prefs
    if (next != current) put(PREFS_ID, next)
    next
}

internal fun Documents.editWeather(change: (Weather) -> Weather): Weather = exclusive {
    val current = readWeather()
    val next = DocumentCodec.clean(change(current)) as Weather
    if (next != DocumentCodec.clean(current)) put(WEATHER_ID, next)
    next
}

internal fun requirePlace(place: Place) {
    if (place.placeName.length > Contract.PLACE_NAME_MAX_LENGTH || Text.trim(place.placeName).isEmpty()) {
        throw Refused("Give the place a name")
    }
    if (place.latitude !in -90.0..90.0 || place.longitude !in -180.0..180.0) {
        throw Refused("The place has no usable coordinates.")
    }
}

internal fun requireQuery(query: String) {
    if (query.length > Contract.PLACE_NAME_MAX_LENGTH || Text.trim(query).isEmpty()) {
        throw Refused("Give a place name to search for")
    }
}

internal fun requireUnit(unit: String) {
    if (unit !in Contract.temperatureUnits) throw Refused("The unit is Celsius or Fahrenheit.")
}
