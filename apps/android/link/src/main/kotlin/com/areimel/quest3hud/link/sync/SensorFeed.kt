package com.areimel.quest3hud.link.sync

import com.areimel.quest3hud.link.wire.LinkMessage
import com.areimel.quest3hud.link.wire.PhoneSensors
import com.areimel.quest3hud.link.wire.SensorsSub
import kotlinx.coroutines.CoroutineScope

/** Sends readings while the headset asks for them. */
class SensorFeed(sensors: PhoneSensors, clock: LinkClock, scope: CoroutineScope, send: (LinkMessage) -> Unit) {
    fun subscribe(sub: SensorsSub): Unit = TODO("android-6")
    suspend fun align(): Unit = TODO("android-6")
    fun stop(): Unit = TODO("android-6")
}
