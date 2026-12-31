package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Prefs
import com.areimel.quest3hud.link.docs.TimerState
import com.areimel.quest3hud.link.docs.Weather
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.sync.LinkClock
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject

data class ProfileChoice(val id: String, val name: String, val shipped: Boolean, val active: Boolean) {
    override fun toString() = "ProfileChoice($id)"
}

/** Every edit the phone's screens can make. A refusal throws `Refused`. */
class PhoneActions(documents: Documents, clock: LinkClock, places: PlaceSearch) {
    /** Equals `phoneOps` of the contract. */
    val ids: Set<String> get() = TODO("android-8")
    suspend fun invoke(id: String, input: JsonObject): JsonElement = TODO("android-8")

    suspend fun profiles(): List<ProfileChoice> = TODO("android-8")
    suspend fun activateProfile(id: String): Unit = TODO("android-8")

    suspend fun prefs(): Prefs = TODO("android-8")
    suspend fun setPrefs(change: (Prefs) -> Prefs): Prefs = TODO("android-8")

    suspend fun weather(): Weather = TODO("android-8")
    suspend fun searchPlaces(query: String): List<Place> = TODO("android-8")
    suspend fun setPlace(place: Place): Weather = TODO("android-8")
    suspend fun clearPlace(): Weather = TODO("android-8")
    suspend fun setUnit(unit: String): Weather = TODO("android-8")

    /** By name, ignoring case. */
    suspend fun noteLists(): List<NoteList> = TODO("android-8")
    suspend fun addLine(listId: String, text: String, isCheckbox: Boolean): NoteList = TODO("android-8")
    suspend fun setLine(listId: String, index: Int, text: String?, isCheckbox: Boolean?, done: Boolean?): NoteList =
        TODO("android-8")
    suspend fun toggleLine(listId: String, index: Int): NoteList = TODO("android-8")
    suspend fun removeLine(listId: String, index: Int): NoteList = TODO("android-8")
    suspend fun clearDone(listId: String): NoteList = TODO("android-8")

    suspend fun timer(): TimerState = TODO("android-8")
    suspend fun startTimer(): TimerState = TODO("android-8")
    suspend fun pauseTimer(): TimerState = TODO("android-8")
    suspend fun resetTimer(): TimerState = TODO("android-8")
    suspend fun acknowledgeTimer(): TimerState = TODO("android-8")
    suspend fun setTimerMode(mode: String): TimerState = TODO("android-8")
    suspend fun setCountdown(durationMs: Long, start: Boolean): TimerState = TODO("android-8")
    val timerPresets: List<Long> = Contract.TimerLimits.presetsMs
}
