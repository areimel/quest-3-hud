package com.areimel.quest3hud.phone.sensors

import com.areimel.quest3hud.link.wire.LocationReading

/** Below this speed the direction of travel is noise. */
private const val MIN_COURSE_SPEED_MPS = 0.5

/** A main-provider fix at least this accurate ends the help of the network provider. */
private const val GOOD_FIX_M = 100.0

/** After this long without a main-provider fix the network provider helps again, as indoors. */
private const val MAIN_SILENT_MS = 30_000L

/**
 * Only what the fix has; the course is left out when the phone is not clearly moving.
 * (The codec drops speed and course of an old fix.)
 */
fun locationReading(
    lat: Double,
    lon: Double,
    accuracyM: Double?,
    altitudeM: Double?,
    speedMps: Double?,
    bearingDeg: Double?,
    fixMs: Long,
) = LocationReading(
    lat, lon, accuracyM, altitudeM, speedMps,
    bearingDeg.takeIf { speedMps != null && speedMps >= MIN_COURSE_SPEED_MPS },
    fixMs,
)

/** Which fixes to keep while the network provider fills in whenever the main one has no good fix of late. */
class FixFilter {
    private var hasGoodFix = false
    private var mainMs = 0L

    /** `nowMs` is a monotonic clock. */
    fun accept(fromHelper: Boolean, accuracyM: Double?, nowMs: Long = 0): Boolean {
        if (fromHelper) return !hasGoodFix || nowMs - mainMs > MAIN_SILENT_MS
        mainMs = nowMs
        if (accuracyM == null || accuracyM <= GOOD_FIX_M) hasGoodFix = true
        return true
    }
}

/**
 * The altitude to send: above sea level (protocol 12.5) or none. Android says it from 14 on; its plain
 * altitude is above the ellipsoid, up to about 100 m off.
 */
fun wireAltitude(sdk: Int, seaLevelM: () -> Double?): Double? = if (sdk >= 34) seaLevelM() else null

/** The providers to try, best first: one that is switched off gives no fix, so those that are on lead. */
fun providerOrder(preferred: List<String>, present: List<String>, enabled: (String) -> Boolean): List<String> =
    preferred.filter { it in present }.sortedByDescending(enabled)
