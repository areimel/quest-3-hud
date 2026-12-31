package com.areimel.quest3hud.phone.sensors

import android.hardware.SensorManager
import android.telephony.TelephonyDisplayInfo
import android.telephony.TelephonyManager
import kotlin.math.cos
import kotlin.math.sin
import org.junit.Assert.assertEquals
import org.junit.Test

class SensorMathTest {
    /** A phone turned `bearing` degrees from north, its top edge raised `pitch` degrees, not rolled. */
    private fun matrix(bearing: Double, pitch: Double): FloatArray {
        val b = Math.toRadians(bearing)
        val p = Math.toRadians(pitch)
        return FloatArray(9).also {
            it[1] = (sin(b) * cos(p)).toFloat()
            it[4] = (cos(b) * cos(p)).toFloat()
            it[7] = sin(p).toFloat()
        }
    }

    @Test
    fun bearingOfAFlatPhone() {
        for (bearing in listOf(0.0, 90.0, 180.0, 270.0)) {
            assertEquals(bearing, bearingOfTopEdge(matrix(bearing, 0.0))!!, 0.001)
        }
        assertEquals(359.0, bearingOfTopEdge(matrix(-1.0, 0.0))!!, 0.001)
    }

    @Test
    fun noBearingWhenUpright() {
        assertEquals(null, bearingOfTopEdge(matrix(40.0, 90.0)))
        assertEquals(null, bearingOfTopEdge(matrix(40.0, -80.0)))
        assertEquals(40.0, bearingOfTopEdge(matrix(40.0, 60.0))!!, 0.001)
    }

    @Test
    fun trueNorthWraps() {
        assertEquals(2.0, trueBearing(358.0, 4.0), 1e-9)
        assertEquals(357.0, trueBearing(1.0, -4.0), 1e-9)
    }

    @Test
    fun unreliableAccuracyIsLow() {
        assertEquals("low", headingAccuracy(SensorManager.SENSOR_STATUS_UNRELIABLE))
        assertEquals("medium", headingAccuracy(SensorManager.SENSOR_STATUS_ACCURACY_MEDIUM))
        assertEquals("high", headingAccuracy(SensorManager.SENSOR_STATUS_ACCURACY_HIGH))
    }

    @Test
    fun barsFromWifiStrength() {
        val expected = mapOf(-40 to 4, -55 to 4, -56 to 3, -70 to 2, -80 to 1, -95 to 0)
        for ((dbm, bars) in expected) assertEquals(bars, barsFromDbm(dbm))
        assertEquals(null, barsFromDbm(Int.MIN_VALUE))
    }

    @Test
    fun generations() {
        assertEquals("2g", networkGeneration(TelephonyManager.NETWORK_TYPE_EDGE))
        assertEquals("3g", networkGeneration(TelephonyManager.NETWORK_TYPE_HSPA))
        assertEquals("4g", networkGeneration(TelephonyManager.NETWORK_TYPE_LTE))
        assertEquals(
            "5g",
            networkGeneration(TelephonyManager.NETWORK_TYPE_LTE, TelephonyDisplayInfo.OVERRIDE_NETWORK_TYPE_NR_NSA),
        )
        assertEquals(null, networkGeneration(TelephonyManager.NETWORK_TYPE_UNKNOWN))
    }

    @Test
    fun courseOnlyWhileMoving() {
        fun course(speed: Double?) = locationReading(1.0, 2.0, null, null, speed, 90.0, 0).courseDeg
        assertEquals(90.0, course(0.5)!!, 0.0)
        assertEquals(null, course(0.4))
        assertEquals(null, course(null))
    }

    @Test
    fun theNetworkProviderHelpsUntilTheFirstGoodFix() {
        val filter = FixFilter()
        assertEquals(true, filter.accept(fromHelper = true, accuracyM = 800.0))
        assertEquals(true, filter.accept(fromHelper = false, accuracyM = 500.0))
        assertEquals(true, filter.accept(fromHelper = true, accuracyM = 800.0))
        assertEquals(true, filter.accept(fromHelper = false, accuracyM = 8.0))
        assertEquals(false, filter.accept(fromHelper = true, accuracyM = 20.0))
    }

    @Test
    fun theNetworkProviderHelpsAgainWhenTheMainOneFallsSilent() {
        val filter = FixFilter()
        assertEquals(true, filter.accept(fromHelper = false, accuracyM = 8.0, nowMs = 1_000))
        assertEquals(false, filter.accept(fromHelper = true, accuracyM = 40.0, nowMs = 20_000))
        assertEquals(true, filter.accept(fromHelper = true, accuracyM = 40.0, nowMs = 40_000))
        assertEquals(true, filter.accept(fromHelper = false, accuracyM = 8.0, nowMs = 41_000))
        assertEquals(false, filter.accept(fromHelper = true, accuracyM = 40.0, nowMs = 42_000))
    }

    @Test
    fun onlyAHeightAboveSeaLevelIsSent() {
        assertEquals(null, wireAltitude(33) { error("not asked before Android 14") })
        assertEquals(101.0, wireAltitude(34) { 101.0 })
        assertEquals(null, wireAltitude(34) { null })
    }

    @Test
    fun aProviderThatIsOnComesBeforeOneThatIsOff() {
        val order = providerOrder(listOf("network", "gps"), listOf("gps", "network")) { it == "gps" }
        assertEquals(listOf("gps", "network"), order)
    }
}
