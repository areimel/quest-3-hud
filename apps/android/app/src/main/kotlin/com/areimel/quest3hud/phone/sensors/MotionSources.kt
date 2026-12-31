package com.areimel.quest3hud.phone.sensors

import android.content.Context
import android.hardware.Sensor
import android.hardware.SensorEvent
import android.hardware.SensorEventListener
import android.hardware.SensorManager
import android.os.Handler

private const val HEADING_PERIOD_US = 200_000

/** A listener for one sensor type; nothing happens on a phone without it. */
private abstract class HardwareSource(
    context: Context,
    private val handler: Handler,
    private val type: Int,
    private val periodUs: Int,
) : SensorSource, SensorEventListener {
    private val manager = context.getSystemService(SensorManager::class.java)

    override fun start(): Boolean {
        val sensor = manager?.getDefaultSensor(type) ?: return false
        return manager.registerListener(this, sensor, periodUs, handler)
    }

    override fun stop() {
        manager?.unregisterListener(this)
    }

    override fun onAccuracyChanged(sensor: Sensor?, accuracy: Int) = Unit
}

/** `onHeading` gets the magnetic bearing (null when the top edge points up or down) and the accuracy. */
internal fun headingSource(context: Context, handler: Handler, onHeading: (Double?, String) -> Unit): SensorSource =
    object : HardwareSource(context, handler, Sensor.TYPE_ROTATION_VECTOR, HEADING_PERIOD_US) {
        private val matrix = FloatArray(9)

        override fun onSensorChanged(event: SensorEvent) {
            // Some phones give five values, more than older versions of this call accept.
            SensorManager.getRotationMatrixFromVector(matrix, event.values.copyOf(minOf(event.values.size, 4)))
            onHeading(bearingOfTopEdge(matrix), headingAccuracy(event.accuracy))
        }
    }

/** `onTotal` gets the steps since the phone started. Needs `ACTIVITY_RECOGNITION`. */
internal fun stepSource(context: Context, handler: Handler, onTotal: (Long) -> Unit): SensorSource =
    object : HardwareSource(context, handler, Sensor.TYPE_STEP_COUNTER, SensorManager.SENSOR_DELAY_NORMAL) {
        override fun onSensorChanged(event: SensorEvent) = onTotal(event.values[0].toLong())
    }
