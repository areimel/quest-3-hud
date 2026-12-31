package com.areimel.quest3hud.phone.service

import android.annotation.SuppressLint
import android.app.Service
import android.content.Intent
import android.content.pm.ServiceInfo
import android.os.IBinder
import android.os.PowerManager
import com.areimel.quest3hud.phone.PhoneApp

/** The foreground service that keeps the link server and the sensors alive. [SharingController] runs them. */
class SharingService : Service() {
    private val wakeLock by lazy {
        getSystemService(PowerManager::class.java)
            .newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "quest3hud:link")
            .apply { setReferenceCounted(false) }
    }

    private val controller get() = (application as PhoneApp).graph.sharing as SharingController

    override fun onBind(intent: Intent?): IBinder? = null

    override fun onStartCommand(intent: Intent?, flags: Int, startId: Int): Int {
        val controller = controller
        if (intent?.action == ACTION_STOP) {
            controller.stop()
            stopSelf(startId)
        } else if (goForeground(controller)) {
            controller.serviceStarted(this)
        } else {
            controller.startRefused()
            stopSelf()
        }
        return START_NOT_STICKY
    }

    /** Also changes the types of a running service. False when Android allows none. */
    fun goForeground(controller: SharingController): Boolean {
        val types = controller.serviceTypesNow()
        val notification = controller.notification.build(controller.sharedNow())
        for (attempt in listOf(types, ServiceInfo.FOREGROUND_SERVICE_TYPE_CONNECTED_DEVICE).distinct()) {
            try {
                startForeground(SharingNotification.ID, notification, attempt)
                return true
            } catch (e: SecurityException) {
                // the location type is refused without a permission or while the app is not in front
            } catch (e: IllegalStateException) {
                // a start from the background
            }
        }
        return false
    }

    @SuppressLint("WakelockTimeout") // held exactly as long as a headset is connected
    fun holdAwake(on: Boolean) {
        if (on) wakeLock.acquire() else if (wakeLock.isHeld) wakeLock.release()
    }

    fun finish() {
        holdAwake(false)
        stopForeground(STOP_FOREGROUND_REMOVE)
        stopSelf()
    }

    override fun onDestroy() {
        holdAwake(false)
        controller.serviceDestroyed(this)
        super.onDestroy()
    }

    companion object {
        const val ACTION_STOP = "com.areimel.quest3hud.phone.STOP_SHARING"
    }
}
