package com.areimel.quest3hud.phone.sensors

import android.hardware.SensorManager
import com.areimel.quest3hud.link.wire.HeadingReading
import kotlin.math.atan2
import kotlin.math.hypot

/** Below this length of the top edge's level part (about 15° from straight up or down) a bearing means nothing. */
private const val MIN_LEVEL = 0.26

/**
 * Where the top edge of the phone points, 0 to 360 from magnetic north, or null when it points nearly
 * straight up or down. `matrix` is the 3x3 rotation matrix from the rotation vector, row by row.
 */
fun bearingOfTopEdge(matrix: FloatArray): Double? {
    val east = matrix[1].toDouble()
    val north = matrix[4].toDouble()
    if (hypot(east, north) < MIN_LEVEL) return null
    return wrapDegrees(Math.toDegrees(atan2(east, north)))
}

fun wrapDegrees(degrees: Double): Double = ((degrees % 360) + 360) % 360

fun trueBearing(magneticDeg: Double, declinationDeg: Double): Double = wrapDegrees(magneticDeg + declinationDeg)

/** The wire name of an Android sensor status; unreliable and unknown count as low. */
fun headingAccuracy(status: Int): String = when (status) {
    SensorManager.SENSOR_STATUS_ACCURACY_HIGH -> "high"
    SensorManager.SENSOR_STATUS_ACCURACY_MEDIUM -> "medium"
    else -> "low"
}

/** True north only when both the magnetic bearing and the declination are known. */
fun headingReading(magneticDeg: Double?, declinationDeg: Double?, accuracy: String?): HeadingReading {
    val trueDeg = if (magneticDeg != null && declinationDeg != null) trueBearing(magneticDeg, declinationDeg) else null
    return HeadingReading(magneticDeg, trueDeg, accuracy)
}
