package com.areimel.quest3hud.phone.service

import android.app.Notification
import android.app.NotificationChannel
import android.app.NotificationManager
import android.app.PendingIntent
import android.content.Context
import android.content.Intent
import android.os.Build
import com.areimel.quest3hud.link.wire.SensorGroup
import com.areimel.quest3hud.phone.MainActivity
import com.areimel.quest3hud.phone.R

/** The lasting notification of the sharing service. */
class SharingNotification(private val context: Context) {
    private val manager = context.getSystemService(NotificationManager::class.java)

    init {
        val name = context.getString(R.string.service_channel)
        manager.createNotificationChannel(NotificationChannel(CHANNEL, name, NotificationManager.IMPORTANCE_LOW))
    }

    fun build(shared: List<SensorGroup>): Notification {
        val text = notificationText(
            shared,
            name = { context.getString(nameOf(it)) },
            ready = context.getString(R.string.service_ready),
            sharing = { context.getString(R.string.service_sharing, it) },
        )
        val open = PendingIntent.getActivity(
            context, 0, Intent(context, MainActivity::class.java), PendingIntent.FLAG_IMMUTABLE,
        )
        val stop = PendingIntent.getService(
            context, 1, Intent(context, SharingService::class.java).setAction(SharingService.ACTION_STOP),
            PendingIntent.FLAG_IMMUTABLE,
        )
        val builder = Notification.Builder(context, CHANNEL)
            .setSmallIcon(R.drawable.ic_stat_sharing)
            .setContentTitle(context.getString(R.string.app_name))
            .setContentText(text)
            .setContentIntent(open)
            .setOngoing(true)
            .setOnlyAlertOnce(true)
            .addAction(Notification.Action.Builder(null, context.getString(R.string.service_stop), stop).build())
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.S) {
            builder.setForegroundServiceBehavior(Notification.FOREGROUND_SERVICE_IMMEDIATE)
        }
        return builder.build()
    }

    /** Without the permission to post, Android drops this; the service runs all the same. */
    fun update(shared: List<SensorGroup>) = manager.notify(ID, build(shared))

    private fun nameOf(group: SensorGroup): Int = when (group) {
        SensorGroup.LOCATION -> R.string.service_group_location
        SensorGroup.HEADING -> R.string.service_group_heading
        SensorGroup.STEPS -> R.string.service_group_steps
        SensorGroup.BATTERY -> R.string.service_group_battery
        SensorGroup.SIGNAL -> R.string.service_group_signal
    }

    companion object {
        const val ID = 1
        private const val CHANNEL = "sharing"
    }
}
