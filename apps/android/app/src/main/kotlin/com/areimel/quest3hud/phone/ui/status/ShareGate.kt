package com.areimel.quest3hud.phone.ui.status

import androidx.lifecycle.ViewModel
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow

/**
 * The one question before the first share. A view model, so that the action waiting on the answer is still
 * there after a rotation.
 */
internal class ShareGate : ViewModel() {
    private val asking = MutableStateFlow(false)
    /** The sentence that says why is showing. */
    val explaining: StateFlow<Boolean> = asking.asStateFlow()

    private var waiting: (() -> Unit)? = null
    private var record: (() -> Unit)? = null

    /** Runs `action` now, or keeps it until [answered]. `markAsked` records that the question was answered. */
    fun run(granted: Boolean, asked: Boolean, markAsked: () -> Unit, action: () -> Unit) {
        if (granted || asked) return action()
        record = markAsked
        waiting = action
        asking.value = true
    }

    /** The sentence is done with; the system's question may follow. */
    fun explained() {
        asking.value = false
    }

    /** After either answer, or "Not now". */
    fun answered() {
        explained()
        record?.invoke()
        record = null
        waiting?.invoke()
        waiting = null
    }
}
