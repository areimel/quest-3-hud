// What a holder keeps through process death. Plain Kotlin, so that the tests can stand in for it.
package com.areimel.quest3hud.phone.ui

/** Takes what a Bundle takes: text, numbers, booleans and null. */
interface SavedValues {
    operator fun get(key: String): Any?
    operator fun set(key: String, value: Any?)
}

class MapSavedValues : SavedValues {
    private val values = HashMap<String, Any?>()
    override fun get(key: String): Any? = values[key]
    override fun set(key: String, value: Any?) {
        values[key] = value
    }
}
