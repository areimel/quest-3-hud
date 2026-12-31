package com.areimel.quest3hud.link.pair

sealed interface PairUriResult {
    /** `kind` is `pc` or `phone`; `name` is empty when unknown. */
    class Ok(
        val addresses: List<String>, val port: Int, val deviceId: String, val name: String,
        val secret: ByteArray, val kind: String,
    ) : PairUriResult

    /** `not-pairing`, `version-unsupported` or `invalid`. */
    data class Failed(val reason: String) : PairUriResult
}

/** The QR payload of protocol 3.2. */
object PairUri {
    fun build(addresses: List<String>, port: Int, deviceId: String, name: String, secret: ByteArray): String = TODO("android-2")
    fun parse(uri: String): PairUriResult = TODO("android-2")
}
