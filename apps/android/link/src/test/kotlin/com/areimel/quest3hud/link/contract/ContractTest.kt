package com.areimel.quest3hud.link.contract

import com.areimel.quest3hud.link.RepoFiles
import com.areimel.quest3hud.link.contract.Contract.Close
import com.areimel.quest3hud.link.contract.Contract.Follow
import com.areimel.quest3hud.link.contract.Contract.NotesLimits
import com.areimel.quest3hud.link.contract.Contract.PrefsLimits
import com.areimel.quest3hud.link.contract.Contract.ProfileLimits
import com.areimel.quest3hud.link.contract.Contract.TimerLimits
import kotlinx.serialization.json.JsonArray
import kotlinx.serialization.json.JsonElement
import kotlinx.serialization.json.JsonNull
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.JsonPrimitive
import org.junit.Assert.assertEquals
import org.junit.Test

class ContractTest {
    private val file = RepoFiles.contract()

    private fun section(vararg path: String): JsonObject = path.fold(file) { at, key -> at.obj(key) }

    /** Numbers compare by value, so that 1 equals 1.0. */
    private fun plain(element: JsonElement): Any? = when (element) {
        is JsonNull -> null
        is JsonObject -> element.mapValues { plain(it.value) }
        is JsonArray -> element.map(::plain)
        is JsonPrimitive -> if (element.isString) element.content else element.content.toBooleanStrictOrNull() ?: element.content.toDouble()
    }

    private fun plain(value: Any?): Any? = when (value) {
        is Number -> value.toDouble()
        is Map<*, *> -> value.mapValues { plain(it.value) }
        is List<*> -> value.map(::plain)
        is Contract.Range -> plain(mapOf("min" to value.min, "max" to value.max, "default" to value.default))
        is Contract.Field -> listOf("type" to value.type, "min" to value.min, "max" to value.max, "values" to value.values)
            .filter { it.second != null }.toMap().mapValues { plain(it.value) }
        else -> value
    }

    private fun same(expected: Any, vararg path: String) = assertEquals(path.joinToString("."), plain(section(*path)), plain(expected))

    private fun sameValue(expected: Any, vararg path: String) {
        val parent = section(*path.dropLast(1).toTypedArray())
        assertEquals(path.joinToString("."), plain(parent.getValue(path.last())), plain(expected))
    }

    @Test
    fun protocolBlockMatches() = same(
        mapOf(
            "version" to Contract.PROTOCOL_VERSION,
            "minVersion" to Contract.PROTOCOL_MIN_VERSION,
            "defaultPort" to Contract.DEFAULT_PORT,
            "linkPath" to Contract.LINK_PATH,
            "picturePath" to Contract.PICTURE_PATH,
            "pairUriScheme" to Contract.PAIR_URI_SCHEME,
            "pairUriMaxLength" to Contract.PAIR_URI_MAX_LENGTH,
            "qrMinPrintedSizeCm" to Contract.QR_MIN_PRINTED_SIZE_CM,
            "deviceIdPattern" to Contract.DEVICE_ID_PATTERN,
            "documentIdPattern" to Contract.DOCUMENT_ID_PATTERN,
            "documentKinds" to Contract.documentKinds,
            "nonceBytes" to Contract.NONCE_BYTES,
            "pairingSecretBytes" to Contract.PAIRING_SECRET_BYTES,
            "deviceSecretBytes" to Contract.DEVICE_SECRET_BYTES,
            "codeSaltBytes" to Contract.CODE_SALT_BYTES,
            "httpNonceBytes" to Contract.HTTP_NONCE_BYTES,
            "codeLength" to Contract.CODE_LENGTH,
            "codeAlphabet" to Contract.CODE_ALPHABET,
            "codePbkdf2Iterations" to Contract.CODE_PBKDF2_ITERATIONS,
            "codeMaxAttempts" to Contract.CODE_MAX_ATTEMPTS,
            "offerLifetimeMs" to Contract.OFFER_LIFETIME_MS,
            "maxMessageBytesBeforeAuth" to Contract.MAX_MESSAGE_BYTES_BEFORE_AUTH,
            "maxMessageBytes" to Contract.MAX_MESSAGE_BYTES,
            "maxDocumentBytes" to Contract.MAX_DOCUMENT_BYTES,
            "batchTargetBytes" to Contract.BATCH_TARGET_BYTES,
            "maxDocumentsPerMessage" to Contract.MAX_DOCUMENTS_PER_MESSAGE,
            "maxRejectMessageLength" to Contract.MAX_REJECT_MESSAGE_LENGTH,
            "maxPictureBytes" to Contract.MAX_PICTURE_BYTES,
            "maxWantedPictures" to Contract.MAX_WANTED_PICTURES,
            "maxDescriberBodyBytes" to Contract.MAX_DESCRIBER_BODY_BYTES,
            "maxDescriberReplyBytes" to Contract.MAX_DESCRIBER_REPLY_BYTES,
            "describerDeadlineMs" to Contract.DESCRIBER_DEADLINE_MS,
            "handshakeStepTimeoutMs" to Contract.HANDSHAKE_STEP_TIMEOUT_MS,
            "authTimeoutMs" to Contract.AUTH_TIMEOUT_MS,
            "connectTimeoutMs" to Contract.CONNECT_TIMEOUT_MS,
            "pingIntervalMs" to Contract.PING_INTERVAL_MS,
            "deadAfterMs" to Contract.DEAD_AFTER_MS,
            "ackTimeoutMs" to Contract.ACK_TIMEOUT_MS,
            "clockSamplesOnConnect" to Contract.CLOCK_SAMPLES_ON_CONNECT,
            "clockOffsetDeadbandMs" to Contract.CLOCK_OFFSET_DEADBAND_MS,
            "httpMaxSkewMs" to Contract.HTTP_MAX_SKEW_MS,
            "httpNonceMemoryMs" to Contract.HTTP_NONCE_MEMORY_MS,
            "tombstoneLifetimeMs" to Contract.TOMBSTONE_LIFETIME_MS,
            "maxTombstones" to Contract.MAX_TOMBSTONES,
            "maxRevisionMs" to Contract.MAX_REVISION_MS,
            "maxFutureSkewMs" to Contract.MAX_FUTURE_SKEW_MS,
            "reconnectDelaysMs" to Contract.reconnectDelaysMs,
            "messageTypes" to Contract.messageTypes,
            "handshakeModes" to Contract.handshakeModes,
            "errorCodes" to Contract.errorCodes,
            "rejectCodes" to Contract.rejectCodes,
            "closeCodes" to mapOf(
                "normal" to Close.NORMAL,
                "badMessage" to Close.BAD_MESSAGE,
                "authFailed" to Close.AUTH_FAILED,
                "versionUnsupported" to Close.VERSION_UNSUPPORTED,
                "timeout" to Close.TIMEOUT,
                "replaced" to Close.REPLACED,
                "unpaired" to Close.UNPAIRED,
                "tooLarge" to Close.TOO_LARGE,
                "internal" to Close.INTERNAL,
            ),
            "peerKinds" to Contract.peerKinds,
            "phoneDocumentKinds" to Contract.phoneDocumentKinds,
            "sensorDataVersion" to Contract.SENSOR_DATA_VERSION,
            "sensorGroups" to Contract.sensorGroups,
            "locationRates" to Contract.locationRates,
            "sensorIntervalMs" to Contract.SENSOR_INTERVAL_MS,
            "sensorStaleAfterMs" to Contract.SENSOR_STALE_AFTER_MS,
            "sensorMotionMaxAgeMs" to Contract.SENSOR_MOTION_MAX_AGE_MS,
            "slowLocationIntervalMs" to Contract.SLOW_LOCATION_INTERVAL_MS,
            "slowLocationDistanceM" to Contract.SLOW_LOCATION_DISTANCE_M,
        ),
        "protocol",
    )

    @Test
    fun everyErrorCodeHasACloseCode() {
        assertEquals(Contract.errorCodes.toSet(), Contract.errorCloseCodes.keys)
    }

    @Test
    fun sensorsAndPhoneOpsMatch() {
        same(Contract.sensorFields, "sensorFields")
        sameValue(Contract.phoneOps, "phoneOps")
    }

    @Test
    fun enumsMatch() = same(
        mapOf(
            "TimerMode" to Contract.timerModes,
            "PomodoroPhase" to Contract.pomodoroPhases,
            "TimerEventKind" to Contract.timerEventKinds,
            "TemperatureUnit" to Contract.temperatureUnits,
            "FollowMode" to Contract.followModes,
            "SectionId" to Contract.sectionIds,
            "FlowAxis" to Contract.flowAxes,
            "SectionAnchor" to Contract.sectionAnchors,
            "DescribeStatus" to Contract.describeStatuses,
            "EffectLevel" to Contract.effectLevels,
        ),
        "enums",
    )

    @Test
    fun themeAndShippedProfilesMatch() {
        sameValue(Contract.DEFAULT_THEME_ID, "themes", "default")
        sameValue(Contract.shippedProfileIds, "shippedProfiles", "order")
        sameValue(Contract.DEFAULT_PROFILE_ID, "shippedProfiles", "default")
    }

    @Test
    fun documentLimitsMatch() {
        same(
            mapOf(
                "version" to ProfileLimits.VERSION,
                "idPattern" to ProfileLimits.ID_PATTERN,
                "idMaxLength" to ProfileLimits.ID_MAX_LENGTH,
                "idStemMaxLength" to ProfileLimits.ID_STEM_MAX_LENGTH,
                "nameTypedMaxLength" to ProfileLimits.NAME_TYPED_MAX_LENGTH,
            ),
            "limits", "profile",
        )
        same(
            mapOf(
                "maxLinesPerList" to NotesLimits.MAX_LINES_PER_LIST,
                "maxLineLength" to NotesLimits.MAX_LINE_LENGTH,
                "maxNameLength" to NotesLimits.MAX_NAME_LENGTH,
                "fallbackListName" to NotesLimits.FALLBACK_LIST_NAME,
            ),
            "limits", "notes",
        )
        same(
            mapOf(
                "minLengthMs" to TimerLimits.MIN_LENGTH_MS,
                "presetsMs" to TimerLimits.presetsMs,
                "urgentMs" to TimerLimits.URGENT_MS,
                "overdueAfterMs" to TimerLimits.OVERDUE_AFTER_MS,
            ),
            "limits", "timer",
        )
        same(
            mapOf(
                "deadZoneDegrees" to Follow.deadZoneDegrees,
                "pitchDeadZoneDegrees" to Follow.pitchDeadZoneDegrees,
                "easeSeconds" to Follow.easeSeconds,
                "distance" to Follow.distance,
                "scale" to Follow.scale,
                "swayStrength" to Follow.swayStrength,
            ),
            "limits", "follow",
        )
        same(mapOf("brightness" to PrefsLimits.brightness, "curveRadius" to PrefsLimits.curveRadius), "limits", "prefs")
    }

    @Test
    fun addedByLinkMatches() = same(
        mapOf(
            "scanNotesMaxLength" to Contract.SCAN_NOTES_MAX_LENGTH,
            "scanMaxTags" to Contract.SCAN_MAX_TAGS,
            "scanTagMaxLength" to Contract.SCAN_TAG_MAX_LENGTH,
            "scanLabelMaxLength" to Contract.SCAN_LABEL_MAX_LENGTH,
            "scanDistanceMaxMetres" to Contract.SCAN_DISTANCE_MAX_METRES,
            "timerLabelMaxLength" to Contract.TIMER_LABEL_MAX_LENGTH,
            "timerMaxLengthMs" to Contract.TIMER_MAX_LENGTH_MS,
            "placeNameMaxLength" to Contract.PLACE_NAME_MAX_LENGTH,
            "deviceNameMaxLength" to Contract.DEVICE_NAME_MAX_LENGTH,
            "maxPcAddresses" to Contract.MAX_PC_ADDRESSES,
            "maxPcAddressesInQr" to Contract.MAX_PC_ADDRESSES_IN_QR,
            "profileNameWireMaxLength" to Contract.PROFILE_NAME_WIRE_MAX_LENGTH,
            "profileMaxGroups" to Contract.PROFILE_MAX_GROUPS,
            "groupMaxWidgets" to Contract.GROUP_MAX_WIDGETS,
            "placementMaxOptions" to Contract.PLACEMENT_MAX_OPTIONS,
            "optionKeyMaxLength" to Contract.OPTION_KEY_MAX_LENGTH,
            "optionValueMaxLength" to Contract.OPTION_VALUE_MAX_LENGTH,
            "groupIdMaxLength" to Contract.GROUP_ID_MAX_LENGTH,
            "sectionNameMaxLength" to Contract.SECTION_NAME_MAX_LENGTH,
            "widgetIdMaxLength" to Contract.WIDGET_ID_MAX_LENGTH,
        ),
        "addedByLink",
    )

    @Test
    fun noteListIdRulesMatch() {
        sameValue(Contract.NOTE_LIST_SLUG_MAX_LENGTH, "noteListIds", "maxSlugLength")
        sameValue(Contract.NOTE_LIST_FALLBACK_ID, "noteListIds", "fallback")
    }
}
