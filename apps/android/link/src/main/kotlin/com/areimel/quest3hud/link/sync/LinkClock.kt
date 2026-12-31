package com.areimel.quest3hud.link.sync

/** Link time on the phone (protocol 12.3). */
class LinkClock(own: () -> Long, initialOffsetMs: Long = 0, onOffset: (Long) -> Unit = {}) {
    fun ownNow(): Long = TODO("android-6")
    fun now(): Long = TODO("android-6")
    fun onPing(linkMs: Long?): Unit = TODO("android-6")
    fun newConnection(): Unit = TODO("android-6")
    fun reset(): Unit = TODO("android-6")
    val offsetMs: Long get() = TODO("android-6")
}
