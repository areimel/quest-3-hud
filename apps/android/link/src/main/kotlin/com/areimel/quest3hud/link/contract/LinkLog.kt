package com.areimel.quest3hud.link.contract

/** Takes ids, codes and counts only: never a secret, code, proof, body or location. */
interface LinkLog {
    fun info(message: String)
    fun warn(message: String)

    object None : LinkLog {
        override fun info(message: String) = Unit
        override fun warn(message: String) = Unit
    }
}
