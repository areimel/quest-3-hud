package com.areimel.quest3hud.link.contract

/**
 * The values of `packages/schema/hud-contract.json` that the phone needs. `ContractTest` compares
 * each with the file: change the file first, then this.
 */
object Contract {
    // ---- protocol ----
    const val PROTOCOL_VERSION = 1
    const val PROTOCOL_MIN_VERSION = 1
    const val DEFAULT_PORT = 47800
    const val LINK_PATH = "/link"
    const val PICTURE_PATH = "/v1/scans/{id}/picture"
    const val PAIR_URI_SCHEME = "q3hud"
    const val PAIR_URI_MAX_LENGTH = 130
    const val QR_MIN_PRINTED_SIZE_CM = 12
    const val DEVICE_ID_PATTERN = "^(hs|pc|ph)_[0-9a-f]{16}$"
    const val DOCUMENT_ID_PATTERN = "^(?:(?:profile|notes|scan)/[A-Za-z0-9_-]{1,64}|timer|weather|prefs)$"
    val documentKinds = listOf("profile", "notes", "timer", "weather", "prefs", "scan")
    const val NONCE_BYTES = 32
    const val PAIRING_SECRET_BYTES = 16
    const val DEVICE_SECRET_BYTES = 32
    const val CODE_SALT_BYTES = 16
    const val HTTP_NONCE_BYTES = 16
    const val CODE_LENGTH = 8
    const val CODE_ALPHABET = "0123456789ABCDEFGHJKMNPQRSTVWXYZ"
    const val CODE_PBKDF2_ITERATIONS = 100000
    const val CODE_MAX_ATTEMPTS = 3
    const val OFFER_LIFETIME_MS = 300000L
    const val MAX_MESSAGE_BYTES_BEFORE_AUTH = 4096
    const val MAX_MESSAGE_BYTES = 1048576
    const val MAX_DOCUMENT_BYTES = 65536
    const val BATCH_TARGET_BYTES = 262144
    const val MAX_DOCUMENTS_PER_MESSAGE = 50
    const val MAX_REJECT_MESSAGE_LENGTH = 200
    const val MAX_PICTURE_BYTES = 2097152
    const val MAX_WANTED_PICTURES = 200
    const val MAX_DESCRIBER_BODY_BYTES = 4194304
    const val MAX_DESCRIBER_REPLY_BYTES = 262144
    const val DESCRIBER_DEADLINE_MS = 80000L
    const val HANDSHAKE_STEP_TIMEOUT_MS = 10000L
    const val AUTH_TIMEOUT_MS = 30000L
    const val CONNECT_TIMEOUT_MS = 3000L
    const val PING_INTERVAL_MS = 15000L
    const val DEAD_AFTER_MS = 45000L
    const val ACK_TIMEOUT_MS = 30000L
    const val CLOCK_SAMPLES_ON_CONNECT = 5
    const val CLOCK_OFFSET_DEADBAND_MS = 100L
    const val HTTP_MAX_SKEW_MS = 120000L
    const val HTTP_NONCE_MEMORY_MS = 300000L
    const val TOMBSTONE_LIFETIME_MS = 7776000000L
    const val MAX_TOMBSTONES = 1000
    const val MAX_REVISION_MS = 4102444800000L
    const val MAX_FUTURE_SKEW_MS = 600000L
    val reconnectDelaysMs = listOf(1000L, 2000L, 5000L, 10000L, 30000L)
    val messageTypes = listOf(
        "hello", "challenge", "auth", "welcome", "ping", "pong", "sync.manifest", "sync.docs",
        "sync.done", "sync.reject", "sync.ack", "pictures.want", "unpair", "error",
        "sensors.sub", "sensors.data", "sensors.align",
    )
    val handshakeModes = listOf("pair-qr", "pair-code", "resume")
    val errorCodes = listOf(
        "bad-message", "version-unsupported", "pairing-closed", "code-locked", "bad-proof", "unknown-device",
        "timeout", "too-large", "internal",
    )
    val rejectCodes = listOf("invalid", "limit", "id-mismatch", "conflict", "unknown-kind", "too-large", "storage-failed")

    object Close {
        const val NORMAL = 1000
        const val BAD_MESSAGE = 4400
        const val AUTH_FAILED = 4401
        const val VERSION_UNSUPPORTED = 4406
        const val TIMEOUT = 4408
        const val REPLACED = 4409
        const val UNPAIRED = 4410
        const val TOO_LARGE = 4413
        const val INTERNAL = 4500
    }

    /** The close code that follows each error code (protocol 4.5). */
    val errorCloseCodes: Map<String, Int> = mapOf(
        "bad-message" to Close.BAD_MESSAGE,
        "version-unsupported" to Close.VERSION_UNSUPPORTED,
        "pairing-closed" to Close.AUTH_FAILED,
        "code-locked" to Close.AUTH_FAILED,
        "bad-proof" to Close.AUTH_FAILED,
        "unknown-device" to Close.AUTH_FAILED,
        "timeout" to Close.TIMEOUT,
        "too-large" to Close.TOO_LARGE,
        "internal" to Close.INTERNAL,
    )

    // ---- the phone as second server (protocol 12) ----
    val peerKinds = listOf("pc", "phone")
    val phoneDocumentKinds = listOf("profile", "notes", "timer", "weather", "prefs")
    const val SENSOR_DATA_VERSION = 1
    val sensorGroups = listOf("location", "heading", "steps", "battery", "signal")
    val locationRates = listOf("live", "slow")
    const val SENSOR_INTERVAL_MS = 1000L
    const val SENSOR_STALE_AFTER_MS = 5000L
    const val SENSOR_MOTION_MAX_AGE_MS = 10000L
    const val SLOW_LOCATION_INTERVAL_MS = 300_000L

    /** `type` is `number`, `integer`, `boolean` or `enum`; a null bound means unbounded. */
    data class Field(val type: String, val min: Double? = null, val max: Double? = null, val values: List<String>? = null)

    private fun number(min: Double, max: Double) = Field("number", min, max)
    private fun integer(min: Double, max: Double? = null) = Field("integer", min, max)
    private fun choice(vararg values: String) = Field("enum", values = values.toList())

    /** Group to field to rule. Ranges are inclusive. */
    val sensorFields: Map<String, Map<String, Field>> = mapOf(
        "location" to mapOf(
            "lat" to number(-90.0, 90.0),
            "lon" to number(-180.0, 180.0),
            "accuracyM" to number(0.0, 100000.0),
            "altitudeM" to number(-1000.0, 20000.0),
            "speedMps" to number(0.0, 500.0),
            "courseDeg" to number(0.0, 360.0),
            "fixMs" to integer(0.0),
        ),
        "heading" to mapOf(
            "magneticDeg" to number(0.0, 360.0),
            "trueDeg" to number(0.0, 360.0),
            "accuracy" to choice("low", "medium", "high"),
        ),
        "steps" to mapOf("today" to integer(0.0, 1000000.0), "sinceMs" to integer(0.0)),
        "battery" to mapOf("percent" to integer(0.0, 100.0), "charging" to Field("boolean")),
        "signal" to mapOf(
            "network" to choice("none", "wifi", "cell"),
            "generation" to choice("2g", "3g", "4g", "5g"),
            "bars" to integer(0.0, 4.0),
        ),
    )

    /** The operations the phone offers. */
    val phoneOps = listOf(
        "profiles.list", "profiles.activate", "prefs.get", "prefs.set", "weather.get", "weather.searchPlaces",
        "weather.setPlace", "weather.clearPlace", "weather.setUnit", "notes.lists", "notes.get", "notes.createList",
        "notes.renameList", "notes.deleteList", "notes.addLine",
        "notes.setLine", "notes.toggleLine", "notes.removeLine", "notes.clearDone", "timer.get", "timer.start",
        "timer.pause", "timer.reset", "timer.acknowledge", "timer.setMode", "timer.setCountdown",
    )

    // ---- enums ----
    val timerModes = listOf("Countdown", "Stopwatch", "Pomodoro")
    val pomodoroPhases = listOf("Work", "Break")
    val timerEventKinds = listOf("None", "CountdownFinished", "PomodoroPhaseChanged")
    val temperatureUnits = listOf("Celsius", "Fahrenheit")
    val followModes = listOf("Lazy", "Locked", "RoomPinned", "Sway")
    val sectionIds = listOf(
        "TopLeft", "TopCenter", "TopRight", "Left", "Right", "BottomLeft", "BottomCenter", "BottomRight", "Centre",
    )
    val flowAxes = listOf("Vertical", "Horizontal")
    val sectionAnchors = listOf("Left", "Right", "Top", "Bottom", "Centre")
    val describeStatuses = listOf("None", "Pending", "Done", "Failed")
    val effectLevels = listOf("Off", "Low", "Full")

    // ---- themes and shipped profiles ----
    const val DEFAULT_THEME_ID = "aegis"
    val shippedProfileIds = listOf("workbench", "desk", "roam")
    const val DEFAULT_PROFILE_ID = "workbench"

    // ---- limits of the synced documents ----
    data class Range(val min: Double, val max: Double, val default: Double)

    object ProfileLimits {
        const val VERSION = 2
        const val ID_PATTERN = "^[A-Za-z0-9_-]{1,64}$"
        const val ID_MAX_LENGTH = 64
        const val ID_STEM_MAX_LENGTH = 32
        const val NAME_TYPED_MAX_LENGTH = 24
    }

    object NotesLimits {
        const val MAX_LINES_PER_LIST = 30
        const val MAX_LINE_LENGTH = 80
        const val MAX_NAME_LENGTH = 24
        const val FALLBACK_LIST_NAME = "To-do"
    }

    object TimerLimits {
        const val MIN_LENGTH_MS = 1000L
        val presetsMs = listOf(60000L, 300000L, 600000L, 1500000L)
        const val URGENT_MS = 10000L
        const val OVERDUE_AFTER_MS = 5000L
    }

    object Follow {
        val deadZoneDegrees = Range(0.0, 60.0, 30.0)
        val pitchDeadZoneDegrees = Range(0.0, 45.0, 15.0)
        val easeSeconds = Range(0.05, 3.0, 0.4)
        val distance = Range(0.6, 2.5, 1.0)
        val scale = Range(0.6, 1.6, 1.0)
        val swayStrength = Range(0.0, 1.5, 1.0)
    }

    object PrefsLimits {
        val brightness = Range(0.3, 1.0, 1.0)
        val curveRadius = Range(0.6, 1.0, 0.8)
    }

    // ---- addedByLink ----
    const val SCAN_NOTES_MAX_LENGTH = 400
    const val SCAN_MAX_TAGS = 8
    const val SCAN_TAG_MAX_LENGTH = 24
    const val SCAN_LABEL_MAX_LENGTH = 80
    const val SCAN_DISTANCE_MAX_METRES = 1000
    const val TIMER_LABEL_MAX_LENGTH = 40
    const val TIMER_MAX_LENGTH_MS = 86400000L
    const val PLACE_NAME_MAX_LENGTH = 120
    const val DEVICE_NAME_MAX_LENGTH = 40
    const val MAX_PC_ADDRESSES = 4
    const val MAX_PC_ADDRESSES_IN_QR = 2
    const val PROFILE_NAME_WIRE_MAX_LENGTH = 64
    const val PROFILE_MAX_GROUPS = 32
    const val GROUP_MAX_WIDGETS = 8
    const val PLACEMENT_MAX_OPTIONS = 16
    const val OPTION_KEY_MAX_LENGTH = 32
    const val OPTION_VALUE_MAX_LENGTH = 80
    const val GROUP_ID_MAX_LENGTH = 64
    const val SECTION_NAME_MAX_LENGTH = 64
    const val WIDGET_ID_MAX_LENGTH = 32

    // ---- note list ids ----
    const val NOTE_LIST_SLUG_MAX_LENGTH = 32
    const val NOTE_LIST_FALLBACK_ID = "list"
}
