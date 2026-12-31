package com.areimel.quest3hud.phone.ui.status

import androidx.annotation.StringRes
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableLongStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.res.stringResource
import com.areimel.quest3hud.link.sync.LinkClock
import kotlinx.coroutines.delay

/** A string resource with its arguments, so that what a screen says is decided outside Compose. */
data class UiText(@param:StringRes val id: Int, val args: List<Any> = emptyList()) {
    constructor(@StringRes id: Int, vararg args: Any) : this(id, args.toList())
}

@Composable
internal fun UiText.text(): String = stringResource(id, *args.toTypedArray())

/** `read(clock)`, read again every second. */
@Composable
internal fun everySecond(clock: LinkClock, read: (LinkClock) -> Long): Long {
    var now by remember(clock) { mutableLongStateOf(read(clock)) }
    LaunchedEffect(clock) {
        while (true) {
            now = read(clock)
            delay(1000)
        }
    }
    return now
}
