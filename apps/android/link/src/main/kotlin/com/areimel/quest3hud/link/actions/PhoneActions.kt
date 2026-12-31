package com.areimel.quest3hud.link.actions

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.docs.NoteLine
import com.areimel.quest3hud.link.docs.NoteList
import com.areimel.quest3hud.link.docs.Prefs
import com.areimel.quest3hud.link.docs.TimerState
import com.areimel.quest3hud.link.docs.Weather
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Refused
import com.areimel.quest3hud.link.sync.LinkClock
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonObject

data class ProfileChoice(val id: String, val name: String, val shipped: Boolean, val active: Boolean) {
    override fun toString() = "ProfileChoice($id)"
}

/** Every edit the phone's screens can make. A refusal throws `Refused`. */
class PhoneActions(
    private val documents: Documents,
    private val clock: LinkClock,
    private val places: PlaceSearch,
) {
    /** Equals `phoneOps` of the contract. */
    val ids: Set<String> get() = operations.keys

    private val operations by lazy { phoneOperations(this, documents, clock) }

    /** Runs one operation by its id, with the PC operation's input and output. */
    suspend fun invoke(id: String, input: JsonObject): JsonElement = runOperation(operations, id, input)

    private suspend fun <T> io(block: Documents.() -> T): T = withContext(Dispatchers.IO) { documents.block() }

    suspend fun profiles(): List<ProfileChoice> = io { readLibrary().let { it.entries.map(it::choice) } }
    suspend fun activateProfile(id: String): Unit = io<Unit> { activate(id) }

    suspend fun prefs(): Prefs = io { readPrefs() }
    suspend fun setPrefs(change: (Prefs) -> Prefs): Prefs = io { editPrefs(change) }

    suspend fun weather(): Weather = io { readWeather() }

    suspend fun searchPlaces(query: String): List<Place> {
        requireQuery(query)
        return places.search(query)
    }

    suspend fun setPlace(place: Place): Weather {
        requirePlace(place)
        return io {
            editWeather {
                it.copy(
                    placeName = place.placeName, latitude = place.latitude, longitude = place.longitude,
                    hasLocation = true,
                )
            }
        }
    }

    suspend fun clearPlace(): Weather = io { editWeather { it.copy(hasLocation = false) } }

    suspend fun setUnit(unit: String): Weather {
        requireUnit(unit)
        return io { editWeather { it.copy(unit = unit) } }
    }

    /** By name, ignoring case. */
    suspend fun noteLists(): List<NoteList> = io { readLists() }
    suspend fun addLine(listId: String, text: String, isCheckbox: Boolean): NoteList =
        io { insertLine(listId, text, isCheckbox, null) }
    suspend fun setLine(listId: String, index: Int, text: String?, isCheckbox: Boolean?, done: Boolean?): NoteList =
        io { changeLine(listId, index, text, isCheckbox, done) }
    suspend fun toggleLine(listId: String, index: Int): NoteList = io { flipLine(listId, index) }
    suspend fun removeLine(listId: String, index: Int): NoteList = io { dropLine(listId, index) }
    suspend fun clearDone(listId: String): NoteList = io { dropDone(listId) }

    // The screen's edits: a list by its exact id, a line by what the owner saw.
    suspend fun addLineById(listId: String, text: String, isCheckbox: Boolean): NoteList =
        io { insertLine(listId, text, isCheckbox, null, Documents::listById) }
    suspend fun clearDoneById(listId: String): NoteList = io { dropDone(listId, Documents::listById) }
    suspend fun changeSeenLine(listId: String, seen: SeenLine, change: LineChange): LineAt =
        io { editSeenLine(listId, seen, change) }
    suspend fun putBackLine(listId: String, index: Int, line: NoteLine): NoteList =
        io { reinsertLine(listId, index, line) }

    suspend fun createList(name: String): NoteList = io { addList(name) }
    suspend fun renameList(listId: String, name: String): NoteList = io { renameNoteList(listId, name) }
    suspend fun deleteList(listId: String): NoteList = io { deleteNoteList(listId) }

    /** For a screen, which knows the id: a list that is gone must not be found again by a name like its id. */
    suspend fun renameListById(listId: String, name: String): NoteList =
        io { renameNoteList(listId, name, Documents::listById) }
    suspend fun deleteListById(listId: String): NoteList = io { deleteNoteList(listId, Documents::listById) }

    suspend fun timer(): TimerState = io { readTimer() }
    suspend fun startTimer(): TimerState = timerEdit(TimerEngine::start)
    suspend fun pauseTimer(): TimerState = timerEdit(TimerEngine::pause)
    suspend fun resetTimer(): TimerState = timerEdit(TimerEngine::reset)
    suspend fun acknowledgeTimer(): TimerState = timerEdit(TimerEngine::acknowledge)

    suspend fun setTimerMode(mode: String): TimerState {
        requireMode(mode)
        return timerEdit { timer, now -> TimerEngine.setMode(timer, now, mode) }
    }

    suspend fun setCountdown(durationMs: Long, start: Boolean): TimerState {
        requireLength(durationMs)
        return timerEdit { timer, now -> TimerEngine.setCountdown(timer, now, durationMs, start) }
    }

    val timerPresets: List<Long> = Contract.TimerLimits.presetsMs

    private suspend fun timerEdit(action: (TimerState, Long) -> TimerEdit): TimerState =
        io { editTimer(clock.now(), action) }

    private fun requireMode(mode: String) {
        if (mode !in Contract.timerModes) throw Refused("There is no timer mode \"$mode\".")
    }
}
