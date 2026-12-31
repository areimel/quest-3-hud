// What the screens' state holders share. Plain Kotlin, tested on the JVM.
package com.areimel.quest3hud.phone.ui

import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Refused
import kotlin.coroutines.cancellation.CancellationException
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.Job
import kotlinx.coroutines.channels.Channel
import kotlinx.coroutines.channels.awaitClose
import kotlinx.coroutines.flow.Flow
import kotlinx.coroutines.flow.SharingStarted
import kotlinx.coroutines.flow.StateFlow
import kotlinx.coroutines.flow.callbackFlow
import kotlinx.coroutines.flow.conflate
import kotlinx.coroutines.flow.flowOn
import kotlinx.coroutines.flow.map
import kotlinx.coroutines.flow.receiveAsFlow
import kotlinx.coroutines.flow.stateIn
import kotlinx.coroutines.launch

/** Reads now and again after every change to the documents, off the main thread. */
fun <T> Documents.watch(read: suspend () -> T): Flow<T> = callbackFlow {
    val listening = onChange { _, _ -> trySend(Unit) }
    trySend(Unit)
    awaitClose { listening.close() }
}.conflate().map { read() }.flowOn(Dispatchers.IO)

/** A snackbar: `text` as given, else the string `textRes`; `actionRes` 0 means no button. */
class Message(val text: String? = null, val textRes: Int = 0, val actionRes: Int = 0, val action: () -> Unit = {})

const val SAVE_FAILED = "Could not save."

open class ScreenHolder(protected val scope: CoroutineScope) {
    private val outbox = Channel<Message>(Channel.BUFFERED)
    val messages: Flow<Message> = outbox.receiveAsFlow()

    /**
     * Runs one edit. A refusal, or a write that failed, goes to `onProblem` as a sentence; by default it
     * is shown. A failure's own message is dropped: it may hold data.
     */
    fun edit(
        onProblem: (String) -> Unit = { show(Message(text = it)) },
        block: suspend () -> Unit,
    ): Job = scope.launch {
        try {
            block()
        } catch (e: CancellationException) {
            throw e
        } catch (e: Refused) {
            onProblem(e.message.orEmpty())
        } catch (e: Exception) {
            onProblem(SAVE_FAILED)
        }
    }

    protected fun show(message: Message) {
        outbox.trySend(message)
    }

    /** Listens to the documents only while a screen collects. Null until the first read. */
    protected fun <T> Flow<T>.held(): StateFlow<T?> = stateIn(scope, SharingStarted.WhileSubscribed(), null)
}
