package com.areimel.quest3hud.phone.service

import android.app.Service
import android.content.Intent
import android.os.IBinder

/** The foreground service that owns the link server. */
class SharingService : Service() {
    override fun onBind(intent: Intent?): IBinder? = null
}
