package com.areimel.quest3hud.phone.sensors

import android.annotation.SuppressLint
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.net.ConnectivityManager
import android.net.NetworkCapabilities
import android.os.BatteryManager
import android.os.Build
import android.os.Handler
import android.telephony.SubscriptionManager
import android.telephony.TelephonyCallback
import android.telephony.TelephonyDisplayInfo
import android.telephony.TelephonyManager
import androidx.annotation.RequiresApi
import com.areimel.quest3hud.link.wire.BatteryReading
import com.areimel.quest3hud.link.wire.SignalReading

private const val SIGNAL_POLL_MS = 2000L

internal class BatterySource(
    private val context: Context,
    private val handler: Handler,
    private val onReading: (BatteryReading) -> Unit,
) : BroadcastReceiver(), SensorSource {
    override fun start(): Boolean {
        // A sticky broadcast: registering hands back the present state at once.
        context.registerReceiver(this, IntentFilter(Intent.ACTION_BATTERY_CHANGED), null, handler)?.let(::read)
        return true
    }

    override fun stop() {
        context.unregisterReceiver(this)
    }

    override fun onReceive(context: Context, intent: Intent) = read(intent)

    private fun read(intent: Intent) {
        val level = intent.getIntExtra(BatteryManager.EXTRA_LEVEL, -1)
        val scale = intent.getIntExtra(BatteryManager.EXTRA_SCALE, -1)
        val status = intent.getIntExtra(BatteryManager.EXTRA_STATUS, BatteryManager.BATTERY_STATUS_UNKNOWN)
        val percent = if (level >= 0 && scale > 0) level * 100 / scale else null
        val charging = if (status == BatteryManager.BATTERY_STATUS_UNKNOWN) {
            null
        } else {
            status == BatteryManager.BATTERY_STATUS_CHARGING || status == BatteryManager.BATTERY_STATUS_FULL
        }
        onReading(BatteryReading(percent, charging))
    }
}

/** What carries the phone's internet, polled while wanted. No call here asks for `READ_PHONE_STATE`. */
internal class SignalSource(
    context: Context,
    private val handler: Handler,
    private val onReading: (SignalReading) -> Unit,
) : SensorSource {
    private val connectivity = context.getSystemService(ConnectivityManager::class.java)
    private val telephony: TelephonyManager? = context.getSystemService(TelephonyManager::class.java)?.let {
        val id = SubscriptionManager.getDefaultDataSubscriptionId()
        if (id == SubscriptionManager.INVALID_SUBSCRIPTION_ID) it else it.createForSubscriptionId(id)
    }
    @Volatile private var display: Pair<Int, Int>? = null // network type and override
    private var displayCallback: Any? = null
    @Volatile private var stopped = false
    private val poll = object : Runnable {
        override fun run() {
            if (stopped) return
            onReading(read())
            handler.postDelayed(this, SIGNAL_POLL_MS)
        }
    }

    override fun start(): Boolean {
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) watchDisplay()
        handler.post(poll)
        return true
    }

    override fun stop() {
        stopped = true
        handler.removeCallbacks(poll)
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            (displayCallback as? TelephonyCallback)?.let { runCatching { telephony?.unregisterTelephonyCallback(it) } }
        }
        displayCallback = null
    }

    @RequiresApi(Build.VERSION_CODES.S)
    private fun watchDisplay() {
        val callback = object : TelephonyCallback(), TelephonyCallback.DisplayInfoListener {
            override fun onDisplayInfoChanged(info: TelephonyDisplayInfo) {
                display = info.networkType to info.overrideNetworkType
            }
        }
        // Refused (SecurityException) or no telephony: the generation is then left out or read below.
        runCatching {
            telephony?.registerTelephonyCallback({ handler.post(it) }, callback)
            displayCallback = callback
        }
    }

    private fun read(): SignalReading {
        val active = connectivity?.activeNetwork
        val capabilities = active?.let { connectivity.getNetworkCapabilities(it) }
        return when {
            capabilities == null -> SignalReading("none", null, null)
            capabilities.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) ->
                SignalReading("wifi", null, barsFromDbm(capabilities.signalStrength))
            capabilities.hasTransport(NetworkCapabilities.TRANSPORT_CELLULAR) ->
                SignalReading("cell", generation(), runCatching { telephony?.signalStrength?.level }.getOrNull())
            else -> SignalReading(null, null, null)
        }
    }

    @SuppressLint("MissingPermission") // Asked without the permission on purpose; a refusal leaves it out.
    private fun generation(): String? =
        display?.let { networkGeneration(it.first, it.second) }
            ?: runCatching { telephony?.dataNetworkType?.let { networkGeneration(it) } }.getOrNull()
}
