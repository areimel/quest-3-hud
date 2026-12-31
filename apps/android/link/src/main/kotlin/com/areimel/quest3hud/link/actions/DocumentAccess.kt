// The stored documents the actions edit, each read with its default. Call inside `exclusive` to edit.
package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.docs.Defaults
import com.areimel.quest3hud.link.docs.DocBody
import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.Prefs
import com.areimel.quest3hud.link.docs.TimerState
import com.areimel.quest3hud.link.docs.Weather
import com.areimel.quest3hud.link.store.DocChange
import com.areimel.quest3hud.link.store.Documents

internal const val PREFS_ID = "prefs"
internal const val WEATHER_ID = "weather"
internal const val TIMER_ID = "timer"

internal fun Documents.readPrefs(): Prefs = DocumentCodec.clean(get(PREFS_ID) as? Prefs ?: Defaults.prefs()) as Prefs
internal fun Documents.readWeather(): Weather = get(WEATHER_ID) as? Weather ?: Defaults.weather()
internal fun Documents.readTimer(): TimerState = get(TIMER_ID) as? TimerState ?: Defaults.timer()

internal fun Documents.put(id: String, body: DocBody) {
    commit(listOf(DocChange.Put(id, body)))
}
