package com.areimel.quest3hud.phone

import java.util.concurrent.Executor

/** An exception on a bare executor thread ends the app, as a write to full storage would. */
fun Executor.guarded(onFailure: (String) -> Unit, task: () -> Unit) = execute {
    try {
        task()
    } catch (e: Exception) {
        onFailure(e.javaClass.simpleName)
    }
}
