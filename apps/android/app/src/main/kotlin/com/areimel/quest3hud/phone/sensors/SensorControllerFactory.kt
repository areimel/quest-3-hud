package com.areimel.quest3hud.phone.sensors

import android.content.Context
import com.areimel.quest3hud.phone.SensorController

/** Make one for the process. The result also implements [LocationSharing]. */
fun createSensorController(context: Context): SensorController =
    AndroidSensorController(context.applicationContext)
