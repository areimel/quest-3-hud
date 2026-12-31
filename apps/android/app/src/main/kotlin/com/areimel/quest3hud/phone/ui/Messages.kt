// Which message is on screen. Plain Kotlin, tested on the JVM.
package com.areimel.quest3hud.phone.ui

import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.collectLatest

/**
 * A newer message takes the screen at once, so that the Undo shown is always for the last removal. `show`
 * returns true when the message's button was pressed.
 */
suspend fun Flow<Message>.showLatest(show: suspend (Message) -> Boolean) =
    collectLatest { message -> if (show(message)) message.action() }
