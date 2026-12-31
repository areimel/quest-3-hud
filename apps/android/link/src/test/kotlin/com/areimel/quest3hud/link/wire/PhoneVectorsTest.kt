package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.RepoFiles
import kotlinx.serialization.json.jsonArray
import kotlinx.serialization.json.jsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Test

/** The phone cases of `packages/schema/vectors/handshake.json` (`phoneMessages`): challenge, welcome and ping. */
class PhoneVectorsTest {
    @Test
    fun phoneMessagesReadAsTheirVectorSaysOk() {
        val cases = RepoFiles.vectors("handshake").getValue("phoneMessages").jsonArray
        for (case in cases) {
            val obj = case.jsonObject
            val name = (obj.getValue("name") as JsonPrimitive).content
            val ok = (obj.getValue("ok") as JsonPrimitive).content == "true"
            val read = LinkCodec.read(obj.getValue("message").toString(), 1048576)
            if (ok) {
                assertEquals(name, true, read is Incoming.Message)
            } else {
                assertEquals(name, Incoming.Bad("bad-message"), read)
            }
        }
    }
}
