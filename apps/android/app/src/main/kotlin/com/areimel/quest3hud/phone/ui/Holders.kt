// The Android side of the state holders: where they live, and how their messages show.
package com.areimel.quest3hud.phone.ui

import androidx.compose.material3.SnackbarDuration
import androidx.compose.material3.SnackbarHostState
import androidx.compose.material3.SnackbarResult
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.platform.LocalContext
import androidx.lifecycle.ViewModel
import androidx.lifecycle.viewModelScope
import androidx.lifecycle.viewmodel.compose.viewModel
import androidx.lifecycle.viewmodel.initializer
import androidx.lifecycle.viewmodel.viewModelFactory
import kotlinx.coroutines.CoroutineScope

val LocalSnackbar = staticCompositionLocalOf<SnackbarHostState> { error("No snackbar host") }

class HolderViewModel<T : ScreenHolder>(build: (CoroutineScope) -> T) : ViewModel() {
    val holder: T = build(viewModelScope)
}

/** The screen's holder, kept across rotation; its edits run in the view model's scope. */
@Composable
fun <T : ScreenHolder> rememberHolder(key: String, build: (CoroutineScope) -> T): T =
    viewModel<HolderViewModel<T>>(
        key = key,
        factory = viewModelFactory { initializer { HolderViewModel(build) } },
    ).holder

@Composable
fun ShowMessages(holder: ScreenHolder) {
    val snackbar = LocalSnackbar.current
    val context = LocalContext.current
    LaunchedEffect(holder) {
        holder.messages.collect { message ->
            val action = if (message.actionRes == 0) null else context.getString(message.actionRes)
            val result = snackbar.showSnackbar(
                message = message.text ?: context.getString(message.textRes),
                actionLabel = action,
                duration = if (action == null) SnackbarDuration.Short else SnackbarDuration.Long,
            )
            if (result == SnackbarResult.ActionPerformed) message.action()
        }
    }
}
