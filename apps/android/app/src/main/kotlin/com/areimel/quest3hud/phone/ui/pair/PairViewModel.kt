package com.areimel.quest3hud.phone.ui.pair

import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import com.areimel.quest3hud.phone.Sharing
import kotlin.coroutines.cancellation.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.flow.MutableStateFlow
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.asStateFlow
import kotlinx.coroutines.launch

data class PairWork(val busy: Boolean = false, val failed: Boolean = false, val saveFailed: Boolean = false)

/** What the Pair screen's buttons do. `testScope` replaces the view model's scope. */
class PairViewModel(private val sharing: Sharing, testScope: CoroutineScope? = null) : ViewModel() {
    private val scope = testScope ?: viewModelScope

    private val state = MutableStateFlow(PairWork())
    val work: StateFlow<PairWork> = state.asStateFlow()

    /** Also turns sharing on. Making the code takes a moment. */
    fun showCode() {
        if (state.value.busy) return
        state.value = PairWork(busy = true)
        scope.launch {
            state.value = try {
                sharing.start()
                sharing.startPairing()
                PairWork()
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                PairWork(failed = true)
            }
        }
    }

    fun cancel() = sharing.cancelPairing()

    fun forget() {
        state.value = state.value.copy(saveFailed = false)
        scope.launch {
            try {
                sharing.forget()
            } catch (e: CancellationException) {
                throw e
            } catch (e: Exception) {
                state.value = state.value.copy(saveFailed = true)
            }
        }
    }
}
