// The phone's half of the timer rule for a moved link clock (protocol 6.2, 12.3).
package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.docs.DocumentCodec
import com.areimel.quest3hud.link.docs.TimerState
import com.areimel.quest3hud.link.store.Documents
import com.areimel.quest3hud.link.store.Revision
import com.areimel.quest3hud.link.store.compareRevisions
import com.areimel.quest3hud.link.wire.WireDoc

internal const val TIMER_DOC_ID = "timer"

/** As on the headset: how far link time may move before a timer's times are rewritten. */
private const val TIMER_SHIFT_MIN_MS = 1000L

private const val PHONE_PREFIX = "ph_"

/**
 * Rewrites a timer this phone made under the earlier link time, which was at `made`. Only one the
 * headset (holding `theirs`) lacks: the headset moves every timer it already has, and a move of
 * the phone's own clock must not change one that both hold.
 */
internal fun Documents.rebaseTimer(movedMs: Long, made: Revision, theirs: Revision?): Unit = exclusive {
    if (kotlin.math.abs(movedMs) <= TIMER_SHIFT_MIN_MS) return@exclusive
    val rev = row(TIMER_DOC_ID)?.rev ?: return@exclusive
    if (rev != made || !rev.d.startsWith(PHONE_PREFIX)) return@exclusive
    if (theirs != null && compareRevisions(rev, theirs) <= 0) return@exclusive
    val timer = get(TIMER_DOC_ID) as? TimerState ?: return@exclusive
    if (!timer.running && timer.alertDueUtcMs == 0L) return@exclusive

    fun moved(atMs: Long) = if (atMs == 0L) 0L else maxOf(0L, atMs + movedMs)
    val next = timer.copy(anchorUtcMs = moved(timer.anchorUtcMs), alertDueUtcMs = moved(timer.alertDueUtcMs))
    // An automatic change (`previous.t + 1`): an edit the headset made meanwhile still wins.
    applyRemote(listOf(WireDoc(TIMER_DOC_ID, Revision(rev.t + 1, rev.d), DocumentCodec.write(next), false)))
}
