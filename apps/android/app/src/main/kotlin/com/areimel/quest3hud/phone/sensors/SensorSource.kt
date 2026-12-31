package com.areimel.quest3hud.phone.sensors

/** One running platform listener. A source that the phone cannot serve simply never reports. */
internal interface SensorSource {
    fun start()
    fun stop()
}
