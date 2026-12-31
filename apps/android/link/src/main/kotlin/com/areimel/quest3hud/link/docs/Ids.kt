package com.areimel.quest3hud.link.docs

import com.areimel.quest3hud.link.wire.WireDoc

object Ids {
    data class DocId(val kind: String, val key: String?)

    /** All six kinds of the protocol. */
    fun parse(id: String): DocId? = TODO("android-4")
    fun isDevice(id: String, prefix: String? = null): Boolean = TODO("android-4")

    /** `ph_` and 16 hex digits. */
    fun newDeviceId(): String = TODO("android-4")

    val sendOrder: Comparator<WireDoc> get() = TODO("android-4")
    val applyOrder: Comparator<WireDoc> get() = TODO("android-4")
}
