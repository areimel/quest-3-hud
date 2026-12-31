package com.areimel.quest3hud.link.sync

import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Job
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

/** One restartable deadline. Cancelling the scope stops it. */
internal class Countdown(
    private val scope: CoroutineScope,
    private val ms: Long,
    private val expired: suspend () -> Unit,
) {
    private var job: Job? = null

    @Synchronized
    fun restart() {
        job?.cancel()
        job = scope.launch {
            delay(ms)
            expired()
        }
    }

    @Synchronized
    fun stop() {
        job?.cancel()
        job = null
    }
}
