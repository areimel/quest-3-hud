package com.areimel.quest3hud.phone.sensors

import com.areimel.quest3hud.link.wire.LocationReading

/** Below this speed the direction of travel is noise. */
private const val MIN_COURSE_SPEED_MPS = 0.5

/** A main-provider fix at least this accurate ends the help of the network provider. */
private const val GOOD_FIX_M = 100.0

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

/** Which fixes to keep while the network provider fills in until the first good fix of the main one. */
class FixFilter {
    var hasGoodFix = false
        private set

    fun accept(fromHelper: Boolean, accuracyM: Double?): Boolean {
        if (fromHelper) return !hasGoodFix
        if (accuracyM == null || accuracyM <= GOOD_FIX_M) hasGoodFix = true
        return true
    }
}
