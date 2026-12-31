package com.areimel.quest3hud.link.wire

import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.contract.parseJson
import com.areimel.quest3hud.link.store.Revision
import kotlinx.serialization.json.JsonObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

class LinkCodecTest {
    private val nonce = "A".repeat(43)
    private val proof = "B".repeat(43)
    private val rev = """{"t":1798675200000,"d":"hs_0011223344556677"}"""
    private val max = Contract.MAX_MESSAGE_BYTES

    /** One valid message of each type this phone reads, with every field. */
    private val samples: Map<String, String> = mapOf(
        "hello" to """{"type":"hello","protocolMin":1,"protocolMax":1,"mode":"pair-qr","deviceId":"hs_0011223344556677","deviceName":"Quest 3","appVersion":"0.1.0","nonce":"$nonce"}""",
        "challenge" to """{"type":"challenge","protocol":1,"pcId":"ph_8899aabbccddeeff","pcName":"Pixel 9","nonce":"$nonce","codeSalt":"${"C".repeat(22)}","kind":"phone"}""",
        "auth" to """{"type":"auth","proof":"$proof"}""",
        "welcome" to """{"type":"welcome","proof":"$proof","addresses":["192.168.43.1","10.0.0.5"],"port":47800,"appVersion":"0.1.0","docKinds":["notes"]}""",
        "ping" to """{"type":"ping","sentMs":1798675200000,"linkMs":1798675200500}""",
        "pong" to """{"type":"pong","sentMs":1798675200000,"pcMs":1798675200012}""",
        "sync.manifest" to """{"type":"sync.manifest","docs":{"timer":$rev,"notes/bench":{"t":0,"d":"ph_8899aabbccddeeff"}}}""",
        "sync.docs" to """{"type":"sync.docs","seq":3,"docs":[{"id":"notes/bench","rev":$rev,"body":{"id":"bench"}},{"id":"timer","rev":$rev,"deleted":true}]}""",
        "sync.done" to """{"type":"sync.done","count":12}""",
        "sync.reject" to """{"type":"sync.reject","seq":3,"docs":[{"id":"notes/bench","rev":$rev,"code":"limit","message":"lines: more than 30"}]}""",
        "sync.ack" to """{"type":"sync.ack","seq":3}""",
        "unpair" to """{"type":"unpair"}""",
        "error" to """{"type":"error","code":"bad-proof","message":"The proof was wrong.","attemptsLeft":2}""",
    )

    /** The fields each type needs: removing any one gives bad-message (protocol 9). */
    private val required: Map<String, List<String>> = mapOf(
        "hello" to listOf("protocolMin", "protocolMax", "mode", "deviceId", "deviceName", "appVersion", "nonce"),
        "challenge" to listOf("protocol", "pcId", "pcName", "nonce"),
        "auth" to listOf("proof"),
        "welcome" to listOf("proof", "addresses", "port", "appVersion"),
        "ping" to listOf("sentMs"),
        "pong" to listOf("sentMs", "pcMs"),
        "sync.manifest" to listOf("docs"),
        "sync.docs" to listOf("seq", "docs"),
        "sync.done" to listOf("count"),
        "sync.reject" to listOf("seq", "docs"),
        "sync.ack" to listOf("seq"),
        "error" to listOf("code", "message"),
    )

    private fun read(text: String) = LinkCodec.read(text, max)

    private fun objectOf(text: String): JsonObject = checkNotNull(parseJson(text) as? JsonObject)

    private fun withField(text: String, key: String, value: String): String =
        objectOf(text).toMutableMap().also { it[key] = parseJson(value)!! }.let { JsonObject(it).toString() }

    private fun withoutField(text: String, key: String): String =
        JsonObject(objectOf(text).filterKeys { it != key }).toString()

    @Test
    fun everyMessageReadsAndWritesBack() {
        for ((type, text) in samples) {
            val message = (read(text) as Incoming.Message).message
            val written = LinkCodec.write(message)
            assertEquals("round trip of $type", message, (read(written) as Incoming.Message).message)
        }
    }

    @Test
    fun aChallengeWrittenByThePhoneNamesItsKind() {
        val challenge = Challenge(1, "ph_8899aabbccddeeff", "Pixel 9", nonce, null)
        val json = objectOf(LinkCodec.write(challenge))
        assertEquals("phone", (json["kind"] as kotlinx.serialization.json.JsonPrimitive).content)
    }

    @Test
    fun aWelcomeWrittenByThePhoneListsItsKinds() {
        val written = objectOf(LinkCodec.write(Welcome(proof, listOf("192.168.43.1"), 47800, "0.1.0")))
        val kinds = written["docKinds"] as kotlinx.serialization.json.JsonArray
        assertEquals(Contract.phoneDocumentKinds, kinds.map { (it as kotlinx.serialization.json.JsonPrimitive).content })
    }

    @Test
    fun writingLeavesOutNullFields() {
        val text = LinkCodec.write(Ping(1798675200000, null))
        assertEquals("""{"type":"ping","sentMs":1798675200000}""", text)
    }

    @Test
    fun aRequiredFieldMissingIsBadMessage() {
        for ((type, keys) in required) {
            for (key in keys) {
                assertEquals("$type without $key", Incoming.Bad("bad-message"), read(withoutField(samples.getValue(type), key)))
            }
        }
    }

    @Test
    fun unknownFieldsAreIgnored() {
        for ((type, text) in samples) {
            val extra = withField(text, "extraField", """{"x":1}""")
            assertEquals("$type with an extra field", read(text), read(extra))
        }
    }

    @Test
    fun anUnknownTypeIsIgnored() {
        assertEquals(Incoming.Ignored, read("""{"type":"gossip","anything":true}"""))
    }

    @Test
    fun aKnownTypeThisPhoneNeverReadsIsIgnored() {
        assertEquals(Incoming.Ignored, read("""{"type":"pictures.want","ids":[]}"""))
        assertEquals(Incoming.Ignored, read("""{"type":"sensors.data","v":1,"atMs":1}"""))
        assertEquals(Incoming.Ignored, read("""{"type":"sensors.align","atMs":1}"""))
    }

    @Test
    fun notJsonNotAnObjectOrNoTypeIsBad() {
        assertEquals(Incoming.Bad("bad-message"), read("not json"))
        assertEquals(Incoming.Bad("bad-message"), read("[1,2]"))
        assertEquals(Incoming.Bad("bad-message"), read("""{"sentMs":1}"""))
        assertEquals(Incoming.Bad("bad-message"), read("""{"type":5}"""))
        assertEquals(Incoming.Bad("bad-message"), read("""{"type":null}"""))
    }

    @Test
    fun overTheSizeLimitIsTooLarge() {
        val text = """{"type":"sync.ack","seq":1}"""
        assertEquals(Incoming.Bad("too-large"), LinkCodec.read(text, text.length - 1))
        assertEquals(Incoming.Message(SyncAck(1)), LinkCodec.read(text, text.length))
    }

    @Test
    fun sizeIsCountedInUtf8Bytes() {
        val text = """{"type":"hello","deviceName":"é"}"""
        val bytes = text.toByteArray(Charsets.UTF_8).size
        assertEquals(Incoming.Bad("too-large"), LinkCodec.read(text, bytes - 1))
    }

    @Test
    fun nullIsAbsent() {
        val withNull = withField(samples.getValue("ping"), "linkMs", "null")
        assertEquals(Incoming.Message(Ping(1798675200000, null)), read(withNull))
    }

    @Test
    fun aRepeatedDocumentIdIgnoringCaseIsBad() {
        val text = """{"type":"sync.docs","seq":1,"docs":[
            {"id":"notes/Bench","rev":$rev,"body":{}},{"id":"notes/bench","rev":$rev,"body":{}}]}"""
        assertEquals(Incoming.Bad("bad-message"), read(text))
    }

    @Test
    fun fiftyOneDocumentsIsBad() {
        val docs = (1..51).joinToString(",") { """{"id":"notes/n$it","rev":$rev,"body":{}}""" }
        assertEquals(Incoming.Bad("bad-message"), read("""{"type":"sync.docs","seq":1,"docs":[$docs]}"""))
        val fifty = (1..50).joinToString(",") { """{"id":"notes/n$it","rev":$rev,"body":{}}""" }
        assertTrue(read("""{"type":"sync.docs","seq":1,"docs":[$fifty]}""") is Incoming.Message)
    }

    @Test
    fun aDocumentNeedsExactlyOneOfBodyOrDeleted() {
        val neither = """{"type":"sync.docs","seq":1,"docs":[{"id":"timer","rev":$rev}]}"""
        val both = """{"type":"sync.docs","seq":1,"docs":[{"id":"timer","rev":$rev,"body":{},"deleted":true}]}"""
        val falseWithoutBody = """{"type":"sync.docs","seq":1,"docs":[{"id":"timer","rev":$rev,"deleted":false}]}"""
        val falseWithBody = """{"type":"sync.docs","seq":1,"docs":[{"id":"timer","rev":$rev,"body":{},"deleted":false}]}"""
        assertEquals(Incoming.Bad("bad-message"), read(neither))
        assertEquals(Incoming.Bad("bad-message"), read(both))
        assertEquals(Incoming.Bad("bad-message"), read(falseWithoutBody))
        assertTrue(read(falseWithBody) is Incoming.Message)
    }

    @Test
    fun unquotedGarbageInANumberFieldIsBad() {
        assertEquals(Incoming.Bad("bad-message"), read("""{"type":"sync.ack","seq":foo}"""))
        assertEquals(Incoming.Bad("bad-message"), read("""{"type":"sync.ack","seq":1.5}"""))
        assertEquals(Incoming.Bad("bad-message"), read("""{"type":"sync.ack","seq":"1"}"""))
    }

    @Test
    fun deepNestingDoesNotCrash() {
        val nested = "[".repeat(100000) + "]".repeat(100000)
        val text = """{"type":"sync.docs","seq":1,"docs":[{"id":"timer","rev":$rev,"body":$nested}]}"""
        assertEquals(Incoming.Bad("bad-message"), read(text))
    }

    @Test
    fun unknownErrorCodeIsBad() {
        assertEquals(Incoming.Bad("bad-message"), read("""{"type":"error","code":"gone","message":"x"}"""))
    }

    @Test
    fun deviceIdsKeepTheirPrefixes() {
        assertEquals(Incoming.Bad("bad-message"), read("""{"type":"hello","protocolMin":1,"protocolMax":1,"mode":"pair-qr","deviceId":"pc_0011223344556677","deviceName":"x","appVersion":"x","nonce":"$nonce"}"""))
        assertEquals(Incoming.Bad("bad-message"), read("""{"type":"sync.manifest","docs":{"timer":{"t":1,"d":"xx_0011223344556677"}}}"""))
    }

    @Test
    fun aRevisionTimeOutOfRangeIsBad() {
        val future = """{"type":"sync.manifest","docs":{"timer":{"t":${Contract.MAX_REVISION_MS + 1},"d":"hs_0011223344556677"}}}"""
        val negative = """{"type":"sync.manifest","docs":{"timer":{"t":-1,"d":"hs_0011223344556677"}}}"""
        assertEquals(Incoming.Bad("bad-message"), read(future))
        assertEquals(Incoming.Bad("bad-message"), read(negative))
    }

    @Test
    fun aNameLongerThan40IsBad() {
        val name = "x".repeat(41)
        assertEquals(Incoming.Bad("bad-message"), read(withField(samples.getValue("hello"), "deviceName", "\"$name\"")))
    }

    @Test
    fun aRejectMessageLongerThan200IsBad() {
        val message = "x".repeat(201)
        val text = """{"type":"sync.reject","seq":1,"docs":[{"id":"timer","rev":$rev,"code":"limit","message":"$message"}]}"""
        assertEquals(Incoming.Bad("bad-message"), read(text))
    }

    @Test
    fun anInvalidSensorsSubIsIgnoredNotBad() {
        assertEquals(Incoming.Ignored, read("""{"type":"sensors.sub"}"""))
        assertEquals(Incoming.Ignored, read("""{"type":"sensors.sub","groups":"location"}"""))
        assertEquals(Incoming.Ignored, read("""{"type":"sensors.sub","groups":["location",1]}"""))
        assertEquals(Incoming.Ignored, read("""{"type":"sensors.sub","groups":[],"locationRate":"fast"}"""))
    }

    @Test
    fun sensorsSubKeepsKnownGroupsOnce() {
        val message = read("""{"type":"sensors.sub","groups":["battery","environment","battery"]}""")
        assertEquals(Incoming.Message(SensorsSub(setOf(SensorGroup.BATTERY), live = true)), message)
        val slow = read("""{"type":"sensors.sub","groups":[],"locationRate":"slow"}""")
        assertEquals(Incoming.Message(SensorsSub(emptySet(), live = false)), slow)
    }

    @Test
    fun writtenRevisionsCarryTheirDevice() {
        val text = LinkCodec.write(SyncManifest(mapOf("timer" to Revision(1798675200000, "ph_8899aabbccddeeff"))))
        assertTrue(text.contains("\"d\":\"ph_8899aabbccddeeff\""))
    }

    @Test(expected = IllegalArgumentException::class)
    fun writingOverOneMebibyteThrows() {
        val body = "x".repeat(Contract.MAX_MESSAGE_BYTES)
        LinkCodec.write(SyncReject(1, listOf(RejectedDoc("timer", Revision(1, "hs_0011223344556677"), "limit", body))))
    }
}
