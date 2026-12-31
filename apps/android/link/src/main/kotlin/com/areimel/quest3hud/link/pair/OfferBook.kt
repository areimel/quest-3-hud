package com.areimel.quest3hud.link.pair

class Offer(val secret: ByteArray, val code: String, val codeSalt: ByteArray, val codeKey: ByteArray, val expiresAtMs: Long)

/** The one open pairing offer. `create` derives the code key, which blocks. */
class OfferBook(now: () -> Long, fixedCode: String? = null) {
    fun create(): Offer = TODO("android-2")
    fun current(): Offer? = TODO("android-2")
    fun codeLocked(): Boolean = TODO("android-2")
    fun wrongCode(): Int = TODO("android-2")
    fun use(): Offer? = TODO("android-2")
    fun cancel(): Unit = TODO("android-2")
}
