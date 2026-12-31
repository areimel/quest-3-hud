// The pairing offer (protocol 3.1): at most one, held in memory only. Its secret and code
// never go into a log or an error.
package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.contract.Contract

class Offer(val secret: ByteArray, val code: String, val codeSalt: ByteArray, val codeKey: ByteArray, val expiresAtMs: Long)

/**
 * The one open pairing offer. `create` derives the code key, which blocks. Thread-safe: every method
 * holds this object's monitor, so a caller may also `synchronized` on it to make several calls one step.
 */
class OfferBook(private val now: () -> Long, fixedCode: String? = null) {
    private val fixed: String? =
        fixedCode?.let { requireNotNull(TypedCode.normalise(it)) { "the fixed code is not a whole code" } }
    private var offer: Offer? = null
    private var used = false
    private var attemptsLeft = 0

    /** A new offer, replacing any earlier one. */
    @Synchronized
    fun create(): Offer {
        val code = fixed ?: TypedCode.random()
        val codeSalt = Crypto.randomBytes(Contract.CODE_SALT_BYTES)
        val made = Offer(
            secret = Crypto.randomBytes(Contract.PAIRING_SECRET_BYTES),
            code = code,
            codeSalt = codeSalt,
            codeKey = Crypto.deriveCodeKey(code, codeSalt),
            expiresAtMs = now() + Contract.OFFER_LIFETIME_MS,
        )
        offer = made
        used = false
        attemptsLeft = Contract.CODE_MAX_ATTEMPTS
        return made
    }

    /** The offer that can still be used: not expired, used or cancelled. */
    @Synchronized
    fun current(): Offer? = offer?.takeIf { !used && now() < it.expiresAtMs }

    @Synchronized
    fun codeLocked(): Boolean = attemptsLeft <= 0

    /** Counts one wrong typed code and returns how many tries are left. */
    @Synchronized
    fun wrongCode(): Int {
        attemptsLeft = maxOf(0, attemptsLeft - 1)
        return attemptsLeft
    }

    /** Ends the offer by a successful pairing; null when there was none left to end. */
    @Synchronized
    fun use(): Offer? = current()?.also { used = true }

    @Synchronized
    fun cancel() {
        offer = null
    }
}
