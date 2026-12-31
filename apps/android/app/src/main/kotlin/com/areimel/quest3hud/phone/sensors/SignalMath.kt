package com.areimel.quest3hud.phone.sensors

import android.telephony.TelephonyDisplayInfo
import android.telephony.TelephonyManager

/** Wi-Fi strength as 0 to 4 bars; null when Android does not say (`Int.MIN_VALUE`). */
fun barsFromDbm(dbm: Int): Int? = when {
    dbm == Int.MIN_VALUE -> null
    dbm >= -55 -> 4
    dbm >= -66 -> 3
    dbm >= -77 -> 2
    dbm >= -88 -> 1
    else -> 0
}

/** The mobile generation of a `TelephonyManager` network type and `TelephonyDisplayInfo` override. */
fun networkGeneration(type: Int, override: Int = TelephonyDisplayInfo.OVERRIDE_NETWORK_TYPE_NONE): String? {
    @Suppress("DEPRECATION")
    when (override) {
        TelephonyDisplayInfo.OVERRIDE_NETWORK_TYPE_NR_NSA,
        TelephonyDisplayInfo.OVERRIDE_NETWORK_TYPE_NR_NSA_MMWAVE,
        TelephonyDisplayInfo.OVERRIDE_NETWORK_TYPE_NR_ADVANCED,
        -> return "5g"
    }
    @Suppress("DEPRECATION")
    return when (type) {
        TelephonyManager.NETWORK_TYPE_GPRS, TelephonyManager.NETWORK_TYPE_EDGE, TelephonyManager.NETWORK_TYPE_CDMA,
        TelephonyManager.NETWORK_TYPE_1xRTT, TelephonyManager.NETWORK_TYPE_IDEN, TelephonyManager.NETWORK_TYPE_GSM,
        -> "2g"
        TelephonyManager.NETWORK_TYPE_UMTS, TelephonyManager.NETWORK_TYPE_EVDO_0, TelephonyManager.NETWORK_TYPE_EVDO_A,
        TelephonyManager.NETWORK_TYPE_EVDO_B, TelephonyManager.NETWORK_TYPE_HSDPA, TelephonyManager.NETWORK_TYPE_HSUPA,
        TelephonyManager.NETWORK_TYPE_HSPA, TelephonyManager.NETWORK_TYPE_HSPAP, TelephonyManager.NETWORK_TYPE_EHRPD,
        TelephonyManager.NETWORK_TYPE_TD_SCDMA,
        -> "3g"
        TelephonyManager.NETWORK_TYPE_LTE -> "4g"
        TelephonyManager.NETWORK_TYPE_NR -> "5g"
        else -> null
    }
}
