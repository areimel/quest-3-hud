package com.areimel.quest3hud.phone.ui.status

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.phone.SensorController
import com.areimel.quest3hud.phone.Sharing
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.flow.update
import kotlinx.coroutines.launch

enum class AlignState { IDLE, BUSY, SENT, NOT_SENT }

/** The Status screen's own state and what its controls do. `testScope` replaces the view model's scope. */
class StatusViewModel(
    private val sharing: Sharing,
    private val sensors: SensorController,
    testScope: CoroutineScope? = null,
) : ViewModel() {
    private val scope = testScope ?: viewModelScope

    private val alignment = MutableStateFlow(AlignState.IDLE)
    val align: StateFlow<AlignState> = alignment.asStateFlow()

    private val refused = MutableStateFlow(emptySet<SensorGroup>())
    /** Groups whose permission was refused for good. */
    val blocked: StateFlow<Set<SensorGroup>> = refused.asStateFlow()

    fun setSharing(on: Boolean) {
        alignment.value = AlignState.IDLE
        if (on) sharing.start() else sharing.stop()
    }

    /** True when the permission has to be asked first; the switch stays off until it is answered. */
    fun toggle(group: SensorGroup, on: Boolean, held: Permissions): Boolean {
        if (on && !held.allows(group)) return true
        sensors.setEnabled(group, on)
        return false
    }

    /** `canAskAgain` is whether Android would still explain the request (the rationale flag). */
    fun answered(group: SensorGroup, held: Permissions, canAskAgain: Boolean) {
        val granted = held.allows(group)
        if (granted) sensors.setEnabled(group, true)
        refused.update { if (granted || canAskAgain) it - group else it + group }
        permissionsChanged()
    }

    /** After any answer, and on every return to the screen (the settings may have changed). */
    fun resumed(held: Permissions) {
        refused.update { set -> set.filterNot(held::allows).toSet() }
        permissionsChanged()
    }

    fun permissionsChanged() {
        sensors.permissionsChanged()
        sharing.permissionsChanged()
    }

    fun align() {
        if (alignment.value == AlignState.BUSY) return
        alignment.value = AlignState.BUSY
        scope.launch {
            alignment.value = if (sharing.align()) AlignState.SENT else AlignState.NOT_SENT
        }
    }
}
