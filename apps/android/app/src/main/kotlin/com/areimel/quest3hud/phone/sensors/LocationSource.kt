package com.areimel.quest3hud.phone.sensors

import android.annotation.SuppressLint
import android.content.Context
import android.hardware.GeomagneticField
import android.location.Location
import android.location.LocationListener
import android.location.LocationManager
import android.location.LocationRequest
import android.location.altitude.AltitudeConverter
import android.os.Build
import android.os.Bundle
import android.os.Handler
import android.os.SystemClock
import com.areimel.quest3hud.link.contract.Contract
import com.areimel.quest3hud.link.wire.LocationReading

private const val LIVE_INTERVAL_MS = 1000L

/** `onFix` gets the reading and the magnetic declination at that place, in degrees. */
@SuppressLint("MissingPermission") // The controller starts this only with the permission; a late refusal is caught.
internal class LocationSource(
    private val context: Context,
    private val handler: Handler,
    private val mode: LocationMode,
    private val onFix: (LocationReading, Double) -> Unit,
) : SensorSource {
    private val manager = context.getSystemService(LocationManager::class.java)
    private val filter = FixFilter()
    private val main = listener(helper = false)
    private val helper = listener(helper = true)

    override fun start(): Boolean {
        val manager = manager ?: return false
        val present = manager.allProviders
        val fused = if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) LocationManager.FUSED_PROVIDER else null
        val preferred = if (mode == LocationMode.LIVE) {
            listOf(LocationManager.GPS_PROVIDER, LocationManager.NETWORK_PROVIDER)
        } else {
            listOf(LocationManager.NETWORK_PROVIDER, LocationManager.GPS_PROVIDER)
        }
        // With approximate permission only, older Android refuses GPS: then the next one is tried.
        val order = providerOrder(listOfNotNull(fused) + preferred, present, manager::isProviderEnabled)
        val used = order.firstOrNull { request(it, main) }
        if (mode == LocationMode.LIVE && used != null && used != LocationManager.NETWORK_PROVIDER &&
            LocationManager.NETWORK_PROVIDER in present
        ) {
            request(LocationManager.NETWORK_PROVIDER, helper)
        }
        return used != null
    }

    override fun stop() {
        manager?.removeUpdates(main)
        manager?.removeUpdates(helper)
    }

    private fun request(provider: String, listener: LocationListener): Boolean = try {
        // The slow rate is by time only, so that a phone at rest still sends a fresh fix.
        val interval = if (mode == LocationMode.LIVE) LIVE_INTERVAL_MS else Contract.SLOW_LOCATION_INTERVAL_MS
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            val quality = if (mode == LocationMode.LIVE) {
                LocationRequest.QUALITY_HIGH_ACCURACY
            } else {
                LocationRequest.QUALITY_LOW_POWER
            }
            val request = LocationRequest.Builder(interval).setQuality(quality).setMinUpdateDistanceMeters(0f).build()
            manager?.requestLocationUpdates(provider, request, { handler.post(it) }, listener)
        } else {
            manager?.requestLocationUpdates(provider, interval, 0f, listener, handler.looper)
        }
        true
    } catch (e: SecurityException) {
        false
    } catch (e: IllegalArgumentException) {
        false // the provider went away
    }

    private fun listener(helper: Boolean) = object : LocationListener {
        override fun onLocationChanged(location: Location) = take(location, helper)

        // Android 10 has no default bodies for these.
        override fun onProviderEnabled(provider: String) = Unit
        override fun onProviderDisabled(provider: String) = Unit

        @Deprecated("Never called from Android 10 on")
        override fun onStatusChanged(provider: String?, status: Int, extras: Bundle?) = Unit
    }

    private fun take(fix: Location, fromHelper: Boolean) {
        val accuracy = if (fix.hasAccuracy()) fix.accuracy.toDouble() else null
        if (!filter.accept(fromHelper, accuracy, SystemClock.elapsedRealtime())) return
        // The wall clock at the fix; `Location.time` is the satellites' clock and may differ.
        val age = (SystemClock.elapsedRealtimeNanos() - fix.elapsedRealtimeNanos) / 1_000_000
        val fixMs = System.currentTimeMillis() - age.coerceAtLeast(0)
        val ellipsoidM = if (fix.hasAltitude()) fix.altitude else null
        val reading = locationReading(
            fix.latitude, fix.longitude, accuracy, wireAltitude(Build.VERSION.SDK_INT) { seaLevelM(fix) },
            if (fix.hasSpeed()) fix.speed.toDouble() else null,
            if (fix.hasBearing()) fix.bearing.toDouble() else null,
            fixMs,
        )
        val field = GeomagneticField(
            fix.latitude.toFloat(), fix.longitude.toFloat(), (ellipsoidM ?: 0.0).toFloat(), fixMs,
        )
        onFix(reading, field.declination.toDouble())
    }

    /** Fills it in from Android's geoid model when the provider did not; on the sensor thread, as it reads files. */
    @SuppressLint("NewApi") // [wireAltitude] asks only from Android 14.
    private fun seaLevelM(fix: Location): Double? {
        if (!fix.hasMslAltitude() && fix.hasAltitude()) {
            runCatching { AltitudeConverter().addMslAltitudeToLocation(context, fix) }
        }
        return if (fix.hasMslAltitude()) fix.mslAltitudeMeters else null
    }
}
