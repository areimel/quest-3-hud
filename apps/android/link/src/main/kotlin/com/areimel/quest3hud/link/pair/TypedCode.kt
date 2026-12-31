package com.areimel.quest3hud.link.pair

import com.areimel.quest3hud.link.contract.Contract

/** The code the wearer types (protocol 3.3). */
object TypedCode {
    private val alphabet = Contract.CODE_ALPHABET

    /** Normalised: no hyphen. */
    fun random(): String = buildString {
        repeat(Contract.CODE_LENGTH) { append(alphabet[Crypto.randomIndex(alphabet.length)]) }
    }

    /** Uppercase, no spaces or hyphens, O as 0, I and L as 1. Null unless that leaves a whole code. */
    fun normalise(typed: String): String? {
        val code = buildString {
            for (char in typed) {
                if (char == ' ' || char == '-') continue
                // ASCII only: a locale or Unicode rule must not turn another character into a code one.
                append(
                    when (val upper = if (char in 'a'..'z') char - 32 else char) {
                        'O' -> '0'
                        'I', 'L' -> '1'
                        else -> upper
                    },
                )
            }
        }
        return code.takeIf { it.length == Contract.CODE_LENGTH && it.all { c -> c in alphabet } }
    }

    /** A normalised code as shown: `7K3M-9QXT`. */
    fun format(code: String): String {
        val half = Contract.CODE_LENGTH / 2
        return "${code.take(half)}-${code.drop(half)}"
    }
}
